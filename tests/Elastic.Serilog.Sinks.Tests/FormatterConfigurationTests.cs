// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text;
using AwesomeAssertions;
using Elastic.CommonSchema.Serilog;
using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Configuration;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting;
using TUnit.Core;

namespace Elastic.Serilog.Sinks.Tests;

/// <summary> A sink that writes what an <see cref="ITextFormatter"/> makes of each event to a string, for Serilog.Settings.Configuration to find by name </summary>
public static class CaptureSinkExtensions
{
	public static LoggerConfiguration Capture(this LoggerSinkConfiguration sinks, ITextFormatter formatter, StringBuilder? into = null) =>
		sinks.Sink(new CaptureSink(formatter, into ?? Output.Current));

	private sealed class CaptureSink(ITextFormatter formatter, StringBuilder into) : ILogEventSink
	{
		public void Emit(LogEvent logEvent)
		{
			using var writer = new StringWriter();
			formatter.Format(logEvent, writer);
			lock (into)
				into.Append(writer);
		}
	}
}

public static class Output
{
	[ThreadStatic] public static StringBuilder Current = new();
}

/// <summary> The formatter named in the Serilog section of appsettings.json is built with the options of the section (#492) </summary>
public class FormatterConfigurationTests
{
	private static string Log(string json)
	{
		Output.Current = new StringBuilder();
		var configuration = new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json))).Build();
		using var logger = new LoggerConfiguration().ReadFrom.Configuration(configuration).CreateLogger();
		logger.Information("hello");
		return Output.Current.ToString();
	}

	private const string Using = "\"Using\": [\"Elastic.Serilog.Sinks.Tests\"]";

	[Test]
	public void TheFormatterWithItsConfigurationIsBuiltFromTheSection()
	{
		var json = Log($$"""
			{ "Serilog": { {{Using}}, "WriteTo": [ { "Name": "Capture", "Args": { "formatter": {
				"type": "Elastic.CommonSchema.Serilog.EcsTextFormatter, Elastic.CommonSchema.Serilog",
				"configuration": { "IncludeHost": false, "IncludeUser": false, "IncludeProcess": false, "IncludeActivityData": false }
			} } } ] } }
			""");

		json.Should().Contain("\"message\":\"hello\"");
		json.Should().NotContain("\"host\"");
	}

	[Test]
	public void TheFormatterByNameIsBuiltWithItsDefaults()
	{
		var json = Log($$"""
			{ "Serilog": { {{Using}}, "WriteTo": [ { "Name": "Capture", "Args": {
				"formatter": "Elastic.CommonSchema.Serilog.EcsTextFormatter, Elastic.CommonSchema.Serilog" } } ] } }
			""");

		json.Should().Contain("\"message\":\"hello\"");
		json.Should().Contain("\"host\"", "the defaults include the host, which the other test turns off");
	}
}
