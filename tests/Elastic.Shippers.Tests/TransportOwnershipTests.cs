// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using Elastic.Extensions.Logging;
using Elastic.Extensions.Logging.Options;
using Elastic.Serilog.Sinks;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using AwesomeAssertions;
using Microsoft.Extensions.Options;
using NLog;
using NLog.Config;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// A shipper disposes the transport it created, and leaves one the application supplied alone.
/// <para>Disposing a transport configuration disposes its request invoker, which is what these tests observe.</para>
/// </summary>
public class TransportOwnershipTests
{
	[Test]
	public void NLogTargetDisposesTheTransportItCreated()
	{
		var invoker = new TrackingInvoker();
		var target = new global::NLog.Targets.ElasticsearchTarget { RequestInvoker = invoker, Name = "elastic" };
		var logFactory = new LogFactory();
		var config = new LoggingConfiguration(logFactory);
		config.AddRule(NLog.LogLevel.Trace, NLog.LogLevel.Fatal, target);
		logFactory.Configuration = config;
		invoker.Disposed.Should().BeFalse("the target is still open");

		logFactory.Shutdown();

		invoker.Disposed.Should().BeTrue();
	}

	[Test]
	public void SerilogSinkLeavesASuppliedTransportAlone()
	{
		var invoker = new TrackingInvoker();
		var sink = new ElasticsearchSink(new ElasticsearchSinkOptions(Supplied(invoker)));

		sink.Dispose();

		invoker.Disposed.Should().BeFalse("the transport belongs to the application");
	}

	[Test]
	public void LoggerProviderLeavesASuppliedTransportAlone()
	{
		var invoker = new TrackingInvoker();
		var options = new ElasticsearchLoggerOptions { Transport = Supplied(invoker) };
		var provider = new ElasticsearchLoggerProvider(new StaticOptionsMonitor(options), []);

		provider.Dispose();

		invoker.Disposed.Should().BeFalse("the transport belongs to the application");
	}

	private static ITransport Supplied(IRequestInvoker invoker) =>
		new DistributedTransport(new TransportConfigurationDescriptor(
			new SingleNodePool(new Uri("http://localhost:9200")),
			invoker: invoker,
			productRegistration: ElasticsearchProductRegistration.Default));

	private sealed class StaticOptionsMonitor(ElasticsearchLoggerOptions value) : IOptionsMonitor<ElasticsearchLoggerOptions>
	{
		public ElasticsearchLoggerOptions CurrentValue => value;
		public ElasticsearchLoggerOptions Get(string? name) => value;
		public IDisposable? OnChange(Action<ElasticsearchLoggerOptions, string?> listener) => null;
	}

	private sealed class TrackingInvoker : InMemoryRequestInvoker, IDisposable
	{
		public bool Disposed { get; private set; }

		void IDisposable.Dispose() => Disposed = true;
	}
}
