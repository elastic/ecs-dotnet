// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text;
using AwesomeAssertions;
using Elastic.Ingest.Elasticsearch;
using Elastic.Serilog.Sinks;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using Serilog.Events;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// Disposing a channel of Elastic.Ingest.Elasticsearch is not a flush: it waits one backoff period for the export that runs and abandons
/// the rest. The bootstrap now runs inside that export, so a shipper that is disposed right after it logged (a short lived program)
/// has to drain the channel first. The backoff is zero here: only a drain gets the events to the cluster.
/// </summary>
public class DisposeDrainTests
{
	private static readonly DateTimeOffset Moment = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

	[Test, Timeout(30_000)]
	public void SerilogSinkExportsWhatItAcceptedBeforeItIsDisposed(CancellationToken cancellationToken)
	{
		var cluster = new Cluster();
		var sink = new ElasticsearchSink(new ElasticsearchSinkOptions(new DistributedTransport(new TransportConfigurationDescriptor(
			new SingleNodePool(new Uri("http://localhost:9200")), invoker: cluster, productRegistration: ElasticsearchProductRegistration.Default)))
		{
			BootstrapMethod = BootstrapMethod.Failure,
			ConfigureChannel = c => c.BufferOptions.ExportBackoffPeriod = _ => TimeSpan.Zero
		});

		sink.Emit(new LogEvent(Moment, LogEventLevel.Information, null, new MessageTemplate("hello", []), []));
		sink.Dispose();

		cluster.Templates.Should().BeGreaterThan(0, "the bootstrap ran before the export");
		cluster.Bulks.Should().Be(1, "the event reached the cluster before the sink was gone");
	}

	/// <summary> Finds no template, accepts every write, and counts the bulk requests </summary>
	private sealed class Cluster : IRequestInvoker
	{
		private readonly InMemoryRequestInvoker _ok = new(Encoding.UTF8.GetBytes("{\"errors\":false,\"items\":[{\"create\":{\"status\":201}}]}"), statusCode: 200);
		private readonly InMemoryRequestInvoker _missing = new([], statusCode: 404);
		private int _bulks;
		private int _templates;

		public int Bulks => _bulks;
		public int Templates => _templates;

		public ResponseFactory ResponseFactory => _ok.ResponseFactory;

		public TResponse Request<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
			where TResponse : TransportResponse, new() =>
			Pick(endpoint).Request<TResponse>(endpoint, boundConfiguration, postData);

		public Task<TResponse> RequestAsync<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData, CancellationToken cancellationToken)
			where TResponse : TransportResponse, new() =>
			Pick(endpoint).RequestAsync<TResponse>(endpoint, boundConfiguration, postData, cancellationToken);

		private InMemoryRequestInvoker Pick(Endpoint endpoint)
		{
			var path = endpoint.Uri.AbsolutePath;
			if (path.Contains("_bulk", StringComparison.Ordinal))
				Interlocked.Increment(ref _bulks);
			if (endpoint.Method == Elastic.Transport.HttpMethod.HEAD)
				return _missing;
			if (endpoint.Method == Elastic.Transport.HttpMethod.PUT && path.Contains("_index_template", StringComparison.Ordinal))
				Interlocked.Increment(ref _templates);
			return _ok;
		}

		public void Dispose() { }
	}
}
