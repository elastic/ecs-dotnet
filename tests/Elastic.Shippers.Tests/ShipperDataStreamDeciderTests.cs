// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using AwesomeAssertions;
using Elastic.CommonSchema;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Serilog.Sinks;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using Serilog.Events;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// A data stream per event (#427): the bulk request goes to <c>_bulk</c> and each <c>create</c> action names its own data stream.
/// </summary>
public class ShipperDataStreamDeciderTests
{
	private static readonly DateTimeOffset Moment = new(2026, 12, 11, 23, 30, 0, TimeSpan.Zero);

	private static ITransport Transport(IRequestInvoker invoker) =>
		new DistributedTransport(new TransportConfigurationDescriptor(new SingleNodePool(new Uri("http://localhost:9200")), invoker: invoker,
			productRegistration: ElasticsearchProductRegistration.Default));

	private static LogEvent Event(LogEventLevel level) => new(Moment, level, null, new MessageTemplate("hello", []), []);

	private static string[] Headers(string request) =>
		request.Split('\n').Where(l => l.StartsWith("{\"create\"", StringComparison.Ordinal)).ToArray();

	[Test, Timeout(30_000)]
	public async Task TheSerilogSinkWritesEachEventToTheDataStreamTheDeciderNames(CancellationToken cancellationToken)
	{
		var cluster = new BulkRecorder();
		using (var sink = new ElasticsearchSink(new ElasticsearchSinkOptions(Transport(cluster))
		{
			DataStream = new DataStreamName("logs", "fallback", "default"),
			DataStreamDecider = e => e.Level == LogEventLevel.Debug ? null : new DataStreamName("logs", "app", e.Level.ToString().ToLowerInvariant()),
			ConfigureChannel = c => c.BufferOptions.OutboundBufferMaxSize = 4
		}))
		{
			sink.Emit(Event(LogEventLevel.Information));
			sink.Emit(Event(LogEventLevel.Warning));
			sink.Emit(Event(LogEventLevel.Debug));
			sink.Emit(Event(LogEventLevel.Error));
		}

		var request = await cluster.Request();
		request.Should().MatchRegex("^/?_bulk\\?");
		var headers = Headers(request);
		headers.Should().HaveCount(4);
		headers[0].Should().Contain("\"_index\":\"logs-app-information\"");
		headers[1].Should().Contain("\"_index\":\"logs-app-warning\"");
		headers[2].Should().Contain("\"_index\":\"logs-fallback-default\"", "the decider returned null");
		headers[3].Should().Contain("\"_index\":\"logs-app-error\"");
	}

	[Test, Timeout(30_000)]
	public async Task WithoutADeciderTheRequestGoesToTheDataStream(CancellationToken cancellationToken)
	{
		var cluster = new BulkRecorder();
		using (var sink = new ElasticsearchSink(new ElasticsearchSinkOptions(Transport(cluster))
		{
			DataStream = new DataStreamName("logs", "app", "default"),
			ConfigureChannel = c => c.BufferOptions.OutboundBufferMaxSize = 1
		}))
			sink.Emit(Event(LogEventLevel.Information));

		var request = await cluster.Request();
		request.Should().StartWith("/logs-app-default/_bulk");
		request.Should().NotContain("_index");
	}

	[Test, Timeout(30_000)]
	public async Task TheChannelTakesTheDeciderFromItsOptionsAndCanRequireADataStream(CancellationToken cancellationToken)
	{
		var cluster = new BulkRecorder();
		var options = new EcsDataStreamChannelOptions<EcsDocument>(Transport(cluster), new DataStreamName("logs", "fallback"))
		{
			DataStreamDecider = d => d.Tags?.Contains("audit") == true ? new DataStreamName("logs", "audit", "prod") : null,
			RequireDataStream = true,
			BootstrapMethod = BootstrapMethod.None
		};
		options.BufferOptions.OutboundBufferMaxSize = 2;
		using (var channel = new EcsDataStreamChannel<EcsDocument>(options))
		{
			channel.TryWrite(new EcsDocument { Timestamp = Moment, Tags = ["audit"] });
			channel.TryWrite(new EcsDocument { Timestamp = Moment });
		}

		var headers = Headers(await cluster.Request());
		headers.Should().HaveCount(2);
		headers[0].Should().Contain("\"_index\":\"logs-audit-prod\"").And.Contain("\"require_data_stream\":true");
		headers[1].Should().Contain("\"_index\":\"logs-fallback-default\"").And.Contain("\"require_data_stream\":true");
	}
}
