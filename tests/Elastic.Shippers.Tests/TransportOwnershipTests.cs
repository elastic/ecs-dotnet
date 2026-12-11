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

	/// <summary> A target that cannot be initialized has nothing to close: the transport it had already created must not outlive the attempt </summary>
	[Test]
	public void NLogTargetDisposesTheTransportWhenItCannotBeInitialized()
	{
		var invoker = new TrackingInvoker();
		var target = new global::NLog.Targets.ElasticsearchTarget
		{
			RequestInvoker = invoker,
			Name = "elastic",
			ConfigureChannel = _ => throw new InvalidOperationException("the application's configuration fails")
		};
		var logFactory = new LogFactory();
		var config = new LoggingConfiguration(logFactory);
		config.AddRule(NLog.LogLevel.Trace, NLog.LogLevel.Fatal, target);

		logFactory.Configuration = config; // initializing the target fails: NLog reports it and carries on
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

	/// <summary>
	/// Each way to write to Elasticsearch through a <see cref="LoggerConfiguration"/> creates a transport, and closing the logger
	/// disposes it. The <c>WriteTo</c> methods give no way to supply the request invoker that disposing shows, so the test puts a
	/// tracking one in the private field of the configuration that holds it.
	/// </summary>
	[Test]
	[Arguments("nodes")]
	[Arguments("nodes, generic")]
	[Arguments("cloud")]
	[Arguments("cloud, generic")]
	[Arguments("cloud basic")]
	[Arguments("cloud basic, generic")]
	public void SerilogWriteToDisposesTheTransportItCreated(string overload)
	{
		var invoker = new TrackingInvoker();
		var nodes = new[] { new Uri("http://localhost:9200") };
		var cloudId = "name:" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("localhost:9200$abc$def"));
		void Configure(TransportConfigurationDescriptor c)
		{
			var field = typeof(TransportConfigurationDescriptor).BaseType!.GetField("_requestInvoker", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
			field.Should().NotBeNull("Elastic.Transport keeps its request invoker in this field: update the test when it moves");
			field!.SetValue(c, invoker);
		}
		var configuration = new global::Serilog.LoggerConfiguration();
		var logger = overload switch
		{
			"nodes" => configuration.WriteTo.Elasticsearch(nodes, configureTransport: Configure),
			"nodes, generic" => configuration.WriteTo.Elasticsearch<global::Elastic.CommonSchema.Serilog.LogEventEcsDocument>(nodes, configureTransport: Configure),
			"cloud" => configuration.WriteTo.ElasticCloud(cloudId, "key", configureTransport: Configure),
			// named through its class: the same overload is also defined by ConfigSinkExtensions, which makes the extension call ambiguous
			"cloud basic" => ElasticsearchSinkExtensions.ElasticCloud(configuration.WriteTo, cloudId, "user", "password", configureTransport: Configure),
			"cloud basic, generic" => configuration.WriteTo.ElasticCloud<global::Elastic.CommonSchema.Serilog.LogEventEcsDocument>(cloudId, "user", "password", configureTransport: Configure),
			_ => configuration.WriteTo.ElasticCloud<global::Elastic.CommonSchema.Serilog.LogEventEcsDocument>(cloudId, "key", configureTransport: Configure)
		};
		var log = logger.CreateLogger();
		invoker.Disposed.Should().BeFalse("the logger is still open");

		log.Dispose();

		invoker.Disposed.Should().BeTrue("the transport the logger created is disposed with it");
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
