// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using Elastic.Extensions.Logging.Common;
using Elastic.Extensions.Logging.Console;
using TUnit.Core;

namespace Elastic.Extensions.Logging.Tests;

/// <summary>
/// A named value of the state or of a scope, <c>{Message}</c> in <c>logger.LogInformation("Info {Message}", "X")</c>, is data of the event.
/// It does not replace the field of that name that is read from the log entry (the same as #546 for Serilog).
/// </summary>
public class StateNamedLikeAnEcsFieldTests
{
	private static LogEvent Build(params (string Key, object Value)[] state)
	{
		var then = new DateTimeOffset(2001, 2, 3, 4, 5, 6, TimeSpan.Zero);
		var logEvent = new LogEvent { Message = "Info X", Timestamp = then };
		logEvent.AddStateValues(state.Select(s => new KeyValuePair<string, object>(s.Key, s.Value)).ToArray(), new EcsConsoleFormatterOptions());
		return logEvent;
	}

	[Test]
	public void ANamedValueDoesNotOverwriteTheFieldsOfTheEvent()
	{
		var logEvent = Build(("Message", "X"), ("Timestamp", new DateTimeOffset(1999, 1, 1, 10, 0, 0, TimeSpan.Zero)), ("LogLevel", "Loud"), ("EcsVersion", "0.1"));

		logEvent.Message.Should().Be("Info X");
		logEvent.Timestamp.Should().Be(new DateTimeOffset(2001, 2, 3, 4, 5, 6, TimeSpan.Zero));
		logEvent.Log.Should().BeNull("nothing set the level, and the value is not the level");
		logEvent.Ecs?.Version.Should().NotBe("0.1");
		logEvent.Labels.Should().Contain("Message", "X").And.Contain("LogLevel", "Loud").And.Contain("EcsVersion", "0.1").And.ContainKey("Timestamp");
	}

	[Test]
	public void AnEcsFieldInTheStateIsStillSet()
	{
		var logEvent = Build(("TraceId", "abc"));

		logEvent.TraceId.Should().Be("abc");
	}
}
