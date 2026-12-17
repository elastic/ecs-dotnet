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
			var down = new SpoolCluster(503);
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

			var up = new SpoolCluster(200);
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
}
