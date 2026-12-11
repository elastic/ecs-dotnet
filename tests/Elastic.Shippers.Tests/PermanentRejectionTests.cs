// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text;
using AwesomeAssertions;
using Elastic.Serilog.Sinks;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using Serilog.Core;
using Serilog.Debugging;
using Serilog.Events;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// An item that Elasticsearch rejects for good (a 400: the document does not fit the mapping) is not sent again: it would be rejected
/// again. It is not lost to the shipper either, the answer of the cluster is what says so: it is reported to the SelfLog, with its status,
/// and the failure listener (which hears of events lost to an export that failed) hears nothing. The items next to it are stored.
/// </summary>
public class PermanentRejectionTests
{
	private static readonly DateTimeOffset Moment = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

	private const string OneRejectedOneStored =
		"{\"errors\":true,\"items\":["
		+ "{\"create\":{\"status\":400,\"error\":{\"type\":\"mapper_parsing_exception\",\"reason\":\"failed to parse\"}}},"
		+ "{\"create\":{\"status\":201}}]}";

	// SelfLog is one writer for the process: no other test may run while this one has it
	[Test, NotInParallel, Timeout(30_000)]
	public void ARejectedItemIsReportedToTheSelfLogAndNotSentAgain(CancellationToken cancellationToken)
	{
		var cluster = new CountingCluster(OneRejectedOneStored);
		var listener = new Listener();
		var selfLog = new List<string>();
		var done = new CountdownEvent(1);
		SelfLog.Enable(line => { lock (selfLog) { selfLog.Add(line); } });
		try
		{
			using (var sink = new ElasticsearchSink(new ElasticsearchSinkOptions(new DistributedTransport(new TransportConfigurationDescriptor(
				new SingleNodePool(new Uri("http://localhost:9200")), invoker: cluster, productRegistration: ElasticsearchProductRegistration.Default)))
			{
				ConfigureChannel = c =>
				{
					c.BufferOptions.WaitHandle = done;
					c.BufferOptions.OutboundBufferMaxSize = 2;
					c.BufferOptions.ExportBackoffPeriod = _ => TimeSpan.Zero;
				}
			}))
			{
				((ISetLoggingFailureListener)sink).SetFailureListener(listener);
				sink.Emit(Event());
				sink.Emit(Event());
				done.Wait(cancellationToken);
			}
		}
		finally
		{
			SelfLog.Disable();
		}

		cluster.Bulks.Should().Be(1, "a rejection for good is not sent again");
		selfLog.Should().Contain(l => l.Contains("Failed to create document") && l.Contains("400"), "the rejection is reported with its status");
		listener.Failures.Should().Be(0, "the events were not lost to a failed export");
	}

	private static LogEvent Event() =>
		new(Moment, LogEventLevel.Information, null, new MessageTemplate("hello", []), []);

	private sealed class Listener : ILoggingFailureListener
	{
		private int _failures;

		public int Failures => Volatile.Read(ref _failures);

		public void OnLoggingFailed(object sender, LoggingFailureKind kind, string message, IReadOnlyCollection<LogEvent>? events, Exception? exception) =>
			Interlocked.Increment(ref _failures);
	}

	/// <summary> Answers every bulk request with the same body and counts them </summary>
	private sealed class CountingCluster(string bulkBody) : IRequestInvoker
	{
		private readonly InMemoryRequestInvoker _bulk = new(Encoding.UTF8.GetBytes(bulkBody), statusCode: 200);
		private readonly InMemoryRequestInvoker _other = new(Encoding.UTF8.GetBytes("{}"), statusCode: 200);
		private int _bulks;

		public int Bulks => Volatile.Read(ref _bulks);

		public ResponseFactory ResponseFactory => _bulk.ResponseFactory;

		public TResponse Request<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
			where TResponse : TransportResponse, new() =>
			Pick(endpoint).Request<TResponse>(endpoint, boundConfiguration, postData);

		public Task<TResponse> RequestAsync<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData, CancellationToken cancellationToken)
			where TResponse : TransportResponse, new() =>
			Pick(endpoint).RequestAsync<TResponse>(endpoint, boundConfiguration, postData, cancellationToken);

		private InMemoryRequestInvoker Pick(Endpoint endpoint)
		{
			if (!endpoint.Uri.AbsolutePath.Contains("_bulk", StringComparison.Ordinal))
				return _other;
			Interlocked.Increment(ref _bulks);
			return _bulk;
		}

		public void Dispose() { }
	}
}
