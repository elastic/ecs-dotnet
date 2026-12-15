// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using Elastic.Extensions.Logging;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Transport;
using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

public class ElasticTransportSettingsTests
{
	private static Uri[] Nodes(int count) => Enumerable.Range(1, count).Select(i => new Uri($"http://node{i}:9200")).ToArray();

	[Test]
	public void NothingConfiguredShipsToLocalhost() =>
		new ElasticTransportSettings().CreateNodePool().Should().BeOfType<SingleNodePool>()
			.Which.Nodes.Single().Uri.Should().Be(new Uri("http://localhost:9200"));

	[Test]
	public void UriIsASingleNode() =>
		new ElasticTransportSettings { Uri = new Uri("http://node1:9200") }.CreateNodePool().Should().BeOfType<SingleNodePool>();

	[Test]
	public void OneNodeIsASingleNodePool() =>
		new ElasticTransportSettings { Nodes = Nodes(1) }.CreateNodePool().Should().BeOfType<SingleNodePool>();

	[Test]
	public void SeveralNodesSniffByDefault() =>
		new ElasticTransportSettings { Nodes = Nodes(2) }.CreateNodePool().Should().BeOfType<SniffingNodePool>();

	[Test]
	public void SniffingFalseIsAStaticPool() =>
		new ElasticTransportSettings { Nodes = Nodes(2), Sniffing = false }.CreateNodePool().Should().BeOfType<StaticNodePool>();

	[Test]
	[Arguments(ElasticNodePoolKind.SingleNode, typeof(SingleNodePool))]
	[Arguments(ElasticNodePoolKind.Sniffing, typeof(SniffingNodePool))]
	[Arguments(ElasticNodePoolKind.Static, typeof(StaticNodePool))]
	[Arguments(ElasticNodePoolKind.Sticky, typeof(StickyNodePool))]
	public void AnExplicitKindWins(ElasticNodePoolKind kind, Type expected) =>
		new ElasticTransportSettings { Nodes = Nodes(2), NodePoolType = kind }.CreateNodePool().Should().BeOfType(expected);

	[Test]
	public void UriAndNodesTogetherAreRejected()
	{
		var settings = new ElasticTransportSettings { Uri = Nodes(1)[0], Nodes = Nodes(2) };
		settings.Invoking(s => s.CreateNodePool()).Should().Throw<InvalidOperationException>().WithMessage("*'Uri' and 'Nodes'*");
	}

	[Test]
	public void SniffingContradictingTheKindIsRejected()
	{
		var settings = new ElasticTransportSettings { Nodes = Nodes(2), NodePoolType = ElasticNodePoolKind.Static, Sniffing = true };
		settings.Invoking(s => s.CreateNodePool()).Should().Throw<InvalidOperationException>();
	}

	[Test]
	public void ACloudIdAloneIsACloudPool() =>
		new ElasticTransportSettings { CloudId = CloudId, ApiKey = "key" }.CreateNodePool().Should().BeOfType<CloudNodePool>();

	[Test]
	public void ACloudIdWinsOverNodes() =>
		new ElasticTransportSettings { Nodes = Nodes(2), CloudId = CloudId, ApiKey = "key" }.CreateNodePool().Should().BeOfType<CloudNodePool>();

	[Test]
	public void AnExplicitKindWinsOverACloudId() =>
		new ElasticTransportSettings { Nodes = Nodes(2), NodePoolType = ElasticNodePoolKind.Static, CloudId = CloudId, ApiKey = "key" }.CreateNodePool()
			.Should().BeOfType<StaticNodePool>();

	[Test]
	public void OneNodeThatSniffsIsASniffingPool() =>
		new ElasticTransportSettings { Nodes = Nodes(1), Sniffing = true }.CreateNodePool().Should().BeOfType<SniffingNodePool>();

	[Test]
	public void TheApiKeyWinsOverBasicAuthentication()
	{
		using var config = new ElasticTransportSettings { ApiKey = "key", Username = "u", Password = "p" }.CreateConfiguration();
		((ITransportConfiguration)config).Authentication.Should().BeOfType<ApiKey>();
	}

	[Test]
	public void ACloudIdWithoutCredentialsIsRejected() =>
		new ElasticTransportSettings { CloudId = CloudId }.Invoking(s => s.CreateNodePool())
			.Should().Throw<InvalidOperationException>().WithMessage("*requires either 'ApiKey' or 'Username' and 'Password'*");

	[Test]
	public void TheSettingsReachTheConfiguration()
	{
		var settings = new ElasticTransportSettings
		{
			Nodes = Nodes(2),
			RequestTimeout = TimeSpan.FromSeconds(7),
			PingTimeout = TimeSpan.FromSeconds(3),
			DeadTimeout = TimeSpan.FromSeconds(11),
			MaxDeadTimeout = TimeSpan.FromMinutes(2),
			MaxRetryTimeout = TimeSpan.FromSeconds(30),
			MaximumRetries = 4,
			ConnectionLimit = 9,
			DisablePing = true,
			DisableMetaHeader = true,
			EnableHttpCompression = true,
			Proxy = new Uri("http://proxy:3128"),
			CertificateFingerprint = "AB:CD"
		};
		using var config = settings.CreateConfiguration();
		ITransportConfiguration c = config;

		c.RequestTimeout.Should().Be(TimeSpan.FromSeconds(7));
		c.PingTimeout.Should().Be(TimeSpan.FromSeconds(3));
		c.DeadTimeout.Should().Be(TimeSpan.FromSeconds(11));
		c.MaxDeadTimeout.Should().Be(TimeSpan.FromMinutes(2));
		c.MaxRetryTimeout.Should().Be(TimeSpan.FromSeconds(30));
		c.MaxRetries.Should().Be(4);
		c.ConnectionLimit.Should().Be(9);
		c.DisablePings.Should().BeTrue();
		c.DisableMetaHeader.Should().BeTrue();
		c.EnableHttpCompression.Should().BeTrue();
		c.ProxyAddress.Should().Be("http://proxy:3128/");
		c.CertificateFingerprint.Should().Be("AB:CD");
	}

	[Test]
	public void ShipToBindsTheKeysOfTheDependencyInjectionPackage()
	{
		// the section of Elastic.Transport.Extensions.DependencyInjection, under the key this logger reads it from
		var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["Nodes:0"] = "http://node1:9200",
			["Nodes:1"] = "http://node2:9200",
			["Sniffing"] = "false",
			["ApiKey"] = "key",
			["RequestTimeout"] = "00:00:05",
			["MaximumRetries"] = "2",
			["DisableLogging"] = "true"
		}).Build();
		var shipTo = configuration.Get<ElasticTransportSettings>()!;
		var options = new ElasticsearchLoggerOptions { ShipTo = shipTo };

		using var provider = new ElasticsearchLoggerProvider(new StaticOptionsMonitor(options), []);

		shipTo.Nodes.Should().HaveCount(2);
		shipTo.Sniffing.Should().BeFalse();
		shipTo.RequestTimeout.Should().Be(TimeSpan.FromSeconds(5));
		shipTo.MaximumRetries.Should().Be(2);
		options.ToTransportSettings().CreateNodePool().Should().BeOfType<StaticNodePool>();
	}

	[Test]
	public void NodeUrisIsAnAliasOfNodes() =>
		new ElasticTransportSettings { NodeUris = Nodes(2) }.CreateNodePool().Nodes.Select(n => n.Uri).Should().BeEquivalentTo(Nodes(2));

	[Test]
	public void UriAndNodeUrisTogetherAreRejected() =>
		new ElasticTransportSettings { Uri = Nodes(1)[0], NodeUris = Nodes(2) }.Invoking(s => s.CreateNodePool())
			.Should().Throw<InvalidOperationException>().WithMessage("*'Uri' and 'NodeUris'*");

	[Test]
	public void ACloneIsIndependentOfTheOriginal()
	{
		var original = new ElasticTransportSettings { ApiKey = "key" };
		var clone = original.Clone();
		clone.ApiKey = "other";

		original.ApiKey.Should().Be("key");
	}

	[Test]
	public void NodeUrisAndNodesAreTheSameKey()
	{
		var options = new ElasticsearchLoggerOptions { ShipTo = new ElasticTransportSettings { NodeUris = Nodes(2), Nodes = Nodes(2) } };
		var create = () => new ElasticsearchLoggerProvider(new StaticOptionsMonitor(options), []);
		create.Should().Throw<InvalidOperationException>().WithMessage("*same key*");
	}

	[Test]
	public void ShipToCertificateFingerprintWinsOverTheTopLevelOne()
	{
		var options = new ElasticsearchLoggerOptions { CertificateFingerprint = "TOP", ShipTo = new ElasticTransportSettings { CertificateFingerprint = "SHIPTO" } };
		options.ToTransportSettings().CertificateFingerprint.Should().Be("SHIPTO");
		options.ShipTo.CertificateFingerprint = null;
		options.ToTransportSettings().CertificateFingerprint.Should().Be("TOP");
	}

	private const string CloudId = "name:ZXUtY2VudHJhbC0xLmF3cy5jbG91ZC5lcy5pbzo0NDMkYWJjJGRlZg==";

	private sealed class StaticOptionsMonitor(ElasticsearchLoggerOptions value) : IOptionsMonitor<ElasticsearchLoggerOptions>
	{
		public ElasticsearchLoggerOptions CurrentValue => value;
		public ElasticsearchLoggerOptions Get(string? name) => value;
		public IDisposable? OnChange(Action<ElasticsearchLoggerOptions, string?> listener) => null;
	}
}
