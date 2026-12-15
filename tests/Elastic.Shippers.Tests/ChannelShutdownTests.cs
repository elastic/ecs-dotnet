// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text;
using AwesomeAssertions;
using Elastic.CommonSchema.Serilog;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

public class ChannelShutdownTests
{
	private sealed class CountingDisposable : IDisposable
	{
		public int Disposed;
		public void Dispose() => Disposed++;
	}

	private static (EcsDataStreamChannel<LogEventEcsDocument> Channel, Func<int> Bulks) Channel()
	{
		var bulks = 0;
		var invoker = new CountingInvoker(() => Interlocked.Increment(ref bulks));
		var config = new TransportConfigurationDescriptor(new SingleNodePool(new Uri("http://localhost:9200")), invoker: invoker, productRegistration: ElasticsearchProductRegistration.Default);
		var options = new EcsDataStreamChannelOptions<LogEventEcsDocument>(new DistributedTransport(config), new DataStreamName("logs", "dotnet"))
		{
			BootstrapMethod = BootstrapMethod.None
		};
		options.BufferOptions.ExportBackoffPeriod = _ => TimeSpan.Zero;
		return (new EcsDataStreamChannel<LogEventEcsDocument>(options), () => Volatile.Read(ref bulks));
	}

	[Test, Timeout(30_000)]
	public void WhatTheChannelAcceptedIsExportedThenTheChannelAndTheOwnedConfigurationAreDisposed(CancellationToken cancellationToken)
	{
		var (channel, bulks) = Channel();
		var owned = new CountingDisposable();
		channel.TryWrite(new LogEventEcsDocument()).Should().BeTrue();

		ChannelShutdown.DrainAndDispose(channel, owned, e => throw new InvalidOperationException("the drain does not fail", e));

		bulks().Should().Be(1, "the accepted event is exported before the channel goes");
		owned.Disposed.Should().Be(1);
		channel.TryWrite(new LogEventEcsDocument()).Should().BeFalse("the channel is disposed");
	}

	[Test, Timeout(30_000)]
	public void ATransportThatBelongsToTheApplicationHasNoConfigurationToDispose(CancellationToken cancellationToken)
	{
		var (channel, _) = Channel();

		var shutdown = () => ChannelShutdown.DrainAndDispose(channel, null, _ => { });

		shutdown.Should().NotThrow();
	}

	private sealed class CountingInvoker(Action onBulk) : IRequestInvoker
	{
		private readonly InMemoryRequestInvoker _ok = new(Encoding.UTF8.GetBytes("{\"errors\":false,\"items\":[{\"create\":{\"status\":201}}]}"), statusCode: 200);

		public ResponseFactory ResponseFactory => _ok.ResponseFactory;

		public TResponse Request<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
			where TResponse : TransportResponse, new()
		{
			Count(endpoint);
			return _ok.Request<TResponse>(endpoint, boundConfiguration, postData);
		}

		public Task<TResponse> RequestAsync<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData, CancellationToken cancellationToken)
			where TResponse : TransportResponse, new()
		{
			Count(endpoint);
			return _ok.RequestAsync<TResponse>(endpoint, boundConfiguration, postData, cancellationToken);
		}

		private void Count(Endpoint endpoint)
		{
			if (endpoint.PathAndQuery.Contains("_bulk"))
				onBulk();
		}

		public void Dispose() { }
	}
}
