// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Collections.Concurrent;
using System.Diagnostics;
using Elastic.Extensions.Logging;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch;
using Elastic.Serilog.Sinks;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using AwesomeAssertions;
using Microsoft.Extensions.Options;
using NLog;
using NLog.Config;
using Serilog.Core;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// Bootstrapping the templates is a request to Elasticsearch. The shippers do it in the background, so building one does not wait
/// for the cluster, and a failure is reported instead of thrown.
/// </summary>
public class BootstrapOffConstructorTests
{
	private static readonly TimeSpan Quick = TimeSpan.FromSeconds(1.5);

	[Test]
	public async Task SerilogSinkDoesNotWaitForTheBootstrap()
	{
		var cluster = new GatedCluster();
		var stopwatch = Stopwatch.StartNew();
		using var sink = new ElasticsearchSink(new ElasticsearchSinkOptions(Transport(cluster)) { BootstrapMethod = BootstrapMethod.Failure });
		stopwatch.Stop();

		stopwatch.Elapsed.Should().BeLessThan(Quick);
		cluster.Open();
		await cluster.WaitForPut();
	}

	[Test]
	public async Task LoggerProviderDoesNotWaitForTheBootstrap()
	{
		var cluster = new GatedCluster();
		var options = new ElasticsearchLoggerOptions { Transport = Transport(cluster), BootstrapMethod = BootstrapMethod.Failure };
		var stopwatch = Stopwatch.StartNew();
		using var provider = new ElasticsearchLoggerProvider(new StaticOptionsMonitor(options), []);
		stopwatch.Stop();

		stopwatch.Elapsed.Should().BeLessThan(Quick);
		cluster.Open();
		await cluster.WaitForPut();
	}

	[Test]
	public async Task NLogTargetDoesNotWaitForTheBootstrap()
	{
		var cluster = new GatedCluster();
		var target = new global::NLog.Targets.ElasticsearchTarget { RequestInvoker = cluster, Name = "elastic", BootstrapMethod = BootstrapMethod.Failure };
		var logFactory = new LogFactory();
		var config = new LoggingConfiguration(logFactory);
		config.AddRule(NLog.LogLevel.Trace, NLog.LogLevel.Fatal, target);

		var stopwatch = Stopwatch.StartNew();
		logFactory.Configuration = config;
		stopwatch.Stop();

		stopwatch.Elapsed.Should().BeLessThan(Quick);
		cluster.Open();
		await cluster.WaitForPut();
		logFactory.Shutdown();
	}

	[Test]
	public async Task SerilogSinkReportsAFailedBootstrapToTheFailureListener()
	{
		var cluster = new GatedCluster(failWith: 500);
		using var sink = new ElasticsearchSink(new ElasticsearchSinkOptions(Transport(cluster)) { BootstrapMethod = BootstrapMethod.Failure });
		var listener = new Listener();
		((ISetLoggingFailureListener)sink).SetFailureListener(listener);

		cluster.Open();

		var failure = await listener.First.Task.WaitAsync(TimeSpan.FromSeconds(10));
		failure.Should().Contain("bootstrap");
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
				_put.TrySetResult();
			return failWith != 200 ? _failing : _ok;
		}

		public void Dispose() { }
	}
}
