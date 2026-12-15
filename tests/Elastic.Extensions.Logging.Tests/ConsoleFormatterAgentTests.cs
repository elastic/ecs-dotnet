// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using AwesomeAssertions;
using Elastic.Extensions.Logging.Console;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TUnit.Core;

namespace Elastic.Extensions.Logging.Tests;

/// <summary> The console formatter writes the events for something else to collect: it is not the <c>agent</c> of them, the collector is (#336) </summary>
public class ConsoleFormatterAgentTests
{
	private sealed class Options(EcsConsoleFormatterOptions value) : IOptionsMonitor<EcsConsoleFormatterOptions>
	{
		public EcsConsoleFormatterOptions CurrentValue => value;
		public EcsConsoleFormatterOptions Get(string? name) => value;
		public IDisposable? OnChange(Action<EcsConsoleFormatterOptions, string?> listener) => null;
	}

	[Test]
	public void TheFormatterDoesNotSetTheAgent()
	{
		var formatter = new EcsConsoleFormatter(new Options(new EcsConsoleFormatterOptions()));
		var entry = new LogEntry<string>(LogLevel.Information, "category", new EventId(1), "state", null, (s, _) => s);
		using var writer = new StringWriter();

		formatter.Write(entry, null, writer);

		using var json = JsonDocument.Parse(writer.ToString());
		json.RootElement.GetProperty("message").GetString().Should().Be("state");
		json.RootElement.TryGetProperty("agent", out _).Should().BeFalse("Filebeat or Elastic Agent adds its own");
	}
}
