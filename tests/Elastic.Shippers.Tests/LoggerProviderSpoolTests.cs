// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using AwesomeAssertions;
using Elastic.Channels.DiskSpooling;
using Elastic.Extensions.Logging;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary> The disk spool of the Microsoft.Extensions.Logging provider: what the cluster refused is on disk, and a provider that starts on the directory sends it </summary>
public class LoggerProviderSpoolTests
{
	private static string TempDirectory() => Path.Combine(Path.GetTempPath(), "mel-spool-" + Guid.NewGuid().ToString("N"));

	private static ITransport Transport(IRequestInvoker invoker) =>
		new DistributedTransport(new TransportConfigurationDescriptor(new SingleNodePool(new Uri("http://localhost:9200")), invoker: invoker,
			productRegistration: ElasticsearchProductRegistration.Default));

	private static ElasticsearchLoggerOptions Options(IRequestInvoker cluster, string directory) => new()
	{
		Transport = Transport(cluster),
		Spool = new SpoolSettings { Directory = directory, DrainWait = TimeSpan.FromMilliseconds(300) }
	};

	private sealed class OneEventPerBatch : IChannelSetup
	{
		public void ConfigureChannel(IngestChannelOptionsBase<Elastic.Extensions.Logging.LogEvent> channelOptions)
		{
			channelOptions.BufferOptions.OutboundBufferMaxSize = 1;
			channelOptions.BufferOptions.ExportBackoffPeriod = _ => TimeSpan.Zero;
			channelOptions.BufferOptions.ExportMaxRetries = 1;
		}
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

	private static void Delete(string directory)
	{
		if (Directory.Exists(directory))
			Directory.Delete(directory, true);
	}

	[Test, Timeout(60_000)]
	public async Task EventsTheClusterRefusedAreSentByAProviderThatStartsOnTheDirectory(CancellationToken cancellationToken)
	{
		var directory = TempDirectory();
		try
		{
			var down = new SpoolCluster(503);
			using (var provider = new ElasticsearchLoggerProvider(new RaisingOptionsMonitor(Options(down, directory)), [new OneEventPerBatch()]))
			{
				var logger = provider.CreateLogger("spool");
				logger.LogInformation("first spooled event");
				logger.LogInformation("second spooled event");
				await down.FirstBulk();
				// the wait ends inside the request of the channel: go on from another thread, or the dispose below waits for that request
				await Task.Yield();
			}

			var up = new SpoolCluster(200);
			using (new ElasticsearchLoggerProvider(new RaisingOptionsMonitor(Options(up, directory)), []))
			{
				var sent = await up.BulkBodies(2);
				sent.Should().Contain("first spooled event").And.Contain("second spooled event");
			}
		}
		finally { Delete(directory); }
	}

	[Test, Timeout(60_000)]
	public async Task AReloadThatKeepsTheSpoolHandsTheDirectoryOver(CancellationToken cancellationToken)
	{
		var directory = TempDirectory();
		try
		{
			var down = new SpoolCluster(503);
			var options = Options(down, directory);
			var monitor = new RaisingOptionsMonitor(options);
			using (var provider = new ElasticsearchLoggerProvider(monitor, [new OneEventPerBatch()]))
			{
				// the old shipper is busy with an event the cluster refuses, so it holds its directory for a while
				provider.CreateLogger("spool").LogInformation("before the reload");
				await down.FirstBulk();
				await Task.Yield();
				// the new shipper opens the directory the old one holds: it is let go of first, or the new one would find it locked and run on memory alone
				monitor.Raise(Options(down, directory));
				provider.CreateLogger("spool").LogInformation("after the reload");
				await down.FirstBulk();
				await Task.Yield();
			}

			var up = new SpoolCluster(200);
			using (new ElasticsearchLoggerProvider(new RaisingOptionsMonitor(Options(up, directory)), []))
			{
				var sent = await up.BulkBodies(2);
				sent.Should().Contain("before the reload").And.Contain("after the reload");
			}
		}
		finally { Delete(directory); }
	}

	// a spool that a channel setup makes in code, without the Spool settings, is as good as one from the settings
	private sealed class SpoolInCode(string directory) : IChannelSetup
	{
		public void ConfigureChannel(IngestChannelOptionsBase<Elastic.Extensions.Logging.LogEvent> channelOptions)
		{
			channelOptions.BufferOptions.OutboundBufferMaxSize = 1;
			channelOptions.BufferOptions.ExportBackoffPeriod = _ => TimeSpan.Zero;
			channelOptions.BufferOptions.ExportMaxRetries = 1;
			channelOptions.BufferOptions.Spool = new DiskSpool(new DiskSpoolOptions { Directory = directory });
		}
	}

	[Test, Timeout(60_000)]
	public async Task ASpoolThatAChannelSetupMakesInCodeIsTaken(CancellationToken cancellationToken)
	{
		var directory = TempDirectory();
		try
		{
			var down = new SpoolCluster(503);
			using (var provider = new ElasticsearchLoggerProvider(new RaisingOptionsMonitor(new ElasticsearchLoggerOptions { Transport = Transport(down) }), [new SpoolInCode(directory)]))
			{
				provider.CreateLogger("spool").LogInformation("spooled in code");
				await down.FirstBulk();
				await Task.Yield();
			}

			var up = new SpoolCluster(200);
			using (new ElasticsearchLoggerProvider(new RaisingOptionsMonitor(new ElasticsearchLoggerOptions { Transport = Transport(up) }), [new SpoolInCode(directory)]))
				(await up.BulkBodies(1)).Should().Contain("spooled in code");
		}
		finally { Delete(directory); }
	}

	[Test]
	public void TheSpoolBindsFromTheLoggingSection()
	{
		var directory = TempDirectory();
		var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["Logging:Elasticsearch:Spool:Directory"] = directory,
			["Logging:Elasticsearch:Spool:MaxBytes"] = "314572800",
			["Logging:Elasticsearch:Spool:Durability"] = "FsyncPerBatch",
			["Logging:Elasticsearch:Spool:FullMode"] = "DropOldest",
			["Logging:Elasticsearch:Spool:MaxAge"] = "06:00:00",
			["Logging:Elasticsearch:Spool:DrainWait"] = "00:00:03"
		}).Build();

		var spool = configuration.GetSection("Logging:Elasticsearch").Get<ElasticsearchLoggerOptions>()!.Spool!;

		spool.Directory.Should().Be(directory);
		spool.MaxBytes.Should().Be(300L * 1024 * 1024);
		spool.Durability.Should().Be(SpoolDurability.FsyncPerBatch);
		spool.FullMode.Should().Be(SpoolFullMode.DropOldest);
		spool.MaxAge.Should().Be(TimeSpan.FromHours(6));
		spool.DrainWait.Should().Be(TimeSpan.FromSeconds(3));
	}

	[Test]
	public void WithoutASpoolSectionThereIsNoSpool() =>
		new ElasticsearchLoggerOptions().Spool.Should().BeNull();

	// with a spool the channel writes the events with its own serializer, not the provider's writer: the request must be the same
	[Test, Timeout(60_000)]
	public async Task TheSpoolWritesTheEventsAsTheProviderDoesWithoutOne(CancellationToken cancellationToken)
	{
		var directory = TempDirectory();
		try
		{
			var plain = await FirstRequest(new ElasticsearchLoggerOptions { Transport = Transport(new BulkRecorder()) }, directory: null);
			var spooled = await FirstRequest(new ElasticsearchLoggerOptions { Spool = new SpoolSettings { Directory = directory } }, directory);

			spooled.Should().Be(plain);
			plain.Should().Contain("a message of the event").And.Contain("\"@timestamp\":\"2026-12-17T09:00:00+00:00\"");
		}
		finally { Delete(directory); }
	}

	private static async Task<string> FirstRequest(ElasticsearchLoggerOptions options, string? directory)
	{
		var cluster = new BulkRecorder();
		options.Transport = Transport(cluster);
		using (var provider = new ElasticsearchLoggerProvider(new RaisingOptionsMonitor(options), [new OneEventPerBatch()]))
		{
			var logEvent = new Elastic.Extensions.Logging.LogEvent
			{
				Message = "a message of the event", Timestamp = new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero)
			};
			provider.GetChannel().TryWrite(logEvent).Should().BeTrue();
			return await cluster.Request();
		}
	}
}
