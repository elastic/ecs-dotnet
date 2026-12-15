// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using System.IO;
using System.Text.Json;
using AwesomeAssertions;
using Elastic.Extensions.Logging.Console;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TUnit.Core;

namespace Elastic.Extensions.Logging.Tests;

/// <summary>The name and the environment of the host are the service of the documents, unless OpenTelemetry or Elastic APM say otherwise (#355).</summary>
[NotInParallel("environment")]
public class HostEnvironmentTests
{
	private sealed class Host : IHostEnvironment
	{
		public string EnvironmentName { get; set; } = "Testing";
		public string ApplicationName { get; set; } = "My.App";
		public string ContentRootPath { get; set; } = "/";
		public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
	}

	private sealed class Monitor : IOptionsMonitor<EcsConsoleFormatterOptions>
	{
		public EcsConsoleFormatterOptions CurrentValue { get; } = new();
		public EcsConsoleFormatterOptions Get(string? name) => CurrentValue;
		public IDisposable? OnChange(Action<EcsConsoleFormatterOptions, string?> listener) => null;
	}

	private sealed class Env : IDisposable
	{
		private readonly string _key;
		public Env(string key, string value) { _key = key; Environment.SetEnvironmentVariable(key, value); }
		public void Dispose() => Environment.SetEnvironmentVariable(_key, null);
	}

	private static JsonElement Write(EcsConsoleFormatter formatter)
	{
		var writer = new StringWriter();
		var entry = new LogEntry<string>(LogLevel.Information, "Category", new EventId(1), "state", null, (s, _) => s);
		formatter.Write(in entry, null, writer);
		return JsonDocument.Parse(writer.ToString()).RootElement.GetProperty("service").Clone();
	}

	[Test]
	public void TheHostIsTheService()
	{
		var service = Write(new EcsConsoleFormatter(new Monitor(), new Host()));

		service.GetProperty("name").GetString().Should().Be("My.App");
		service.GetProperty("environment").GetString().Should().Be("Testing");
	}

	[Test]
	public void OpenTelemetryAndApmHavePrecedenceOverTheHost()
	{
		using var env1 = new Env("OTEL_SERVICE_NAME", "otel-service");
		using var env2 = new Env("ELASTIC_APM_ENVIRONMENT", "apm");

		var service = Write(new EcsConsoleFormatter(new Monitor(), new Host()));

		service.GetProperty("name").GetString().Should().Be("otel-service");
		service.GetProperty("environment").GetString().Should().Be("apm");
	}

	[Test]
	public void WithoutAHostTheDefaultsApply()
	{
		using var env1 = new Env("DOTNET_ENVIRONMENT", "FromVariable");

		var service = Write(new EcsConsoleFormatter(new Monitor()));

		service.GetProperty("name").GetString().Should().NotBe("My.App");
		service.GetProperty("environment").GetString().Should().Be("FromVariable");
	}
}
