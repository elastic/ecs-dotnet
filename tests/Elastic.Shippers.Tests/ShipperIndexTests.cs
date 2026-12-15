// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text;
using AwesomeAssertions;
using Elastic.Extensions.Logging;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch;
using Elastic.Serilog.Sinks;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NLog;
using NLog.Config;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// Every shipper can write to an index, and to a write alias that Elasticsearch rolls over, as well as to a data stream (#447).
/// What is looked at is where the bulk request goes: its path and its action lines.
/// </summary>
public class ShipperIndexTests
{
	private static readonly DateTimeOffset Moment = new(2026, 12, 11, 23, 30, 0, TimeSpan.Zero);

	private static global::Serilog.Events.LogEvent SerilogEvent() =>
		new(Moment, global::Serilog.Events.LogEventLevel.Information, null, new global::Serilog.Events.MessageTemplate("hello", []), []);

	private static async Task<string> SerilogSends(Action<ElasticsearchSinkOptions> configure)
	{
		var cluster = new BulkRecorder();
		var options = new ElasticsearchSinkOptions(Transport(cluster)) { ConfigureChannel = c => c.BufferOptions.OutboundBufferMaxSize = 1 };
		configure(options);
		using (var sink = new ElasticsearchSink(options))
			sink.Emit(SerilogEvent());
		return await cluster.Request();
	}

	[Test, Timeout(30_000)]
	public async Task TheSerilogSinkWritesToTheIndexOfTheDayOfTheEvent(CancellationToken cancellationToken)
	{
		var request = await SerilogSends(o => { o.IndexFormat = "app-{0:yyyy.MM.dd}"; o.IndexOffset = TimeSpan.Zero; });

		request.Should().Contain("app-2026.12.11").And.NotContain("logs-dotnet");
	}

	[Test, Timeout(30_000)]
	public async Task TheSerilogSinkWritesToADataStreamWithoutAnIndex(CancellationToken cancellationToken)
	{
		var request = await SerilogSends(_ => { });

		request.Should().Contain("logs-dotnet-default");
	}

	[Test, Timeout(30_000)]
	public async Task TheSerilogSinkWritesToTheWriteAliasAsItIs(CancellationToken cancellationToken)
	{
		var request = await SerilogSends(o => { o.IndexFormat = "app-write"; o.IndexIsWriteAlias = true; });

		request.Should().Contain("app-write").And.NotContain("logs-dotnet");
	}

	[Test]
	public void AWriteAliasWithAPlaceholderIsRefused()
	{
		var act = () => SerilogSends(o => { o.IndexFormat = "app-{0:yyyy.MM.dd}"; o.IndexIsWriteAlias = true; });

		act.Should().ThrowAsync<ArgumentException>().GetAwaiter().GetResult().WithMessage("*write alias*");
	}

	[Test]
	public void TheNLogTargetAndTheLoggerProviderRefuseAWriteAliasWithAPlaceholder()
	{
		var target = new global::NLog.Targets.ElasticsearchTarget
		{
			RequestInvoker = new BulkRecorder(), Name = "elastic", IndexFormat = "nlog-{0:yyyy}", IndexIsWriteAlias = true
		};
		var logFactory = new LogFactory { ThrowConfigExceptions = true };
		var config = new LoggingConfiguration(logFactory);
		config.AddRule(NLog.LogLevel.Trace, NLog.LogLevel.Fatal, target);
		var nlog = () => logFactory.Configuration = config;
		nlog.Should().Throw<Exception>().Which.ToString().Should().Contain("write alias");

		var options = new ElasticsearchLoggerOptions { Transport = Transport(new BulkRecorder()), Index = new IndexNameOptions { Format = "mel-{0:yyyy}", IsWriteAlias = true } };
		var mel = () =>
		{
			using var provider = new ElasticsearchLoggerProvider(new StaticOptionsMonitor(options), [new SmallBuffer()]);
			provider.CreateLogger("index").LogInformation("hello");
		};
		mel.Should().Throw<Exception>().Which.ToString().Should().Contain("write alias");
	}

	[Test, Timeout(30_000)]
	public async Task TheNLogTargetWritesToTheIndexAndToTheWriteAlias(CancellationToken cancellationToken)
	{
		foreach (var (format, alias, expected) in new[] { ("nlog-{0:yyyy.MM.dd}", false, DateTimeOffset.UtcNow.ToString("yyyy.MM.dd")), ("nlog-write", true, "nlog-write") })
		{
			var cluster = new BulkRecorder();
			var target = new global::NLog.Targets.ElasticsearchTarget
			{
				RequestInvoker = cluster, Name = "elastic", OutboundBufferMaxSize = 1, IndexFormat = format, IndexOffsetHours = "0", IndexIsWriteAlias = alias
			};
			var logFactory = new LogFactory();
			var config = new LoggingConfiguration(logFactory);
			config.AddRule(NLog.LogLevel.Trace, NLog.LogLevel.Fatal, target);
			logFactory.Configuration = config;

			logFactory.GetLogger("index").Info("hello");

			var request = await cluster.Request();
			request.Should().Contain(alias ? expected : "nlog-" + expected).And.NotContain("logs-dotnet");
			logFactory.Shutdown();
		}
	}

	[Test, Timeout(30_000)]
	public async Task TheLoggerProviderWritesToTheIndexAndToTheWriteAlias(CancellationToken cancellationToken)
	{
		foreach (var (index, expected) in new[]
		{
			(new IndexNameOptions { Format = "mel-{0:yyyy}", IndexOffset = TimeSpan.Zero }, "mel-" + DateTimeOffset.UtcNow.Year),
			(new IndexNameOptions { Format = "mel-write", IsWriteAlias = true }, "mel-write")
		})
		{
			var cluster = new BulkRecorder();
			var options = new ElasticsearchLoggerOptions { Transport = Transport(cluster), Index = index };
			using var provider = new ElasticsearchLoggerProvider(new StaticOptionsMonitor(options), [new SmallBuffer()]);

			provider.CreateLogger("index").LogInformation("hello");

			(await cluster.Request()).Should().Contain(expected).And.NotContain("logs-generic");
		}
	}

	private static ITransport Transport(IRequestInvoker invoker) =>
		new DistributedTransport(new TransportConfigurationDescriptor(new SingleNodePool(new Uri("http://localhost:9200")), invoker: invoker,
			productRegistration: ElasticsearchProductRegistration.Default));

	private sealed class SmallBuffer : IChannelSetup
	{
		public void ConfigureChannel(IngestChannelOptionsBase<Elastic.Extensions.Logging.LogEvent> channelOptions) =>
			channelOptions.BufferOptions.OutboundBufferMaxSize = 1;
	}

	private sealed class StaticOptionsMonitor(ElasticsearchLoggerOptions value) : IOptionsMonitor<ElasticsearchLoggerOptions>
	{
		public ElasticsearchLoggerOptions CurrentValue => value;
		public ElasticsearchLoggerOptions Get(string? name) => value;
		public IDisposable? OnChange(Action<ElasticsearchLoggerOptions, string?> listener) => null;
	}
}
