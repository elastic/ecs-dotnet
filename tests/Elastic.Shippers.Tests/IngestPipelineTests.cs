// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text;
using AwesomeAssertions;
using Elastic.Serilog.Sinks;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using Serilog.Events;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary> The sink has no option of its own for an ingest pipeline (#517), it is a property of the channel options that <c>ConfigureChannel</c> hands out </summary>
public class IngestPipelineTests
{
	private static readonly DateTimeOffset Moment = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

	[Test, Timeout(30_000)]
	[Arguments("my-pipeline")]
	[Arguments(null)]
	public void TheBulkRequestNamesThePipelineOfTheChannel(string? pipeline, CancellationToken cancellationToken)
	{
		var cluster = new Recorder();
		var done = new CountdownEvent(1);
		using (var sink = new ElasticsearchSink(new ElasticsearchSinkOptions(new DistributedTransport(new TransportConfigurationDescriptor(
			new SingleNodePool(new Uri("http://localhost:9200")), invoker: cluster, productRegistration: ElasticsearchProductRegistration.Default)))
		{
			ConfigureChannel = c =>
			{
				c.Pipeline = pipeline;
				c.BufferOptions.WaitHandle = done;
				c.BufferOptions.OutboundBufferMaxSize = 1;
			}
		}))
		{
			sink.Emit(new LogEvent(Moment, LogEventLevel.Information, null, new MessageTemplate("hello", []), []));
			done.Wait(cancellationToken);
		}

		var bulk = cluster.Bulks.Should().ContainSingle().Subject;
		bulk.Should().StartWith("/logs-dotnet-default/_bulk?");
		var parameters = bulk[(bulk.IndexOf('?') + 1)..].Split('&');
		if (pipeline is null)
			parameters.Should().NotContain(p => p.StartsWith("pipeline=", StringComparison.Ordinal));
		else
			parameters.Should().Contain("pipeline=" + pipeline);
	}

	private sealed class Recorder : IRequestInvoker
	{
		private readonly InMemoryRequestInvoker _ok = new(Encoding.UTF8.GetBytes("{\"errors\":false,\"items\":[{\"create\":{\"status\":201}}]}"), statusCode: 200);

		public List<string> Bulks { get; } = [];

		public ResponseFactory ResponseFactory => _ok.ResponseFactory;

		public TResponse Request<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
			where TResponse : TransportResponse, new()
		{
			Record(endpoint);
			return _ok.Request<TResponse>(endpoint, boundConfiguration, postData);
		}

		public Task<TResponse> RequestAsync<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData, CancellationToken cancellationToken)
			where TResponse : TransportResponse, new()
		{
			Record(endpoint);
			return _ok.RequestAsync<TResponse>(endpoint, boundConfiguration, postData, cancellationToken);
		}

		private void Record(Endpoint endpoint)
		{
			if (endpoint.Uri.AbsolutePath.Contains("_bulk", StringComparison.Ordinal))
				lock (Bulks) Bulks.Add(endpoint.Uri.PathAndQuery);
		}

		public void Dispose() { }
	}
}
