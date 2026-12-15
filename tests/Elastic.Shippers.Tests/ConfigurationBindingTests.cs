// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using AwesomeAssertions;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Microsoft.Extensions.Configuration;
using NLog;
using NLog.Config;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary> Configurations written for earlier versions keep binding: the names in appsettings and in NLog XML are the contract </summary>
public class ConfigurationBindingTests
{
	private const string CloudId = "name:ZXUtY2VudHJhbC0xLmF3cy5jbG91ZC5lcy5pbzo0NDMkYWJjJGRlZg==";

	[Test]
	[Arguments("Unknown", ElasticNodePoolKind.Unknown)]
	[Arguments("SingleNode", ElasticNodePoolKind.SingleNode)]
	[Arguments("Sniffing", ElasticNodePoolKind.Sniffing)]
	[Arguments("Static", ElasticNodePoolKind.Static)]
	[Arguments("Sticky", ElasticNodePoolKind.Sticky)]
	[Arguments("StickySniffing", ElasticNodePoolKind.StickySniffing)]
	[Arguments("Cloud", ElasticNodePoolKind.Cloud)]
	[Arguments("static", ElasticNodePoolKind.Static)]
	public void ShipToBindsEveryNodePoolTypeThatWorkedBefore(string name, ElasticNodePoolKind expected)
	{
		var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NodePoolType"] = name }).Build();

		configuration.Get<ElasticTransportSettings>()!.NodePoolType.Should().Be(expected);
	}

	[Test]
	public void ShipToBindsTheDocumentedKeysFromTheLoggingSection()
	{
		var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["Logging:Elasticsearch:ShipTo:NodePoolType"] = "Static",
			["Logging:Elasticsearch:ShipTo:NodeUris:0"] = "http://node1:9200",
			["Logging:Elasticsearch:ShipTo:NodeUris:1"] = "http://node2:9200",
			["Logging:Elasticsearch:ShipTo:Username"] = "u",
			["Logging:Elasticsearch:ShipTo:Password"] = "p"
		}).Build();
		var options = configuration.GetSection("Logging:Elasticsearch").Get<ElasticsearchLoggerOptions>()!;

		var settings = options.ToTransportSettings();

		settings.NodePoolType.Should().Be(ElasticNodePoolKind.Static);
		settings.CreateNodePool().Nodes.Should().HaveCount(2);
		settings.Username.Should().Be("u");
		settings.Password.Should().Be("p");
	}

	/// <summary> Every key the ShipTo section of earlier versions had, with the value it was written with </summary>
	private static readonly Dictionary<string, string?> EveryShipToKey = new()
	{
		["ApiKey"] = "key", ["CloudId"] = CloudId, ["NodePoolType"] = "Sniffing", ["NodeUris:0"] = "http://node1:9200", ["Password"] = "p", ["Username"] = "u",
		["Uri"] = "http://node:9200", ["Nodes:0"] = "http://node2:9200", ["Sniffing"] = "true", ["RequestTimeout"] = "00:00:05", ["PingTimeout"] = "00:00:01",
		["DeadTimeout"] = "00:00:30", ["MaxDeadTimeout"] = "00:01:00", ["MaxRetryTimeout"] = "00:00:10", ["DnsRefreshTimeout"] = "00:05:00",
		["SniffLifeSpan"] = "01:00:00", ["MaximumRetries"] = "3", ["ConnectionLimit"] = "9", ["EnableHttpCompression"] = "true", ["DisablePing"] = "true",
		["DisableMetaHeader"] = "true", ["SniffOnStartup"] = "true", ["SniffOnConnectionFault"] = "true", ["CertificateFingerprint"] = "AB:CD",
		["Proxy"] = "http://proxy:3128", ["ProxyUsername"] = "pu", ["ProxyPassword"] = "pp", ["DisableLogging"] = "true"
	};

	[Test]
	public void ShipToBindsEveryKeyItHadBefore()
	{
		var configuration = new ConfigurationBuilder().AddInMemoryCollection(EveryShipToKey).Build();
		var settings = configuration.Get<ElasticTransportSettings>()!;

		foreach (var key in EveryShipToKey.Keys.Select(k => k.Split(':')[0]).Distinct())
		{
			var property = typeof(ElasticTransportSettings).GetProperty(key);
			property.Should().NotBeNull($"'{key}' is a key of the ShipTo section");
			var value = property!.GetValue(settings);
			value.Should().NotBeNull($"'{key}' is bound");
			if (value is not string s || s.Length > 0)
				value.Should().NotBe(property.PropertyType.IsValueType ? Activator.CreateInstance(property.PropertyType) : null, $"'{key}' is bound");
		}
	}

	private static global::NLog.Targets.ElasticsearchTarget Target(string attributes)
	{
		var factory = new global::NLog.LogFactory();
		factory.Setup().SetupExtensions(e => e.RegisterTarget<global::NLog.Targets.ElasticsearchTarget>("Elasticsearch"));
		var config = XmlLoggingConfiguration.CreateFromXmlString($"<nlog><targets><target type=\"Elasticsearch\" name=\"elastic\" {attributes} /></targets></nlog>", factory);
		return config.FindTargetByName<global::NLog.Targets.ElasticsearchTarget>("elastic")!;
	}

	[Test]
	[Arguments("Unknown", ElasticNodePoolKind.Unknown)]
	[Arguments("SingleNode", ElasticNodePoolKind.SingleNode)]
	[Arguments("Sniffing", ElasticNodePoolKind.Sniffing)]
	[Arguments("Static", ElasticNodePoolKind.Static)]
	[Arguments("Sticky", ElasticNodePoolKind.Sticky)]
	[Arguments("StickySniffing", ElasticNodePoolKind.StickySniffing)]
	[Arguments("Cloud", ElasticNodePoolKind.Cloud)]
	public void NLogBindsEveryNodePoolTypeThatWorkedBefore(string name, ElasticNodePoolKind expected) =>
		Target($"NodePoolType=\"{name}\"").NodePoolType.Should().Be(expected);

	[Test]
	public void NLogACloudIdSelectsTheCloudPoolWhenNoTypeIsGiven() => Target($"CloudId=\"{CloudId}\"").NodePoolType.Should().Be(ElasticNodePoolKind.Cloud);

	[Test]
	public void NLogAnExplicitTypeIsKeptWhenACloudIdIsGiven() =>
		Target($"NodePoolType=\"Static\" CloudId=\"{CloudId}\"").NodePoolType.Should().Be(ElasticNodePoolKind.Static);
}
