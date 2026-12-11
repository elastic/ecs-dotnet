// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using Elastic.Extensions.Logging;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using AwesomeAssertions;
using Microsoft.Extensions.Options;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

public class ReloadTests
{
	/// <summary>
	/// A reload replaces the shipper and disposes the old one. Disposing waits for the export that is in flight, so it must not
	/// run on the thread that raised the change.
	/// </summary>
	// the export never answers until released: a reload that waited for the old shipper would hang, and the timeout fails the test
	[Test, Timeout(30_000)]
	public async Task ReloadDoesNotWaitForTheOldShipperToDispose(CancellationToken cancellationToken)
	{
		var hung = new HungInvoker();
		var options = new ElasticsearchLoggerOptions { Transport = Transport(hung) };
		var monitor = new RaisingOptionsMonitor(options);
		using var provider = new ElasticsearchLoggerProvider(monitor, [new ExportEveryEvent()]);
		provider.GetChannel().TryWrite(new Elastic.Extensions.Logging.LogEvent { Message = "one" }).Should().BeTrue();
		await hung.Requested.Task.WaitAsync(TimeSpan.FromSeconds(10)); // the export is in flight and never answers

		monitor.Raise(options); // returns while the old shipper is still waiting for its export
		hung.Release();
	}

	private static ITransport Transport(IRequestInvoker invoker) =>
		new DistributedTransport(new TransportConfigurationDescriptor(
			new SingleNodePool(new Uri("http://localhost:9200")),
			invoker: invoker,
			productRegistration: ElasticsearchProductRegistration.Default));

	private sealed class ExportEveryEvent : IChannelSetup
	{
		public void ConfigureChannel(IngestChannelOptionsBase<Elastic.Extensions.Logging.LogEvent> channelOptions) =>
			channelOptions.BufferOptions.OutboundBufferMaxSize = 1;
	}

	private sealed class RaisingOptionsMonitor(ElasticsearchLoggerOptions value) : IOptionsMonitor<ElasticsearchLoggerOptions>
	{
		private Action<ElasticsearchLoggerOptions, string?>? _listener;

		public ElasticsearchLoggerOptions CurrentValue => value;
		public ElasticsearchLoggerOptions Get(string? name) => value;
		public IDisposable? OnChange(Action<ElasticsearchLoggerOptions, string?> listener)
		{
			_listener = listener;
			return null;
		}

		public void Raise(ElasticsearchLoggerOptions changed) => _listener!(changed, null);
	}

	/// <summary> Never answers a request until it is released </summary>
	private sealed class HungInvoker : IRequestInvoker
	{
		private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly InMemoryRequestInvoker _inner = new();

		public TaskCompletionSource Requested { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public ResponseFactory ResponseFactory => _inner.ResponseFactory;

		public void Release() => _release.TrySetResult();

		public TResponse Request<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
			where TResponse : TransportResponse, new()
		{
			Requested.TrySetResult();
			_release.Task.Wait();
			return _inner.Request<TResponse>(endpoint, boundConfiguration, postData);
		}

		public async Task<TResponse> RequestAsync<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData, CancellationToken cancellationToken)
			where TResponse : TransportResponse, new()
		{
			Requested.TrySetResult();
			await _release.Task.ConfigureAwait(false);
			return await _inner.RequestAsync<TResponse>(endpoint, boundConfiguration, postData, cancellationToken).ConfigureAwait(false);
		}

		public void Dispose() { }
	}
}
