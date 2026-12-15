// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Elastic.Extensions.Logging;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch;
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
/// A shipper that sends the events itself is the <c>agent</c> of them, with its own assembly as the type and its version (#336). A formatter that writes to a file is
/// not: the agent that collects the file adds its own, and ours next to it is a mix of the two.
/// </summary>
public class ShipperAgentTests
{
	private static readonly DateTimeOffset Moment = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

	[Test, Timeout(30_000)]
	public async Task TheSerilogSinkIsTheAgent(CancellationToken cancellationToken)
	{
		var cluster = new BulkRecorder();
		using (var sink = new ElasticsearchSink(new ElasticsearchSinkOptions(Transport(cluster))
		{
			ConfigureChannel = c => c.BufferOptions.OutboundBufferMaxSize = 1
		}))
			sink.Emit(new global::Serilog.Events.LogEvent(Moment, global::Serilog.Events.LogEventLevel.Information, null, new global::Serilog.Events.MessageTemplate("hello", []), []));

		(await cluster.AgentType()).Should().Be("Elastic.Serilog.Sinks");
	}

	[Test, Timeout(30_000)]
	public async Task TheNLogTargetIsTheAgent(CancellationToken cancellationToken)
	{
		var cluster = new BulkRecorder();
		var target = new global::NLog.Targets.ElasticsearchTarget { RequestInvoker = cluster, Name = "elastic", OutboundBufferMaxSize = 1 };
		var logFactory = new LogFactory();
		var config = new LoggingConfiguration(logFactory);
		config.AddRule(NLog.LogLevel.Trace, NLog.LogLevel.Fatal, target);
		logFactory.Configuration = config;

		logFactory.GetLogger("agent").Info("hello");

		(await cluster.AgentType()).Should().Be("Elastic.CommonSchema.NLog");
		logFactory.Shutdown();
	}

	[Test, Timeout(30_000)]
	public async Task TheLoggerProviderIsTheAgent(CancellationToken cancellationToken)
	{
		var cluster = new BulkRecorder();
		var options = new ElasticsearchLoggerOptions { Transport = Transport(cluster) };
		using var provider = new ElasticsearchLoggerProvider(new StaticOptionsMonitor(options), [new SmallBuffer()]);

		provider.CreateLogger("agent").LogInformation("hello");

		(await cluster.AgentType()).Should().Be("Elastic.Extensions.Logging");
	}

	private static ITransport Transport(IRequestInvoker invoker) =>
		new DistributedTransport(new TransportConfigurationDescriptor(new SingleNodePool(new Uri("http://localhost:9200")), invoker: invoker,
			productRegistration: ElasticsearchProductRegistration.Default));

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

	/// <summary> Answers every request, and keeps the first bulk body </summary>
	private sealed class BulkRecorder : IRequestInvoker
	{
		private readonly InMemoryRequestInvoker _ok = new(Encoding.UTF8.GetBytes("{\"errors\":false,\"items\":[{\"create\":{\"status\":201}}]}"), statusCode: 200);
		private readonly TaskCompletionSource<string> _body = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public ResponseFactory ResponseFactory => _ok.ResponseFactory;

		/// <summary> The <c>agent.type</c> of the document in the first bulk request, or an empty string when it has no agent </summary>
		public async Task<string> AgentType()
		{
			var body = await _body.Task.WaitAsync(TimeSpan.FromSeconds(20));
			var lines = body.Split('\n', StringSplitOptions.RemoveEmptyEntries);
			lines.Length.Should().BeGreaterThan(1, "a bulk request has an action line and a document line, this one is: {0}", body);
			var document = JsonDocument.Parse(lines[1]);
			return document.RootElement.TryGetProperty("agent", out var agent) && agent.TryGetProperty("type", out var type) ? type.GetString() ?? "" : "";
		}

		public TResponse Request<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
			where TResponse : TransportResponse, new()
		{
			Record(endpoint, boundConfiguration, postData);
			return _ok.Request<TResponse>(endpoint, boundConfiguration, postData);
		}

		public Task<TResponse> RequestAsync<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData, CancellationToken cancellationToken)
			where TResponse : TransportResponse, new()
		{
			return RecordAsync<TResponse>(endpoint, boundConfiguration, postData, cancellationToken);
		}

		private async Task<TResponse> RecordAsync<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData, CancellationToken cancellationToken)
			where TResponse : TransportResponse, new()
		{
			if (postData is not null && endpoint.Uri.AbsolutePath.Contains("_bulk", StringComparison.Ordinal))
			{
				using var stream = new MemoryStream();
				await postData.WriteAsync(stream, boundConfiguration.ConnectionSettings, false, cancellationToken).ConfigureAwait(false);
				_body.TrySetResult(Encoding.UTF8.GetString(stream.ToArray()));
			}
			return await _ok.RequestAsync<TResponse>(endpoint, boundConfiguration, postData, cancellationToken).ConfigureAwait(false);
		}

		private void Record(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
		{
			if (postData is null || !endpoint.Uri.AbsolutePath.Contains("_bulk", StringComparison.Ordinal))
				return;
			using var stream = new MemoryStream();
			postData.Write(stream, boundConfiguration.ConnectionSettings, false);
			_body.TrySetResult(Encoding.UTF8.GetString(stream.ToArray()));
		}

		public void Dispose() { }
	}
}
