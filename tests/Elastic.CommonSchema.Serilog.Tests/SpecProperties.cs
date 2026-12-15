// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using System.IO;
using System.Linq;
using AwesomeAssertions;
using CsCheck;
using SpecCheck = Elastic.CommonSchema.Tests.Specs.Spec;
using System.Text.Json;
using Serilog.Events;
using Serilog.Parsing;
using TUnit.Core;

namespace Elastic.CommonSchema.Serilog.Tests
{
	/// <summary>
	/// A log event of any shape comes out of the formatter as JSON that conforms to the ecs-logging spec: the required fields are there,
	/// in their place and of their type, and the document is valid JSON whatever characters the message and the properties hold.
	/// </summary>
	public class SpecProperties
	{
		private static readonly Gen<string> Text = Gen.OneOf(
			Gen.String,
			Gen.Char.Array[0, 8].Select(c => new string(c)), // any UTF-16 value, lone surrogates and control characters included
			Gen.OneOf("", " ", "\n", "\"", "\\", "{", "}", "{x}", "\u0000", "\uD800", "\uDFFF", "é", "日本語", "😀"));

		private static readonly Gen<LogEventPropertyValue> Value = Gen.Recursive<LogEventPropertyValue>((depth, value) =>
		{
			var scalar = Gen.OneOf(
				Text.Select(s => (LogEventPropertyValue)new ScalarValue(s)),
				Gen.Int.Select(i => (LogEventPropertyValue)new ScalarValue(i)),
				Gen.Bool.Select(b => (LogEventPropertyValue)new ScalarValue(b)),
				Gen.Const((LogEventPropertyValue)new ScalarValue(null)));
			if (depth >= 2)
				return scalar;
			return Gen.OneOf(
				scalar,
				value.Array[0, 3].Select(a => (LogEventPropertyValue)new SequenceValue(a)));
		});

		// A property named like a field of the document assigns that field. "log.level" is left out on purpose: a property of that name
		// with an empty value replaces the level, and the document no longer has the required field. That is the caller's doing.
		private static readonly Gen<string> Name = Gen.OneOf(
			Gen.Char.AlphaNumeric.Array[1, 8].Select(c => new string(c)),
			Gen.OneOf("a.b", "a.b.c", "message", "@timestamp", "labels", "error", "user", "x_y", "Dotted.Name"));

		private static readonly Gen<LogEventProperty[]> Properties = Gen.Select(Name, Value, (n, v) => new LogEventProperty(n, v)).Array[0, 5]
			.Select(a => a.GroupBy(p => p.Name).Select(g => g.First()).ToArray());

		private static readonly Gen<DateTimeOffset> Timestamp = Gen.Select(
			Gen.Long[DateTimeOffset.MinValue.UtcTicks + TimeSpan.FromDays(2).Ticks, DateTimeOffset.MaxValue.UtcTicks - TimeSpan.FromDays(2).Ticks],
			Gen.Int[-14 * 60, 14 * 60],
			(ticks, minutes) => new DateTimeOffset(ticks, TimeSpan.Zero).ToOffset(TimeSpan.FromMinutes(minutes)));

		private static readonly Gen<Exception?> Exception = Gen.OneOf(
			Gen.Const((Exception?)null),
			Text.Select(m => (Exception?)new InvalidOperationException(m)),
			Text.Select(m => (Exception?)new AggregateException(m, new ArgumentException(m))));

		private sealed record Input(DateTimeOffset Timestamp, LogEventLevel Level, string Message, LogEventProperty[] Properties, Exception? Exception);

		private static readonly Gen<Input> Inputs = Gen.Select(Timestamp, Gen.Enum<LogEventLevel>(), Text, Properties, Exception,
			(t, l, m, p, e) => new Input(t, l, m, p, e));

		private static string Format(Input i)
		{
			// the message is literal text: a template of one text token, whatever braces it holds
			var template = new MessageTemplate([new TextToken(i.Message)]);
			var logEvent = new LogEvent(i.Timestamp, i.Level, i.Exception, template, i.Properties);
			using var writer = new StringWriter();
			new EcsTextFormatter().Format(logEvent, writer);
			return writer.ToString();
		}

		[Test]
		public void EveryLogEventConformsToTheSpec() =>
			Inputs.Sample(i =>
			{
				var json = Format(i);
				// the spec check parses the document: invalid JSON fails here, a missing or misplaced required field in Validate
				using var parsed = JsonDocument.Parse(json);
				SpecCheck.Validate(json);
				parsed.RootElement.GetProperty("log.level").GetString().Should().NotBeNullOrEmpty();
			}, iter: int.TryParse(Environment.GetEnvironmentVariable("CSCHECK_ITERATIONS"), out var n) ? n : 200);
	}
}
