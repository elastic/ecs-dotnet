// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Collections.Concurrent;
using Elastic.Extensions.Logging;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch;
using Elastic.Serilog.Sinks;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using AwesomeAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NLog;
using NLog.Config;
using Serilog.Core;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// Bootstrapping the templates is a request to Elasticsearch. The channel does it before its first export, on its own thread:
/// building a shipper does not wait for the cluster, and a failed bootstrap is reported through the shipper instead of thrown.
/// </summary>
public class BootstrapOffConstructorTests
{
	// the cluster does not answer until it is opened: a constructor that waited for the bootstrap would hang, and the timeout fails the test
	private static readonly DateTimeOffset Moment = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

	[Test, Timeout(30_000)]
	public async Task SerilogSinkDoesNotWaitForTheBootstrap(CancellationToken cancellationToken)
	{
		var cluster = new GatedCluster();
		using var sink = new ElasticsearchSink(SinkOptions(cluster));

		cluster.PutsSoFar.Should().Be(0, "nothing is registered before the first export");
		cluster.Open();
		sink.Emit(Event());
		await cluster.WaitForPut();
	}

	[Test, Timeout(30_000)]
	public async Task LoggerProviderDoesNotWaitForTheBootstrap(CancellationToken cancellationToken)
	{
		var cluster = new GatedCluster();
		var options = new ElasticsearchLoggerOptions { Transport = Transport(cluster), BootstrapMethod = BootstrapMethod.Failure };
		using var provider = new ElasticsearchLoggerProvider(new StaticOptionsMonitor(options), [new QuickFlush()]);

		cluster.PutsSoFar.Should().Be(0, "nothing is registered before the first export");
		cluster.Open();
		provider.CreateLogger("bootstrap").LogInformation("hello");
		await cluster.WaitForPut();
	}

	[Test, Timeout(30_000)]
	public async Task NLogTargetDoesNotWaitForTheBootstrap(CancellationToken cancellationToken)
	{
		var cluster = new GatedCluster();
		var target = new global::NLog.Targets.ElasticsearchTarget
		{
			RequestInvoker = cluster, Name = "elastic", BootstrapMethod = BootstrapMethod.Failure, OutboundBufferMaxLifetimeSeconds = 1
		};
		var logFactory = new LogFactory();
		var config = new LoggingConfiguration(logFactory);
		config.AddRule(NLog.LogLevel.Trace, NLog.LogLevel.Fatal, target);

		logFactory.Configuration = config;

		cluster.PutsSoFar.Should().Be(0, "nothing is registered before the first export");
		cluster.Open();
		logFactory.GetLogger("bootstrap").Info("hello");
		await cluster.WaitForPut();
		logFactory.Shutdown();
	}

	[Test, Timeout(30_000)]
	public async Task SerilogSinkReportsAFailedBootstrapToTheFailureListener(CancellationToken cancellationToken)
	{
		var cluster = new GatedCluster(failWith: 500);
		using var sink = new ElasticsearchSink(SinkOptions(cluster));
		var listener = new Listener();
		((ISetLoggingFailureListener)sink).SetFailureListener(listener);

		cluster.Open();
		sink.Emit(Event());

		var failure = await listener.First.Task.WaitAsync(TimeSpan.FromSeconds(10));
		failure.Should().Contain("Failure");
	}

	private static ElasticsearchSinkOptions SinkOptions(IRequestInvoker cluster) =>
		new(Transport(cluster))
		{
			BootstrapMethod = BootstrapMethod.Failure,
			// the default lifetime of a buffer is 10 seconds
			ConfigureChannel = c => c.BufferOptions.OutboundBufferMaxLifetime = TimeSpan.FromSeconds(1)
		};

	private static global::Serilog.Events.LogEvent Event() =>
		new(Moment, global::Serilog.Events.LogEventLevel.Information, null, new global::Serilog.Events.MessageTemplate("hello", []), []);

	private sealed class QuickFlush : IChannelSetup
	{
		public void ConfigureChannel(IngestChannelOptionsBase<Elastic.Extensions.Logging.LogEvent> channelOptions) =>
			channelOptions.BufferOptions.OutboundBufferMaxLifetime = TimeSpan.FromSeconds(1);
	}

	private static ITransport Transport(IRequestInvoker invoker) =>
		new DistributedTransport(new TransportConfigurationDescriptor(
			new SingleNodePool(new Uri("http://localhost:9200")),
			invoker: invoker,
			productRegistration: ElasticsearchProductRegistration.Default));

	private sealed class Listener : ILoggingFailureListener
	{
		public TaskCompletionSource<string> First { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public void OnLoggingFailed(object sender, LoggingFailureKind kind, string message, IReadOnlyCollection<global::Serilog.Events.LogEvent>? events, Exception? exception) =>
			First.TrySetResult(message);
	}

	private sealed class StaticOptionsMonitor(ElasticsearchLoggerOptions value) : IOptionsMonitor<ElasticsearchLoggerOptions>
	{
		public ElasticsearchLoggerOptions CurrentValue => value;
		public ElasticsearchLoggerOptions Get(string? name) => value;
		public IDisposable? OnChange(Action<ElasticsearchLoggerOptions, string?> listener) => null;
	}

	/// <summary> Holds every request until it is opened. HEAD finds nothing, so the bootstrap goes on to write the templates. </summary>
	private sealed class GatedCluster(int failWith = 200) : IRequestInvoker
	{
		private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource _put = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly InMemoryRequestInvoker _ok = new([], statusCode: 200);
		private readonly InMemoryRequestInvoker _missing = new([], statusCode: 404);
		private readonly InMemoryRequestInvoker _failing = new([], statusCode: failWith);
		private readonly ConcurrentQueue<string> _requests = new();

		public ResponseFactory ResponseFactory => _ok.ResponseFactory;

		public void Open() => _gate.TrySetResult();

		public int PutsSoFar => _puts;
		private int _puts;

		public Task WaitForPut() => _put.Task.WaitAsync(TimeSpan.FromSeconds(10));

		public TResponse Request<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
			where TResponse : TransportResponse, new()
		{
			_gate.Task.Wait();
			return Pick(endpoint).Request<TResponse>(endpoint, boundConfiguration, postData);
		}

		public async Task<TResponse> RequestAsync<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData, CancellationToken cancellationToken)
			where TResponse : TransportResponse, new()
		{
			await _gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
			return await Pick(endpoint).RequestAsync<TResponse>(endpoint, boundConfiguration, postData, cancellationToken).ConfigureAwait(false);
		}

		private InMemoryRequestInvoker Pick(Endpoint endpoint)
		{
			if (endpoint.Method == Elastic.Transport.HttpMethod.HEAD)
				return failWith != 200 ? _failing : _missing;
			if (endpoint.Method == Elastic.Transport.HttpMethod.PUT)
			{
				Interlocked.Increment(ref _puts);
				_put.TrySetResult();
			}
			return failWith != 200 ? _failing : _ok;
		}

		public void Dispose() { }
	}
}
