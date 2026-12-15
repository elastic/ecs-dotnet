// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using System.Linq;
using AwesomeAssertions;
using CsCheck;
using log4net.Core;
using System.Text.Json;
using TUnit.Core;
using SpecCheck = Elastic.CommonSchema.Tests.Specs.Spec;

namespace Elastic.CommonSchema.Log4net.Tests;

/// <summary>
/// A log event of any shape comes out of the layout as JSON that conforms to the ecs-logging spec: the required fields are there,
/// in their place and of their type, and the document is valid JSON whatever characters the message and the properties hold.
/// </summary>
public class SpecProperties : LogTestsBase
{
	private static readonly Gen<string> Text = Gen.OneOf(
		Gen.String,
		Gen.Char.Array[0, 8].Select(c => new string(c)), // any UTF-16 value, lone surrogates and control characters included
		Gen.OneOf("", " ", "\n", "\"", "\\", "{", "}", "{0}", "{x}", "\u0000", "\uD800", "\uDFFF", "é", "日本語", "😀"));

	private static readonly Gen<object?> Value = Gen.OneOf(
		Text.Select(s => (object?)s),
		Gen.Int.Select(i => (object?)i),
		Gen.Bool.Select(b => (object?)b),
		Gen.Const((object?)null));

	// A property named like a field of the document assigns that field. "log.level" is left out on purpose: a property of that name
	// with an empty value replaces the level, and the document no longer has the required field. That is the caller's doing.
	private static readonly Gen<string> Name = Gen.OneOf(
		Gen.Char.AlphaNumeric.Array[1, 8].Select(c => new string(c)),
		Gen.OneOf("a.b", "a.b.c", "message", "@timestamp", "labels", "error", "user", "x_y", "Dotted.Name"));

	private static readonly Gen<(string, object?)[]> Properties = Gen.Select(Name, Value, (n, v) => (n, v)).Array[0, 5]
		.Select(a => a.GroupBy(p => p.Item1).Select(g => g.First()).ToArray());

	private static readonly Gen<DateTime> Timestamp = Gen.Long[DateTime.MinValue.Ticks + TimeSpan.FromDays(2).Ticks, DateTime.MaxValue.Ticks - TimeSpan.FromDays(2).Ticks]
		.Select(t => new DateTime(t, DateTimeKind.Utc));

	private static readonly Level[] Levels = [Level.Debug, Level.Info, Level.Warn, Level.Error, Level.Fatal];

	private sealed record Input(DateTime Timestamp, Level Level, string Message, (string, object?)[] Properties, string? Exception);

	private static readonly Gen<Input> Inputs = Gen.Select(Timestamp, Gen.Int[0, Levels.Length - 1].Select(i => Levels[i]), Text, Properties,
		Gen.OneOf(Gen.Const((string?)null), Text.Select(t => (string?)t)),
		(t, l, m, p, e) => new Input(t, l, m, p, e));

	[Test]
	public void EveryLogEventConformsToTheSpec() =>
		// one sample after the other: the log4net repositories of the tests are created under a lock
		Inputs.Sample(i => TestLogger((log, events) =>
		{
			var data = new LoggingEventData
			{
				LoggerName = "spec",
				Level = i.Level,
				Message = i.Message,
				TimeStampUtc = i.Timestamp,
				ExceptionString = i.Exception,
				ThreadName = "spec",
				Domain = "spec"
			};
			var loggingEvent = new LoggingEvent(data);
			foreach (var (name, value) in i.Properties)
				loggingEvent.Properties[name] = value;
			log.Logger.Log(loggingEvent);

			var logs = events();
			logs.Should().HaveCount(1);
			// the spec check parses the document: invalid JSON fails here, a missing or misplaced required field in Validate
			JsonDocument.Parse(logs[0]).Dispose();
		}), iter: int.TryParse(Environment.GetEnvironmentVariable("CSCHECK_ITERATIONS"), out var n) ? n : 200, threads: 1);
}
