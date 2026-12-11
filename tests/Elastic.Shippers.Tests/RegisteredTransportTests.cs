// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using Elastic.Extensions.Logging;
using Elastic.Extensions.Logging.Options;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Configuration;
using Microsoft.Extensions.Options;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

public class RegisteredTransportTests
{
	[Test]
	public void ShipsThroughTheRegisteredTransportAndLeavesItAlone()
	{
		var invoker = new TrackingInvoker();
		var transport = CreateTransport(invoker);
		var services = new ServiceCollection();
		services.AddSingleton(transport);
		services.AddLogging(b =>
		{
			b.AddConfiguration();
			b.AddElasticsearchWithRegisteredTransport();
		});

		using (var provider = services.BuildServiceProvider())
		{
			provider.GetRequiredService<IOptionsMonitor<ElasticsearchLoggerOptions>>().CurrentValue.Transport.Should().BeSameAs(transport);
			provider.GetServices<ILoggerProvider>().OfType<ElasticsearchLoggerProvider>().Should().ContainSingle();
		}

		invoker.Disposed.Should().BeFalse("the transport belongs to the application");
	}

	[Test]
	public void ResolvesTheKeyedTransport()
	{
		var plain = CreateTransport(new TrackingInvoker());
		var keyed = CreateTransport(new TrackingInvoker());
		var services = new ServiceCollection();
		services.AddSingleton(plain);
		services.AddKeyedSingleton("logs", keyed);
		services.AddLogging(b =>
		{
			b.AddConfiguration();
			b.AddElasticsearchWithRegisteredTransport("logs");
		});

		using var provider = services.BuildServiceProvider();

		provider.GetRequiredService<IOptionsMonitor<ElasticsearchLoggerOptions>>().CurrentValue.Transport.Should().BeSameAs(keyed);
	}

	[Test]
	public void FurtherConfigurationStillApplies()
	{
		var services = new ServiceCollection();
		services.AddSingleton(CreateTransport(new TrackingInvoker()));
		services.AddLogging(b =>
		{
			b.AddConfiguration();
			b.AddElasticsearchWithRegisteredTransport(configure: o => o.Tags = ["tagged"]);
		});

		using var provider = services.BuildServiceProvider();

		provider.GetRequiredService<IOptionsMonitor<ElasticsearchLoggerOptions>>().CurrentValue.Tags.Should().Equal("tagged");
	}

	[Test]
	public void ATransportThatIsNotRegisteredFailsWhenTheOptionsAreRead()
	{
		var services = new ServiceCollection();
		services.AddLogging(b =>
		{
			b.AddConfiguration();
			b.AddElasticsearchWithRegisteredTransport();
		});

		using var provider = services.BuildServiceProvider();

		var read = () => provider.GetRequiredService<IOptionsMonitor<ElasticsearchLoggerOptions>>().CurrentValue;
		read.Should().Throw<InvalidOperationException>().WithMessage("*ITransport*");
	}

	private static ITransport CreateTransport(IRequestInvoker invoker) =>
		new DistributedTransport(new TransportConfigurationDescriptor(
			new SingleNodePool(new Uri("http://localhost:9200")),
			invoker: invoker,
			productRegistration: ElasticsearchProductRegistration.Default));

	private sealed class TrackingInvoker : InMemoryRequestInvoker, IDisposable
	{
		public bool Disposed { get; private set; }

		void IDisposable.Dispose() => Disposed = true;
	}
}
