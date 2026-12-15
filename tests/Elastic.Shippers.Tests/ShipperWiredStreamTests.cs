// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using AwesomeAssertions;
using Elastic.CommonSchema;
using Elastic.Extensions.Logging;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Mapping;
using Elastic.Serilog.Sinks;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NLog;
using NLog.Config;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// Every shipper can write to the Elasticsearch wired streams, <c>logs.ecs</c> and the others, as well as to a data stream or an index (#570):
/// a <c>create</c> bulk request to <c>&lt;stream&gt;/_bulk</c>, and nothing is bootstrapped.
/// </summary>
public class ShipperWiredStreamTests
{
	private static readonly DateTimeOffset Moment = new(2026, 12, 11, 23, 30, 0, TimeSpan.Zero);

	private static ITransport Transport(IRequestInvoker invoker) =>
		new DistributedTransport(new TransportConfigurationDescriptor(new SingleNodePool(new Uri("http://localhost:9200")), invoker: invoker,
			productRegistration: ElasticsearchProductRegistration.Default));

	private static void AssertWired(string request, BulkRecorder cluster, string stream)
	{
		request.Should().StartWith($"/{stream}/_bulk");
		request.Should().Contain("\"create\"").And.NotContain("\"index\"");
		cluster.Requests.Should().OnlyContain(r => r.EndsWith("/_bulk", StringComparison.Ordinal), "a wired stream is managed by Elasticsearch: nothing is registered or checked");
	}

	[Test, Timeout(30_000)]
	[Arguments(WiredStreamIngestEndpoint.LogsEcs, "logs.ecs")]
	[Arguments(WiredStreamIngestEndpoint.LogsOtel, "logs.otel")]
	[Arguments(WiredStreamIngestEndpoint.Logs, "logs")]
	public async Task TheSerilogSinkWritesToTheWiredStream(WiredStreamIngestEndpoint endpoint, string stream, CancellationToken cancellationToken)
	{
		var cluster = new BulkRecorder();
		using (var sink = new ElasticsearchSink(new ElasticsearchSinkOptions(Transport(cluster))
		{
			WiredStream = endpoint,
			// a bootstrap that is asked for is not done for a stream Elasticsearch manages
			BootstrapMethod = BootstrapMethod.Failure,
			IlmPolicy = "ignored",
			IndexFormat = "ignored",
			ConfigureChannel = c => c.BufferOptions.OutboundBufferMaxSize = 1
		}))
			sink.Emit(new global::Serilog.Events.LogEvent(Moment, global::Serilog.Events.LogEventLevel.Information, null, new global::Serilog.Events.MessageTemplate("hello", []), []));

		AssertWired(await cluster.Request(), cluster, stream);
	}

	[Test, Timeout(30_000)]
	[Arguments("LogsEcs", "logs.ecs")]
	[Arguments("logsotel", "logs.otel")]
	public async Task TheNLogTargetWritesToTheWiredStream(string name, string stream, CancellationToken cancellationToken)
	{
		var cluster = new BulkRecorder();
		var target = new global::NLog.Targets.ElasticsearchTarget
		{
			RequestInvoker = cluster, Name = "elastic", OutboundBufferMaxSize = 1, WiredStream = name, IndexFormat = "ignored"
		};
		var logFactory = new LogFactory();
		var config = new LoggingConfiguration(logFactory);
		config.AddRule(NLog.LogLevel.Trace, NLog.LogLevel.Fatal, target);
		logFactory.Configuration = config;

		logFactory.GetLogger("wired").Info("hello");

		AssertWired(await cluster.Request(), cluster, stream);
		logFactory.Shutdown();
	}

	[Test]
	public void TheNLogTargetRefusesAStreamThatIsNoEndpoint()
	{
		var target = new global::NLog.Targets.ElasticsearchTarget { RequestInvoker = new BulkRecorder(), Name = "elastic", WiredStream = "logs.nope" };
		var logFactory = new LogFactory { ThrowConfigExceptions = true };
		var config = new LoggingConfiguration(logFactory);
		config.AddRule(NLog.LogLevel.Trace, NLog.LogLevel.Fatal, target);

		var act = () => logFactory.Configuration = config;

		act.Should().Throw<Exception>().Which.ToString().Should().Contain("LogsEcs").And.Contain("logs.nope");
	}

	[Test, Timeout(30_000)]
	public async Task TheLoggerProviderWritesToTheWiredStream(CancellationToken cancellationToken)
	{
		var cluster = new BulkRecorder();
		var options = new ElasticsearchLoggerOptions
		{
			Transport = Transport(cluster), WiredStream = WiredStreamIngestEndpoint.LogsEcs, BootstrapMethod = BootstrapMethod.Failure, Index = new IndexNameOptions { Format = "ignored" }
		};
		using var provider = new ElasticsearchLoggerProvider(new StaticOptionsMonitor(options), [new SmallBuffer()]);

		provider.CreateLogger("wired").LogInformation("hello");

		AssertWired(await cluster.Request(), cluster, "logs.ecs");
	}

	[Test]
	public async Task TheChannelWritesCreateOperationsToTheEndpoint()
	{
		var cluster = new BulkRecorder();
		var options = new EcsWiredStreamChannelOptions<EcsDocument>(Transport(cluster));
		options.BufferOptions.OutboundBufferMaxSize = 1;
		options.Endpoint.Should().Be(WiredStreamIngestEndpoint.LogsEcs);
		using var channel = new EcsWiredStreamChannel<EcsDocument>(options);

		channel.TryWrite(new EcsDocument { Timestamp = Moment, Message = "hello" }).Should().BeTrue();

		AssertWired(await cluster.Request(), cluster, "logs.ecs");
	}

	private sealed class SmallBuffer : IChannelSetup
	{
		public void ConfigureChannel(IngestChannelOptionsBase<Elastic.Extensions.Logging.LogEvent> channelOptions) =>
			channelOptions.BufferOptions.OutboundBufferMaxSize = 1;
	}

	private sealed class StaticOptionsMonitor(ElasticsearchLoggerOptions value) : IOptionsMonitor<ElasticsearchLoggerOptions>
	{
		public ElasticsearchLoggerOptions CurrentValue => value;
		public ElasticsearchLoggerOptions Get(string? name) => value;
		public IDisposable? OnChange(Action<ElasticsearchLoggerOptions, string?> listener) => null;
	}
}
