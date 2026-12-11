// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text;
using AwesomeAssertions;
using Elastic.Serilog.Sinks;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using Serilog.Core;
using Serilog.Events;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// What Elastic.Ingest.Elasticsearch 1.0 does with a bulk request that fails, as the shippers see it: a request the cluster
/// answered with 429 or 503 is sent again, one that threw is not (it may have reached the cluster, and would be indexed twice).
/// </summary>
public class ExportRetryTests
{
	// a fixed moment: the tests read no clock
	private static readonly DateTimeOffset Moment = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

	private const string Ok = "{\"errors\":false,\"items\":[{\"create\":{\"status\":201}}]}";

	[Test, Timeout(30_000)]
	[Arguments(503)]
	[Arguments(429)]
	public void ABulkAnsweredWithBackPressureIsSentAgain(int status, CancellationToken cancellationToken)
	{
		var cluster = new BulkCluster(failures: 2, answer: status);
		var listener = new Listener();
		var done = new CountdownEvent(1);
		using var sink = Sink(cluster, done, listener);

		sink.Emit(Event());
		done.Wait(cancellationToken);

		cluster.Bulks.Should().Be(3, "two answers of {0} and the one that went through", status);
		listener.Failures.Should().BeEmpty();
	}

	[Test, Timeout(30_000)]
	public void ABulkThatThrewIsNotSentAgainAndIsReported(CancellationToken cancellationToken)
	{
		var cluster = new BulkCluster(failures: 1, answer: 200, throws: true);
		var listener = new Listener();
		var done = new CountdownEvent(1);
		using var sink = Sink(cluster, done, listener);

		sink.Emit(Event());
		// the export, retries included, is over when the buffer says so
		done.Wait(cancellationToken);

		cluster.Bulks.Should().Be(1, "a request that threw may have reached the cluster");
		listener.Failures.Should().ContainSingle("the event is reported as lost, once");
	}

	private static ElasticsearchSink Sink(IRequestInvoker cluster, CountdownEvent done, Listener listener)
	{
		var sink = new ElasticsearchSink(new ElasticsearchSinkOptions(new DistributedTransport(new TransportConfigurationDescriptor(
			new SingleNodePool(new Uri("http://localhost:9200")), invoker: cluster, productRegistration: ElasticsearchProductRegistration.Default)))
		{
			ConfigureChannel = c =>
			{
				c.BufferOptions.WaitHandle = done;
				c.BufferOptions.OutboundBufferMaxSize = 1;
				c.BufferOptions.ExportBackoffPeriod = _ => TimeSpan.Zero;
			}
		});
		((ISetLoggingFailureListener)sink).SetFailureListener(listener);
		return sink;
	}

	private static LogEvent Event() =>
		new(Moment, LogEventLevel.Information, null, new MessageTemplate("hello", []), []);

	private sealed class Listener : ILoggingFailureListener
	{
		public List<string> Failures { get; } = [];

		public void OnLoggingFailed(object sender, LoggingFailureKind kind, string message, IReadOnlyCollection<LogEvent>? events, Exception? exception)
		{
			lock (Failures) Failures.Add(message);
		}
	}

	/// <summary> Fails the first bulk requests, with a status or by throwing, then answers them </summary>
	private sealed class BulkCluster(int failures, int answer, bool throws = false) : IRequestInvoker
	{
		private readonly InMemoryRequestInvoker _ok = new(Encoding.UTF8.GetBytes(Ok), statusCode: 200);
		private readonly InMemoryRequestInvoker _failing = new([], statusCode: answer);
		private int _bulks;

		public int Bulks => _bulks;

		public ResponseFactory ResponseFactory => _ok.ResponseFactory;

		public TResponse Request<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
			where TResponse : TransportResponse, new() =>
			Pick(endpoint).Request<TResponse>(endpoint, boundConfiguration, postData);

		public Task<TResponse> RequestAsync<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData, CancellationToken cancellationToken)
			where TResponse : TransportResponse, new() =>
			Pick(endpoint).RequestAsync<TResponse>(endpoint, boundConfiguration, postData, cancellationToken);

		private InMemoryRequestInvoker Pick(Endpoint endpoint)
		{
			if (!endpoint.Uri.AbsolutePath.Contains("_bulk", StringComparison.Ordinal))
				return _ok;
			var n = Interlocked.Increment(ref _bulks);
			if (n > failures)
				return _ok;
			return throws ? throw new HttpRequestException("connection reset") : _failing;
		}

		public void Dispose() { }
	}
}
