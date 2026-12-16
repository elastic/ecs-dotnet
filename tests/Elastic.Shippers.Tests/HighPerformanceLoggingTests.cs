// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text.Json;
using AwesomeAssertions;
using Elastic.Channels;
using Elastic.Extensions.Logging;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// The Elastic provider with the ways to log that Microsoft calls high performance
/// (https://learn.microsoft.com/dotnet/core/extensions/logging/high-performance-logging): the extension methods, <c>LoggerMessage.Define</c>,
/// the <c>[LoggerMessage]</c> source generator, and scopes from a template and from <c>DefineScope</c>. All of them reach a provider as a struct that is a list of pairs
/// with <c>{OriginalFormat}</c> in it; what the document gets from each is what these tests say.
/// </summary>
public partial class HighPerformanceLoggingTests
{
	private static readonly Action<ILogger, string, int, Exception?> Defined =
		LoggerMessage.Define<string, int>(LogLevel.Information, new EventId(5, "Defined"), "Hello {Name} {Count}");

	private static readonly Func<ILogger, int, IDisposable?> DefinedScope = LoggerMessage.DefineScope<int>("DefinedScope {ScopeId}");

	[LoggerMessage(EventId = 77, EventName = "Generated", Level = LogLevel.Information, Message = "Hello {Name} {Count}")]
	private static partial void Generated(ILogger logger, string name, int count);

	[LoggerMessage(EventId = 78, EventName = "Failed", Level = LogLevel.Error, Message = "Failed {Name}")]
	private static partial void GeneratedWithException(ILogger logger, Exception exception, string name);

	[LoggerMessage(EventId = 79, Level = LogLevel.Information, Message = "No arguments")]
	private static partial void GeneratedWithoutArguments(ILogger logger);

	[LoggerMessage(EventId = 80, Level = LogLevel.Debug, Message = "Debug {Name}")]
	private static partial void GeneratedDebug(ILogger logger, string name);

	private sealed record Shipped(JsonElement Document);

	/// <summary> Logs through a <see cref="ILoggerFactory"/> that has the provider, and gives the first document of the first bulk request </summary>
	private static async Task<JsonElement> Log(Action<ILogger> log, LogLevel minimumLevel = LogLevel.Trace, int outboundSize = 1)
	{
		var cluster = new BulkRecorder();
		var options = new ElasticsearchLoggerOptions
		{
			Transport = new DistributedTransport(new TransportConfigurationDescriptor(new SingleNodePool(new Uri("http://localhost:9200")), invoker: cluster,
				productRegistration: ElasticsearchProductRegistration.Default))
		};
		using var provider = new ElasticsearchLoggerProvider(new StaticOptionsMonitor(options), [new Buffer(outboundSize)]);
		using var factory = LoggerFactory.Create(b => b.SetMinimumLevel(minimumLevel).AddProvider(provider));

		log(factory.CreateLogger("high.performance"));

		var request = await cluster.Request();
		var documents = request.Split('\n').Where(l => l.Length > 0 && !l.StartsWith("{\"create\"", StringComparison.Ordinal) && l.StartsWith('{')).ToArray();
		return JsonDocument.Parse(documents[0]).RootElement.Clone();
	}

	private static void AssertHello(JsonElement doc, int eventId, string? eventName)
	{
		doc.GetProperty("message").GetString().Should().Be("Hello world 42");
		doc.GetProperty("MessageTemplate").GetString().Should().Be("Hello {Name} {Count}");
		doc.GetProperty("log.level").GetString().Should().Be("Information");
		doc.GetProperty("log").GetProperty("logger").GetString().Should().Be("high.performance");
		doc.GetProperty("event").GetProperty("code").GetString().Should().Be(eventId.ToString());
		if (eventName is null)
			doc.GetProperty("event").TryGetProperty("action", out _).Should().BeFalse();
		else
			doc.GetProperty("event").GetProperty("action").GetString().Should().Be(eventName);
		// the string is a label, the number stays a number
		doc.GetProperty("labels").GetProperty("Name").GetString().Should().Be("world");
		doc.GetProperty("metadata").GetProperty("Count").GetInt32().Should().Be(42);
		doc.GetProperty("labels").TryGetProperty("Count", out _).Should().BeFalse();
	}

	[Test, Timeout(30_000)]
	public async Task AnExtensionMethodKeepsItsTemplateAndItsValues(CancellationToken cancellationToken) =>
		AssertHello(await Log(l => l.LogInformation("Hello {Name} {Count}", "world", 42)), 0, null);

	[Test, Timeout(30_000)]
	public async Task LoggerMessageDefineKeepsItsEventAndItsValues(CancellationToken cancellationToken) =>
		AssertHello(await Log(l => Defined(l, "world", 42, null)), 5, "Defined");

	[Test, Timeout(30_000)]
	public async Task ASourceGeneratedMessageKeepsItsEventAndItsValues(CancellationToken cancellationToken) =>
		AssertHello(await Log(l => Generated(l, "world", 42)), 77, "Generated");

	[Test, Timeout(30_000)]
	public async Task ASourceGeneratedMessageWithoutArgumentsHasItsTemplateAsTheMessage(CancellationToken cancellationToken)
	{
		var doc = await Log(l => GeneratedWithoutArguments(l));

		doc.GetProperty("message").GetString().Should().Be("No arguments");
		doc.GetProperty("MessageTemplate").GetString().Should().Be("No arguments");
		doc.GetProperty("event").GetProperty("code").GetString().Should().Be("79");
	}

	[Test, Timeout(30_000)]
	public async Task TheExceptionOfASourceGeneratedMessageIsTheErrorOfTheDocument(CancellationToken cancellationToken)
	{
		var doc = await Log(l => GeneratedWithException(l, new InvalidOperationException("boom"), "x"));

		doc.GetProperty("log.level").GetString().Should().Be("Error");
		doc.GetProperty("error").GetProperty("message").GetString().Should().Be("boom");
		doc.GetProperty("error").GetProperty("type").GetString().Should().Contain("InvalidOperationException");
		doc.GetProperty("labels").GetProperty("Name").GetString().Should().Be("x");
		doc.GetProperty("labels").TryGetProperty("exception", out _).Should().BeFalse("the exception is not a value of the template");
	}

	[Test, Timeout(30_000)]
	public async Task AScopeFromATemplateIsInTheScopesAndItsValuesAreData(CancellationToken cancellationToken)
	{
		var doc = await Log(l =>
		{
			using (l.BeginScope("Scope {ScopeId}", 5))
				GeneratedWithoutArguments(l);
		});

		doc.GetProperty("Scopes").EnumerateArray().Select(e => e.GetString()).Should().Equal("Scope 5");
		doc.GetProperty("metadata").GetProperty("ScopeId").GetInt32().Should().Be(5);
	}

	[Test, Timeout(30_000)]
	public async Task ADefinedScopeIsInTheScopesAndItsValuesAreData(CancellationToken cancellationToken)
	{
		var doc = await Log(l =>
		{
			using (DefinedScope(l, 9))
				GeneratedWithoutArguments(l);
		});

		doc.GetProperty("Scopes").EnumerateArray().Select(e => e.GetString()).Should().Equal("DefinedScope 9");
		doc.GetProperty("metadata").GetProperty("ScopeId").GetInt32().Should().Be(9);
	}

	[Test, Timeout(30_000)]
	public async Task ADictionaryScopeIsAScopeAndItsValuesAreLabels(CancellationToken cancellationToken)
	{
		var doc = await Log(l =>
		{
			using (l.BeginScope(new Dictionary<string, object> { ["Tenant"] = "t1", ["Region"] = "eu" }))
				GeneratedWithoutArguments(l);
		});

		doc.GetProperty("Scopes").EnumerateArray().Single().GetString().Should().Contain("Tenant=\"t1\"").And.Contain("Region=\"eu\"");
		doc.GetProperty("labels").GetProperty("Tenant").GetString().Should().Be("t1");
		doc.GetProperty("labels").GetProperty("Region").GetString().Should().Be("eu");
	}

	[Test, Timeout(30_000)]
	public async Task ALevelBelowTheMinimumNeverReachesTheProvider(CancellationToken cancellationToken)
	{
		var enabled = false;
		var doc = await Log(l =>
		{
			enabled = l.IsEnabled(LogLevel.Debug);
			// a disabled call does its work in the framework: the arguments are not even formatted
			GeneratedDebug(l, "dropped");
			l.LogDebug("dropped {Name}", "too");
			GeneratedWithoutArguments(l);
		}, minimumLevel: LogLevel.Information);

		enabled.Should().BeFalse();
		doc.GetProperty("message").GetString().Should().Be("No arguments");
	}

	private sealed class Buffer(int outboundSize) : IChannelSetup
	{
		public void ConfigureChannel(IngestChannelOptionsBase<LogEvent> channelOptions) =>
			channelOptions.BufferOptions.OutboundBufferMaxSize = outboundSize;
	}

	private sealed class StaticOptionsMonitor(ElasticsearchLoggerOptions value) : IOptionsMonitor<ElasticsearchLoggerOptions>
	{
		public ElasticsearchLoggerOptions CurrentValue => value;
		public ElasticsearchLoggerOptions Get(string? name) => value;
		public IDisposable? OnChange(Action<ElasticsearchLoggerOptions, string?> listener) => null;
	}
}
