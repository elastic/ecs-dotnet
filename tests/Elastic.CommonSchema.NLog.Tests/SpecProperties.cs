// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using System.Linq;
using AwesomeAssertions;
using CsCheck;
using System.Text.Json;
using NLog;
using NLog.Targets;
using TUnit.Core;
using Config = NLog.Config;
using SpecCheck = Elastic.CommonSchema.Tests.Specs.Spec;

namespace Elastic.CommonSchema.NLog.Tests
{
	/// <summary>
	/// A log event of any shape comes out of the layout as JSON that conforms to the ecs-logging spec: the required fields are there,
	/// in their place and of their type, and the document is valid JSON whatever characters the message and the properties hold.
	/// </summary>
	public class SpecProperties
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

		private static readonly Gen<Exception?> Exception = Gen.OneOf(
			Gen.Const((Exception?)null),
			Text.Select(m => (Exception?)new InvalidOperationException(m)),
			Text.Select(m => (Exception?)new AggregateException(m, new ArgumentException(m))));

		private sealed record Input(DateTime Timestamp, LogLevel Level, string Message, (string, object?)[] Properties, Exception? Exception);

		private static readonly Gen<Input> Inputs = Gen.Select(Timestamp, Gen.Int[0, 5].Select(LogLevel.FromOrdinal), Text, Properties, Exception,
			(t, l, m, p, e) => new Input(t, l, m, p, e));

		[Test]
		public void EveryLogEventConformsToTheSpec()
		{
			var logFactory = new LogFactory();
			var config = new Config.LoggingConfiguration(logFactory);
			var memoryTarget = new MemoryTarget { Layout = new EcsLayout { IncludeScopeProperties = true } };
			config.AddRule(LogLevel.Trace, LogLevel.Fatal, memoryTarget);
			logFactory.Configuration = config;
			var logger = logFactory.GetLogger("spec");

			// one logger and one target for every sample: the samples run one after the other
			Inputs.Sample(i =>
			{
				var logEvent = new LogEventInfo(i.Level, "spec", i.Message) { TimeStamp = i.Timestamp, Exception = i.Exception };
				foreach (var (name, value) in i.Properties)
					logEvent.Properties[name] = value;
				memoryTarget.Logs.Clear();
				logger.Log(logEvent);

				memoryTarget.Logs.Should().HaveCount(1);
				var json = memoryTarget.Logs[0];
				// the spec check parses the document: invalid JSON fails here, a missing or misplaced required field in Validate
				JsonDocument.Parse(json).Dispose();
				SpecCheck.Validate(json);
			}, iter: int.TryParse(Environment.GetEnvironmentVariable("CSCHECK_ITERATIONS"), out var n) ? n : 200, threads: 1);
		}
	}
}
