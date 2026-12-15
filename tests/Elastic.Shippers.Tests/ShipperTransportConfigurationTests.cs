// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using AwesomeAssertions;
using Elastic.CommonSchema.BenchmarkDotNetExporter;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch;
using Elastic.Serilog.Sinks;
using NLog;
using NLog.Config;
using Serilog;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// The transport configuration each shipper builds from its own options, pinned before the shippers are moved onto one funnel.
/// The tests whose name ends in <c>Today</c> pin a precedence that differs between the shippers and that the move changes on purpose.
/// </summary>
public class ShipperTransportConfigurationTests
{
	private const string CloudId = "name:ZXUtY2VudHJhbC0xLmF3cy5jbG91ZC5lcy5pbzo0NDMkYWJjJGRlZg==";
	private const string CloudHost = "https://abc.eu-central-1.aws.cloud.es.io/";
	private static readonly Uri One = new("http://node1:9200");
	private static readonly Uri[] Two = [new("http://node1:9200"), new("http://node2:9200")];

	private static string Basic(string user, string pass) => $"Basic {Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{user}:{pass}"))}";

	// Serilog -------------------------------------------------------------------------------------------------------------------------

	private static TransportSnapshot Serilog(Func<global::Serilog.Configuration.LoggerSinkConfiguration, LoggerConfiguration> configure)
	{
		using var logger = configure(new LoggerConfiguration().WriteTo).CreateLogger();
		return TransportSnapshot.Of(logger);
	}

	private static TransportSnapshot SerilogNodes(ICollection<Uri> nodes, bool sniffing = false, string? apiKey = null, string? user = null, string? pass = null,
		Uri? proxy = null, string? proxyUser = null, string? proxyPass = null, string? fingerprint = null, bool debug = false) =>
		Serilog(w => w.Elasticsearch(BootstrapMethod.None, nodes, sniffing, apiKey: apiKey, username: user, password: pass,
			proxy: proxy, proxyUsername: proxyUser, proxyPassword: proxyPass, fingerprint: fingerprint, debugMode: debug));

	private static TransportSnapshot SerilogCloud(Uri? endpoint = null, string? cloudId = null, string? apiKey = null, string? user = null, string? pass = null) =>
		Serilog(w => w.ElasticCloud(BootstrapMethod.None, endpoint, cloudId, apiKey, user, pass));

	[Test]
	public void SerilogSeveralNodesAreAStaticPool() =>
		SerilogNodes(Two).Should().BeEquivalentTo(new TransportSnapshot("StaticNodePool", Two.Select(u => u.ToString()).ToArray(), null, null, null, null, false));

	[Test]
	public void SerilogSniffingIsASniffingPool() => SerilogNodes(Two, sniffing: true).Pool.Should().Be("SniffingNodePool");

	[Test]
	public void SerilogOneNodeIsAStaticPoolToday() => SerilogNodes([One]).Pool.Should().Be("StaticNodePool");

	[Test]
	public void SerilogBasicAuthentication() => SerilogNodes(Two, user: "u", pass: "p").Authentication.Should().Be(Basic("u", "p"));

	[Test]
	public void SerilogApiKey() => SerilogNodes(Two, apiKey: "key").Authentication.Should().Be("ApiKey key");

	[Test]
	public void SerilogTheApiKeyWinsOverBasicAuthenticationToday() => SerilogNodes(Two, apiKey: "key", user: "u", pass: "p").Authentication.Should().Be("ApiKey key");

	[Test]
	public void SerilogOneOfUsernameAndPasswordIsNoAuthentication() => SerilogNodes(Two, user: "u").Authentication.Should().BeNull();

	[Test]
	public void SerilogProxyFingerprintAndDebugMode()
	{
		var s = SerilogNodes(Two, proxy: new Uri("http://proxy:3128"), proxyUser: "pu", proxyPass: "pp", fingerprint: "AB:CD", debug: true);
		s.Proxy.Should().Be("http://proxy:3128/");
		s.ProxyUser.Should().Be("pu");
		s.Fingerprint.Should().Be("AB:CD");
		s.DebugMode.Should().BeTrue();
	}

	[Test]
	public void SerilogACloudIdWithAnApiKeyIsACloudPool()
	{
		var s = SerilogCloud(cloudId: CloudId, apiKey: "key");
		s.Pool.Should().Be("CloudNodePool");
		s.Nodes.Should().Equal(CloudHost);
		s.Authentication.Should().Be("ApiKey key");
	}

	[Test]
	public void SerilogACloudIdWithBasicAuthenticationIsACloudPool() =>
		SerilogCloud(cloudId: CloudId, user: "u", pass: "p").Authentication.Should().Be(Basic("u", "p"));

	[Test]
	public void SerilogACloudIdWithoutCredentialsIsRejected() =>
		FluentActions.Invoking(() => SerilogCloud(cloudId: CloudId)).Should().Throw<ArgumentException>();

	[Test]
	public void SerilogACloudIdAndAnEndpointAreRejectedToday() =>
		FluentActions.Invoking(() => SerilogCloud(One, CloudId, "key")).Should().Throw<ArgumentException>();

	[Test]
	public void SerilogAnEndpointAloneIsAStaticPoolToday() => SerilogCloud(One).Pool.Should().Be("StaticNodePool");

	// BenchmarkDotNet -----------------------------------------------------------------------------------------------------------------

	private static TransportSnapshot Exporter(ElasticsearchBenchmarkExporterOptions options)
	{
		options.EnableDebugMode = false;
		return TransportSnapshot.Of(new ElasticsearchBenchmarkExporter(options));
	}

	[Test]
	public void ExporterOneNodeIsASingleNodePool() => Exporter(new ElasticsearchBenchmarkExporterOptions(One)).Pool.Should().Be("SingleNodePool");

	[Test]
	public void ExporterOneNodeThatSniffsIsASniffingPool() =>
		Exporter(new ElasticsearchBenchmarkExporterOptions(One) { UseSniffingNodePool = true }).Pool.Should().Be("SniffingNodePool");

	[Test]
	public void ExporterSeveralNodesAreAStaticPool() => Exporter(new ElasticsearchBenchmarkExporterOptions(Two)).Pool.Should().Be("StaticNodePool");

	[Test]
	public void ExporterSeveralNodesThatSniffAreASniffingPool() =>
		Exporter(new ElasticsearchBenchmarkExporterOptions(Two) { UseSniffingNodePool = true }).Pool.Should().Be("SniffingNodePool");

	[Test]
	public void ExporterACloudIdWithAnApiKeyIsACloudPool()
	{
		var s = Exporter(new ElasticsearchBenchmarkExporterOptions(One) { CloudId = CloudId, ApiKey = "key" });
		s.Pool.Should().Be("CloudNodePool");
		s.Authentication.Should().Be("ApiKey key");
	}

	[Test]
	public void ExporterACloudIdBeatsTheNodesToday() =>
		Exporter(new ElasticsearchBenchmarkExporterOptions(Two) { CloudId = CloudId, Username = "u", Password = "p" }).Nodes.Should().Equal(CloudHost);

	[Test]
	public void ExporterTheCloudIdAndApiKeyConstructorShipsToTheCloud()
	{
		var s = TransportSnapshot.Of(new ElasticsearchBenchmarkExporter(CloudId, "key"));
		s.Pool.Should().Be("CloudNodePool");
		s.Nodes.Should().Equal(CloudHost);
		s.Authentication.Should().Be("ApiKey key");
	}

	[Test]
	public void ExporterACloudIdWithoutCredentialsIsRejected() =>
		FluentActions.Invoking(() => Exporter(new ElasticsearchBenchmarkExporterOptions(One) { CloudId = CloudId })).Should().Throw<Exception>();

	[Test]
	public void ExporterDebugMode()
	{
		var options = new ElasticsearchBenchmarkExporterOptions(One) { EnableDebugMode = true };
		TransportSnapshot.Of(new ElasticsearchBenchmarkExporter(options)).DebugMode.Should().BeTrue();
	}

	// Microsoft.Extensions.Logging ---------------------------------------------------------------------------------------------------------

	private static TransportSnapshot Provider(ShipToOptions shipTo, string? fingerprint = null)
	{
		var options = new ElasticsearchLoggerOptions { ShipTo = shipTo, CertificateFingerprint = fingerprint };
		using var config = options.ToTransportSettings().CreateConfiguration();
		return TransportSnapshot.Of(config);
	}

	[Test]
	public void ProviderOneNodeIsASingleNodePool() => Provider(new ShipToOptions { Nodes = [One] }).Pool.Should().Be("SingleNodePool");

	[Test]
	public void ProviderSeveralNodesSniffByDefault() => Provider(new ShipToOptions { Nodes = Two }).Pool.Should().Be("SniffingNodePool");

	[Test]
	public void ProviderBasicAuthenticationWinsOverTheApiKey() =>
		Provider(new ShipToOptions { Nodes = Two, ApiKey = "key", Username = "u", Password = "p" }).Authentication.Should().Be(Basic("u", "p"));

	[Test]
	public void ProviderNodesWinOverACloudId()
	{
		var s = Provider(new ShipToOptions { Nodes = Two, CloudId = CloudId, ApiKey = "key" });
		s.Pool.Should().Be("SniffingNodePool");
		s.Nodes.Should().BeEquivalentTo(Two.Select(u => u.ToString()));
	}

	[Test]
	public void ProviderTheTopLevelFingerprintIsTheFallback() =>
		Provider(new ShipToOptions { Nodes = Two }, "TOP").Fingerprint.Should().Be("TOP");

	// NLog ----------------------------------------------------------------------------------------------------------------------------

	private static TransportSnapshot NLog(Action<global::NLog.Targets.ElasticsearchTarget> configure)
	{
		var target = new global::NLog.Targets.ElasticsearchTarget { Name = "elastic" };
		configure(target);
		var factory = new LogFactory();
		var config = new LoggingConfiguration(factory);
		config.AddRule(global::NLog.LogLevel.Trace, global::NLog.LogLevel.Fatal, target);
		factory.Configuration = config;
		try
		{
			return TransportSnapshot.Of(target);
		}
		finally
		{
			factory.Shutdown();
		}
	}

	[Test]
	public void NLogOneNodeIsASingleNodePool() => NLog(t => t.NodeUris = "http://node1:9200").Pool.Should().Be("SingleNodePool");

	[Test]
	public void NLogSeveralNodesSniffByDefault() => NLog(t => t.NodeUris = "http://node1:9200,http://node2:9200").Pool.Should().Be("SniffingNodePool");

	[Test]
	public void NLogBasicAuthenticationWinsOverTheApiKey() =>
		NLog(t => { t.NodeUris = "http://node1:9200"; t.ApiKey = "key"; t.Username = "u"; t.Password = "p"; }).Authentication.Should().Be(Basic("u", "p"));

	[Test]
	public void NLogNodesWinOverACloudId()
	{
		var s = NLog(t => { t.NodeUris = "http://node1:9200,http://node2:9200"; t.CloudId = CloudId; t.ApiKey = "key"; t.NodePoolType = global::NLog.Targets.ElasticPoolType.Unknown; });
		s.Nodes.Should().BeEquivalentTo("http://node1:9200/", "http://node2:9200/");
	}

	[Test]
	public void NLogACloudIdAloneIsACloudPool()
	{
		var s = NLog(t => { t.CloudId = CloudId; t.ApiKey = "key"; });
		s.Pool.Should().Be("CloudNodePool");
		s.Authentication.Should().Be("ApiKey key");
	}
}
