// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using CsCheck;
using Elastic.Extensions.Logging.Common;
using Elastic.Extensions.Logging.Console;
using Microsoft.Extensions.Logging;
using TUnit.Core;

namespace Elastic.Extensions.Logging.Tests;

/// <summary>
/// <see cref="LogEventBuilderExtensions"/> was made cheaper without changing what it does: over random states and scopes of every shape and value
/// it builds the same event as <see cref="ReferenceLogEventBuilder"/>, the implementation before.
/// </summary>
public class LogEventBuilderEquivalenceTests
{
	private sealed class Custom(string text) { public override string ToString() => text; }

	private sealed class ListOfPairs(List<KeyValuePair<string, object>> pairs) : IReadOnlyList<KeyValuePair<string, object>>
	{
		public int Count => pairs.Count;
		public KeyValuePair<string, object> this[int index] => pairs[index];
		public IEnumerator<KeyValuePair<string, object>> GetEnumerator() => pairs.GetEnumerator();
		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
		public override string ToString() => "ListOfPairs(" + pairs.Count + ")";
	}

	/// <summary> A struct, as the state of a log call is: it implements the list the way <c>FormattedLogValues</c> does </summary>
	private readonly struct StructOfPairs(KeyValuePair<string, object>[] pairs) : IReadOnlyList<KeyValuePair<string, object>>
	{
		public int Count => pairs.Length;
		public KeyValuePair<string, object> this[int index] => pairs[index];
		public IEnumerator<KeyValuePair<string, object>> GetEnumerator() => ((IEnumerable<KeyValuePair<string, object>>)pairs).GetEnumerator();
		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
		public override string ToString() => "StructOfPairs";
	}

	private static IEnumerable<KeyValuePair<string, object>> Lazy(List<KeyValuePair<string, object>> pairs)
	{
		foreach (var pair in pairs)
			yield return pair;
	}

	private static readonly Gen<object?> Scalars = Gen.OneOf(
		Gen.OneOf(Gen.Const(""), Gen.Const("plain"), Gen.Const("with space"), Gen.Const("quote \" and \\ backslash"), Gen.String.AlphaNumeric).Select(x => (object?)x),
		Gen.Int.Select(x => (object?)x),
		Gen.Long.Select(x => (object?)x),
		Gen.Short.Select(x => (object?)x),
		Gen.Double.Select(x => (object?)x),
		Gen.OneOf(Gen.Const(double.NaN), Gen.Const(double.PositiveInfinity), Gen.Const(double.NegativeInfinity)).Select(x => (object?)x),
		Gen.Float.Select(x => (object?)x),
		Gen.Decimal.Select(x => (object?)x),
		Gen.Bool.Select(x => (object?)x),
		Gen.Byte.Select(x => (object?)x),
		Gen.Byte.Array[0, 5].Select(x => (object?)x),
		Gen.DateTime.Select(x => (object?)x),
		Gen.DateTime.Select(x => (object?)x.Date),
		Gen.DateTimeOffset.Select(x => (object?)x),
		Gen.Guid.Select(x => (object?)x),
		Gen.Const((object?)null),
		Gen.Int.Array[0, 4].Select(x => (object?)x),
		Gen.String.AlphaNumeric.List[0, 4].Select(x => (object?)x),
		Gen.String.AlphaNumeric.Select(x => (object?)new Custom(x)));

	private static readonly Gen<object?> Values = Gen.Frequency(
		(8, Scalars),
		(1, Scalars.List[0, 4].Select(x => (object?)new List<object?>(x))),
		(1, Gen.Select(Gen.String.AlphaNumeric, Scalars, (k, v) => (k, v)).List[0, 3]
			.Select(x => (object?)x.DistinctBy(p => p.k).ToDictionary(p => p.k, p => p.v!))));

	private static readonly Gen<string> Keys = Gen.OneOf(
		Gen.OneOf(Gen.Const("Name"), Gen.Const("Count"), Gen.Const("Tenant"), Gen.Const("Duration"), Gen.Const("OrderId")),
		// the ones the state reads as ECS fields of http and url
		Gen.OneOf(Gen.Const("RequestId"), Gen.Const("RequestPath"), Gen.Const("Protocol"), Gen.Const("Method"), Gen.Const("ContentType"), Gen.Const("ContentLength"),
			Gen.Const("Scheme"), Gen.Const("Host"), Gen.Const("Path"), Gen.Const("PathBase"), Gen.Const("QueryString")),
		// ECS fields, and the ones that are read from the event itself
		Gen.OneOf(Gen.Const("host.name"), Gen.Const("service.name"), Gen.Const("Message"), Gen.Const("message"), Gen.Const("@timestamp"), Gen.Const("LogLevel"), Gen.Const("error.message")),
		Gen.Const("{OriginalFormat}"));

	private static readonly Gen<KeyValuePair<string, object>> Pairs = Gen.Select(Keys, Values, (key, value) =>
		new KeyValuePair<string, object>(key, key == "{OriginalFormat}" ? "template {x}" : value!));

	private static readonly Gen<List<KeyValuePair<string, object>>> PairLists = Pairs.List[0, 5];

	private static readonly Gen<object> Shapes = Gen.Select(PairLists, Gen.Int[0, 6], (pairs, shape) => shape switch
	{
		0 => pairs,
		1 => pairs.ToArray(),
		2 => new ListOfPairs(pairs),
		3 => new StructOfPairs(pairs.ToArray()),
		4 => pairs.DistinctBy(p => p.Key).ToDictionary(p => p.Key, p => p.Value),
		5 => Lazy(pairs),
		_ => (object)pairs.Select(p => p.Value).ToList()
	});

	/// <summary> What a scope can also be: a value of any kind that is not a list of pairs </summary>
	private static readonly Gen<object> Scopes = Gen.Frequency(
		(5, Shapes),
		(1, Gen.OneOf(Gen.Const<object>("text scope"), Gen.Const<object>(42), Gen.Const<object>(new Custom("custom")), Gen.Const<object>(new { A = 1 }))));

	private sealed class ScopeProvider(List<object> scopes) : IExternalScopeProvider
	{
		public void ForEachScope<TState>(Action<object?, TState> callback, TState state)
		{
			foreach (var scope in scopes)
				callback(scope, state);
		}

		public IDisposable Push(object? state) => throw new NotSupportedException();
	}

	private static (string Json, string Scopes, string? Template, string? Error) Build(Action<LogEvent> add)
	{
		var logEvent = new LogEvent { Message = "message" };
		try
		{
			add(logEvent);
		}
		catch (Exception e)
		{
			return ("", "", null, e.GetType().Name);
		}
		return (logEvent.Serialize(), string.Join("|", logEvent.Scopes ?? []), logEvent.MessageTemplate, null);
	}

	private static readonly EcsConsoleFormatterOptions[] OptionsToTry =
	[
		new(), new() { ListSeparator = " ; " }
	];

	[Test]
	public void TheStateIsTheSameAsBefore() =>
		Gen.Select(Shapes, Gen.Int[0, 1]).Sample((state, which) =>
		{
			var options = OptionsToTry[which];
			var expected = Build(e => ReferenceLogEventBuilder.AddStateValues(e, state, options));
			var actual = Build(e => e.AddStateValues(state, options));
			actual.Should().Be(expected);
		}, iter: 3_000);

	[Test]
	public void TheStateIsTheSameAsBeforeForAStruct() =>
		PairLists.Sample(pairs =>
		{
			var state = new StructOfPairs(pairs.ToArray());
			var options = OptionsToTry[0];
			Build(e => e.AddStateValues(state, options)).Should().Be(Build(e => ReferenceLogEventBuilder.AddStateValues(e, state, options)));
		}, iter: 1_000);

	[Test]
	public void TheScopesAreTheSameAsBefore() =>
		Gen.Select(Scopes.List[0, 3], Gen.Int[0, 1]).Sample((scopes, which) =>
		{
			var options = OptionsToTry[which];
			var provider = new ScopeProvider(scopes);
			var expected = Build(e => ReferenceLogEventBuilder.AddScopeValues(e, provider, options));
			var actual = Build(e => e.AddScopeValues(provider, options));
			actual.Should().Be(expected);
		}, iter: 3_000);

	[Test]
	public void ScopesAndStateTogetherAreTheSameAsBefore() =>
		Gen.Select(Scopes.List[0, 3], Shapes).Sample((scopes, state) =>
		{
			var options = OptionsToTry[0];
			var provider = new ScopeProvider(scopes);
			var expected = Build(e =>
			{
				ReferenceLogEventBuilder.AddScopeValues(e, provider, options);
				ReferenceLogEventBuilder.AddStateValues(e, state, options);
			});
			var actual = Build(e =>
			{
				e.AddScopeValues(provider, options);
				e.AddStateValues(state, options);
			});
			actual.Should().Be(expected);
		}, iter: 3_000);

	[Test]
	public void WithoutAScopeProviderNothingIsAdded()
	{
		var logEvent = new LogEvent { Message = "m" };

		logEvent.AddScopeValues(null, OptionsToTry[0]);

		logEvent.Scopes.Should().BeNull();
		logEvent.Labels.Should().BeNull();
	}
}
