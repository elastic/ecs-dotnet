// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AwesomeAssertions;
using CsCheck;
using Elastic.Extensions.Logging.Console;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Text.Json;
using TUnit.Core;
using SpecCheck = Elastic.CommonSchema.Tests.Specs.Spec;

namespace Elastic.Extensions.Logging.Tests;

/// <summary>
/// A log entry of any shape comes out of the console formatter as JSON that conforms to the ecs-logging spec: the required fields
/// are there, in their place and of their type, and the document is valid JSON whatever characters the message and the state hold.
/// </summary>
public class SpecProperties
{
	private static readonly Gen<string> Text = Gen.OneOf(
		Gen.String,
		Gen.Char.Array[0, 8].Select(c => new string(c)), // any UTF-16 value, lone surrogates and control characters included
		Gen.OneOf("", " ", "\n", "\"", "\\", "{", "}", "{0}", "{x}", "\u0000", "\uD800", "\uDFFF", "é", "日本語", "😀"));

	private static readonly Gen<object> Value = Gen.OneOf(
		Text.Select(s => (object)s),
		Gen.Int.Select(i => (object)i),
		Gen.Bool.Select(b => (object)b),
		Gen.Double.Select(d => (object)d));

	// A key named like a field of the document assigns that field. "log.level" is left out on purpose: a key of that name with an
	// empty value replaces the level, and the document no longer has the required field. That is the caller's doing.
	private static readonly Gen<string> Name = Gen.OneOf(
		Gen.Char.AlphaNumeric.Array[1, 8].Select(c => new string(c)),
		Gen.OneOf("a.b", "a.b.c", "message", "@timestamp", "labels", "error", "user", "x_y", "Dotted.Name"));

	private static readonly Gen<KeyValuePair<string, object>[]> State = Gen.Select(Name, Value, (n, v) => new KeyValuePair<string, object>(n, v)).Array[0, 5]
		.Select(a => a.GroupBy(p => p.Key).Select(g => g.First()).ToArray());

	private static readonly Gen<Exception?> Exception = Gen.OneOf(
		Gen.Const((Exception?)null),
		Text.Select(m => (Exception?)new InvalidOperationException(m)),
		Text.Select(m => (Exception?)new AggregateException(m, new ArgumentException(m))));

	private sealed record Input(LogLevel Level, string Category, EventId EventId, string Message, KeyValuePair<string, object>[] State,
		KeyValuePair<string, object>[]? Scope, Exception? Exception);

	private static readonly Gen<Input> Inputs = Gen.Select(Gen.Int[0, 5].Select(i => (LogLevel)i), Text,
		Gen.Select(Gen.Int, Gen.OneOf(Gen.Const((string?)null), Text.Select(t => (string?)t)), (id, name) => new EventId(id, name)),
		Text, State, Gen.OneOf(Gen.Const((KeyValuePair<string, object>[]?)null), State.Select(s => (KeyValuePair<string, object>[]?)s)), Exception,
		(l, c, e, m, s, sc, ex) => new Input(l, c, e, m, s, sc, ex));

	private sealed class Options(EcsConsoleFormatterOptions value) : IOptionsMonitor<EcsConsoleFormatterOptions>
	{
		public EcsConsoleFormatterOptions CurrentValue => value;

		public EcsConsoleFormatterOptions Get(string? name) => value;

		public IDisposable? OnChange(Action<EcsConsoleFormatterOptions, string?> listener) => null;
	}

	private sealed class Scopes : IExternalScopeProvider
	{
		private readonly object? _scope;

		public Scopes(object? scope) => _scope = scope;

		public void ForEachScope<TState>(Action<object?, TState> callback, TState state)
		{
			if (_scope is not null)
				callback(_scope, state);
		}

		public IDisposable Push(object? state) => throw new NotSupportedException();
	}

	[Test]
	public void EveryLogEntryConformsToTheSpec()
	{
		var formatter = new EcsConsoleFormatter(new Options(new EcsConsoleFormatterOptions { IncludeScopes = true }));

		Inputs.Sample(i =>
		{
			IReadOnlyList<KeyValuePair<string, object>> state = i.State.Append(new KeyValuePair<string, object>("{OriginalFormat}", i.Message)).ToArray();
			var entry = new LogEntry<IReadOnlyList<KeyValuePair<string, object>>>(i.Level, i.Category, i.EventId, state, i.Exception, (_, _) => i.Message);
			using var writer = new StringWriter();

			formatter.Write(entry, new Scopes(i.Scope), writer);

			var json = writer.ToString().TrimEnd('\r', '\n');
			// the spec check parses the document: invalid JSON fails here, a missing or misplaced required field in Validate
			JsonDocument.Parse(json).Dispose();
			SpecCheck.Validate(json);
		}, iter: int.TryParse(Environment.GetEnvironmentVariable("CSCHECK_ITERATIONS"), out var n) ? n : 200, threads: 1);
	}
}
