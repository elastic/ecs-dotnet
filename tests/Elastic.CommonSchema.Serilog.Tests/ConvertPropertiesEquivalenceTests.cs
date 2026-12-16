// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using CsCheck;
using Serilog.Events;
using Serilog.Parsing;
using TUnit.Core;

namespace Elastic.CommonSchema.Serilog.Tests;

// The properties of a log event go straight onto the document. The old conversion collected them in a dictionary first; it stays here as the oracle.
public class ConvertPropertiesEquivalenceTests
{
	private static readonly string[] Names =
	[
		"foo", "bar", "Message", "message", "host.os.family", "service.version", "labels.x", "SourceContext", "MessageTemplate", "ActionPayload", "a", "b"
	];

	private static readonly Gen<LogEventPropertyValue> Values = Gen.OneOf<LogEventPropertyValue>(
		Gen.String.AlphaNumeric.Select(s => (LogEventPropertyValue)new ScalarValue(s)),
		Gen.Int.Select(i => (LogEventPropertyValue)new ScalarValue(i)),
		Gen.Bool.Select(b => (LogEventPropertyValue)new ScalarValue(b)),
		Gen.Const<LogEventPropertyValue>(new SequenceValue([new ScalarValue("x"), new ScalarValue(2)])));

	private static readonly Gen<LogEvent> Events =
		Gen.Int[0, Names.Length].SelectMany(n => Gen.Shuffle(Names, n).SelectMany(names =>
			Values.Array[names.Length, names.Length].Select(values => Build(names.Zip(values).ToArray()))));

	private static LogEvent Build(IEnumerable<(string, LogEventPropertyValue)> properties) =>
		new(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), LogEventLevel.Information, null,
			new MessageTemplateParser().Parse("a message"),
			properties.Select(p => new LogEventProperty(p.Item1, p.Item2)));

	private static readonly EcsTextFormatterConfiguration Configuration = new() { LogEventPropertiesToFilter = new HashSet<string> { "bar" } };

	// The old conversion of the properties: through a dictionary, which refuses a key that is added twice.
	private static EcsDocument Oracle(LogEvent logEvent)
	{
		var bare = new LogEvent(logEvent.Timestamp, logEvent.Level, logEvent.Exception, logEvent.MessageTemplate, logEvent.Properties.Where(p => p.Key == "SourceContext").Select(p => new LogEventProperty(p.Key, p.Value)));
		var document = LogEventConverter.ConvertToEcs(bare, Configuration);
		var dict = new MetadataDictionary { { "MessageTemplate", logEvent.MessageTemplate.Text } };
		if (logEvent.Properties.TryGetValue("ActionPayload", out var payload) && payload is SequenceValue sequence)
		{
			foreach (var item in sequence.Elements.Select(x => x.ToString().Replace("\"", "").Replace("[", "").Replace("]", "").Split(','))
				         .Select(v => new { Key = v[0].Trim(), Value = v[1].Trim() }))
				dict.Add(item.Key, item.Value);
		}

		foreach (var property in logEvent.Properties)
		{
			if (property.Key == "SourceContext" || (Configuration.LogEventPropertiesToFilter?.Contains(property.Key) ?? false))
				continue;
			dict.Add(property.Key, ValueOf(property.Value));
		}

		foreach (var kv in dict)
			document.AssignEventProperty(kv.Key, kv.Value);
		return document;
	}

	private static object ValueOf(LogEventPropertyValue value) => value switch
	{
		ScalarValue s => s.Value,
		SequenceValue q => q.Elements.Select(ValueOf).ToArray(),
		_ => value.ToString()
	};

	private static (string Json, Type Error) Run(Func<EcsDocument> convert)
	{
		try { return (convert().Serialize(), null); }
		catch (Exception e) { return (null, e.GetType()); }
	}

	[Test]
	public void ConvertingTheProperties_IsTheSameAsThroughADictionary() =>
		Events.Sample(logEvent =>
		{
			var expected = Run(() => Oracle(logEvent));
			var actual = Run(() => LogEventConverter.ConvertToEcs(logEvent, Configuration));
			// the bare conversion differs from the full one only by what the properties set, so compare the thrown error and, when none, the properties
			actual.Error.Should().Be(expected.Error);
			if (actual.Error is null)
				actual.Json.Should().Be(expected.Json);
		}, iter: 2000);

	[Test]
	public void APropertyNamedLikeTheTemplate_IsRefused()
	{
		var logEvent = Build([("MessageTemplate", new ScalarValue("x"))]);
		var act = () => LogEventConverter.ConvertToEcs(logEvent, new EcsTextFormatterConfiguration());
		act.Should().Throw<ArgumentException>();
	}
}
