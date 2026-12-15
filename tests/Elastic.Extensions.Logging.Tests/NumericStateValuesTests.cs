// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using Elastic.CommonSchema;
using Elastic.Extensions.Logging.Common;
using Elastic.Extensions.Logging.Console;
using Microsoft.Extensions.Logging;
using TUnit.Core;

namespace Elastic.Extensions.Logging.Tests;

/// <summary>
/// A number in the state or in a scope, <c>{Duration}</c> in <c>logger.LogInformation("Took {Duration}", 1500)</c>, is written as a number to the metadata (#467).
/// It was a string in the labels, which Elasticsearch maps as a keyword: it could not be filtered for being greater than a value.
/// </summary>
public class NumericStateValuesTests
{
	private sealed class Scopes(object scope) : IExternalScopeProvider
	{
		public void ForEachScope<TState>(Action<object?, TState> callback, TState state) => callback(scope, state);

		public IDisposable Push(object? state) => throw new NotSupportedException();
	}

	private static LogEvent FromState(params (string Key, object Value)[] state)
	{
		var logEvent = new LogEvent { Message = "message" };
		logEvent.AddStateValues(state.Select(s => new KeyValuePair<string, object>(s.Key, s.Value)).ToArray(), new EcsConsoleFormatterOptions());
		return logEvent;
	}

	[Test]
	public void ANumberInTheStateIsANumberInTheMetadata()
	{
		var logEvent = FromState(("Int", 1500), ("Long", 3_000_000_000L), ("Double", 2.5), ("Float", 1.5f), ("Decimal", 3.25m), ("Short", (short)7));

		logEvent.Metadata!["Int"].Should().Be(1500);
		logEvent.Metadata["Long"].Should().Be(3_000_000_000L);
		logEvent.Metadata["Double"].Should().Be(2.5);
		logEvent.Metadata["Float"].Should().Be(1.5f);
		logEvent.Metadata["Decimal"].Should().Be(3.25m);
		logEvent.Metadata["Short"].Should().Be((short)7);
		logEvent.Labels.Should().BeNull("a number is not a label");
	}

	[Test]
	public void ANumberInAScopeIsANumberInTheMetadata()
	{
		var logEvent = new LogEvent { Message = "message" };

		logEvent.AddScopeValues(new Scopes(new List<KeyValuePair<string, object>> { new("Duration", 1500), new("RequestId", "abc") }), new EcsConsoleFormatterOptions());

		logEvent.Metadata!["Duration"].Should().Be(1500);
		logEvent.Labels.Should().NotContainKey("Duration");
	}

	[Test]
	public void OtherValuesAreStillLabels()
	{
		var logEvent = FromState(("Text", "x"), ("Flag", true), ("Nan", double.NaN), ("Infinity", double.PositiveInfinity), ("Byte", (byte)255));

		logEvent.Labels.Should().ContainKeys("Text", "Flag", "Nan", "Infinity", "Byte");
		logEvent.Labels!["Byte"].Should().Be("FF");
		logEvent.Metadata.Should().BeNull();
	}

	[Test]
	public void TheDocumentHasTheNumberAsANumber()
	{
		var json = FromState(("Duration", 1500), ("Whole", 2.0)).Serialize();

		json.Should().Contain("\"Duration\":1500").And.Contain("\"Whole\":2.0");
		json.Should().NotContain("\"Duration\":\"1500\"");
	}

	[Test]
	public void AnEcsFieldWithANumberIsStillSet()
	{
		var logEvent = FromState(("TraceId", "abc"), ("LogOriginFileLine", 12));

		logEvent.TraceId.Should().Be("abc");
		logEvent.Log!.OriginFileLine.Should().Be(12);
	}
}
