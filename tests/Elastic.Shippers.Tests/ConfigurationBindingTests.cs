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

		configuration.Get<ShipToOptions>()!.NodePoolType.Should().Be(expected);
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

		settings.NodePool.Should().Be(ElasticNodePoolKind.Static);
		settings.Nodes.Should().HaveCount(2);
		settings.Username.Should().Be("u");
		settings.Password.Should().Be("p");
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
