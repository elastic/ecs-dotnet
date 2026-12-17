// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text;
using AwesomeAssertions;
using Elastic.Channels.DiskSpooling;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Serilog.Sinks;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using Serilog.Events;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary> The disk spool of the Serilog sink: what the cluster refused is on disk, and a sink that starts on the directory sends it </summary>
public class SerilogSpoolTests
{
	private static readonly DateTimeOffset Moment = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

	private static LogEvent Event(string message) => new(Moment, LogEventLevel.Information, null, new MessageTemplate(message, []), []);

	private static ITransport Transport(IRequestInvoker invoker) =>
		new DistributedTransport(new TransportConfigurationDescriptor(new SingleNodePool(new Uri("http://localhost:9200")), invoker: invoker,
			productRegistration: ElasticsearchProductRegistration.Default));

	private static string TempDirectory() => Path.Combine(Path.GetTempPath(), "serilog-spool-" + Guid.NewGuid().ToString("N"));

	[Test, Timeout(90_000)]
	public async Task EventsTheClusterRefusedAreSentByASinkThatStartsOnTheDirectory(CancellationToken cancellationToken)
	{
		var directory = TempDirectory();
		try
		{
			var down = new Cluster(503);
			using (var sink = new ElasticsearchSink(new ElasticsearchSinkOptions(Transport(down))
			{
				Spool = new SpoolSettings { Directory = directory, DrainWait = TimeSpan.FromMilliseconds(300) },
				ConfigureChannel = c =>
				{
					c.BufferOptions.OutboundBufferMaxSize = 1;
					c.BufferOptions.ExportBackoffPeriod = _ => TimeSpan.Zero;
				}
			}))
			{
				sink.Emit(Event("first spooled event"));
				sink.Emit(Event("second spooled event"));
				await down.FirstBulk();
				// the wait ends inside the request of the channel: go on from another thread, or the dispose below waits for that request
				await Task.Yield();
			}

			var up = new Cluster(200);
			using (new ElasticsearchSink(new ElasticsearchSinkOptions(Transport(up))
			{
				Spool = new SpoolSettings { Directory = directory }
			}))
			{
				var sent = await up.BulkBodies(2);
				sent.Should().Contain("first spooled event").And.Contain("second spooled event");
			}
		}
		finally
		{
			if (Directory.Exists(directory))
				Directory.Delete(directory, true);
		}
	}

	/// <summary> Answers every bulk with a status, and keeps the bodies </summary>
	private sealed class Cluster(int status) : IRequestInvoker
	{
		private readonly InMemoryRequestInvoker _answer = new(Encoding.UTF8.GetBytes(
			status == 200 ? "{\"errors\":false,\"items\":[{\"create\":{\"status\":201}}]}" : "{}"), statusCode: status);

		private readonly List<string> _bodies = [];
		private readonly SemaphoreSlim _seen = new(0);

		public ResponseFactory ResponseFactory => _answer.ResponseFactory;

		public Task FirstBulk() => _seen.WaitAsync();

		/// <summary> The bodies of the bulk requests, once the events in them together are at least <paramref name="count"/>; the test timeout ends a wait that never does </summary>
		public async Task<string> BulkBodies(int count)
		{
			while (true)
			{
				string all;
				lock (_bodies) all = string.Join("\n", _bodies);
				if (all.Split("\"create\"").Length - 1 >= count)
					return all;
				await _seen.WaitAsync();
			}
		}

		public TResponse Request<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
			where TResponse : TransportResponse, new() =>
			RequestAsync<TResponse>(endpoint, boundConfiguration, postData, default).GetAwaiter().GetResult();

		public async Task<TResponse> RequestAsync<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData, CancellationToken cancellationToken)
			where TResponse : TransportResponse, new()
		{
			if (postData is not null && endpoint.Uri.AbsolutePath.Contains("_bulk", StringComparison.Ordinal))
			{
				using var stream = new MemoryStream();
				await postData.WriteAsync(stream, boundConfiguration.ConnectionSettings, false, cancellationToken).ConfigureAwait(false);
				lock (_bodies) _bodies.Add(Encoding.UTF8.GetString(stream.ToArray()));
				_seen.Release();
			}
			return await _answer.RequestAsync<TResponse>(endpoint, boundConfiguration, postData, cancellationToken).ConfigureAwait(false);
		}

		public void Dispose() { }
	}
}
