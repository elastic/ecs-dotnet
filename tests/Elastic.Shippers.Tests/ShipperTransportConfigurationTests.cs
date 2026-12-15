// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using AwesomeAssertions;
using CsCheck;
using Elastic.Ingest.Elasticsearch.CommonSchema;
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
/// Every shipper builds through <see cref="ElasticTransportSettings"/>, so they share one rule: a cloud id wins over nodes, an API key wins
/// over a username and password, one node is a single-node pool unless it sniffs.
/// </summary>
public class ShipperTransportConfigurationTests
{
	private const string CloudId = "name:ZXUtY2VudHJhbC0xLmF3cy5jbG91ZC5lcy5pbzo0NDMkYWJjJGRlZg==";
	private const string CloudHost = "https://abc.eu-central-1.aws.cloud.es.io/";
	private static readonly Uri One = new("http://node1:9200");
	private static readonly Uri[] Two = [new("http://node1:9200"), new("http://node2:9200")];

	private static string Basic(string user, string pass) => $"Basic {Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{user}:{pass}"))}";

	// One rule ------------------------------------------------------------------------------------------------------------------------

	private sealed record Case(int Nodes, bool Sniff, bool Cloud, bool ApiKey, bool Basic);

	private static int Iterations => int.TryParse(System.Environment.GetEnvironmentVariable("CSCHECK_ITERATIONS"), out var n) ? n : 60;

	private static bool Same(TransportSnapshot a, TransportSnapshot b) =>
		a.Pool == b.Pool && a.Nodes.Order().SequenceEqual(b.Nodes.Order()) && a.Authentication == b.Authentication && a.Proxy == b.Proxy
		&& a.ProxyUser == b.ProxyUser && a.Fingerprint == b.Fingerprint && a.DebugMode == b.DebugMode;

	/// <summary> The same inputs give the same configuration from every shipper that can take them, and it is the one the settings type gives </summary>
	[Test, Timeout(120_000)]
	public void EveryShipperBuildsTheConfigurationTheSettingsTypeBuilds(CancellationToken cancellationToken) =>
		Gen.Select(Gen.Int[1, 3], Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool, (nodes, sniff, cloud, apiKey, basic) => new Case(nodes, sniff, cloud, apiKey, basic))
			.Where(c => !c.Cloud || c.ApiKey || c.Basic) // a cloud id needs credentials
			.Sample(c =>
			{
				var nodes = Enumerable.Range(1, c.Nodes).Select(i => new Uri($"http://node{i}:9200")).ToArray();
				var settings = new ElasticTransportSettings
				{
					Nodes = nodes,
					Sniffing = c.Sniff,
					CloudId = c.Cloud ? CloudId : null,
					ApiKey = c.ApiKey ? "key" : null,
					Username = c.Basic ? "u" : null,
					Password = c.Basic ? "p" : null
				};
				using var oracle = settings.CreateConfiguration();
				var expected = TransportSnapshot.Of(oracle);

				var provider = Provider(new ElasticTransportSettings
				{
					Nodes = nodes, Sniffing = c.Sniff, CloudId = settings.CloudId, ApiKey = settings.ApiKey, Username = settings.Username, Password = settings.Password
				});
				var exporter = Exporter(new ElasticsearchBenchmarkExporterOptions(nodes)
				{
					UseSniffingNodePool = c.Sniff, CloudId = settings.CloudId, ApiKey = settings.ApiKey, Username = settings.Username, Password = settings.Password
				});

				var ok = Same(expected, provider) && Same(expected, exporter);
				if (c.Cloud)
				{
					// the endpoint overload takes one node
					if (c.Nodes == 1)
						ok &= Same(expected, SerilogCloud(nodes[0], settings.CloudId, settings.ApiKey, settings.Username, settings.Password));
				}
				else
				{
					ok &= Same(expected, SerilogNodes(nodes, c.Sniff, settings.ApiKey, settings.Username, settings.Password));
				}
				return ok;
			}, iter: Iterations);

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
	public void SerilogOneNodeIsASingleNodePool() => SerilogNodes([One]).Pool.Should().Be("SingleNodePool");

	[Test]
	public void SerilogOneNodeThatSniffsIsASniffingPool() => SerilogNodes([One], sniffing: true).Pool.Should().Be("SniffingNodePool");

	[Test]
	public void SerilogBasicAuthentication() => SerilogNodes(Two, user: "u", pass: "p").Authentication.Should().Be(Basic("u", "p"));

	[Test]
	public void SerilogApiKey() => SerilogNodes(Two, apiKey: "key").Authentication.Should().Be("ApiKey key");

	[Test]
	public void SerilogTheApiKeyWinsOverBasicAuthentication() => SerilogNodes(Two, apiKey: "key", user: "u", pass: "p").Authentication.Should().Be("ApiKey key");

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
		FluentActions.Invoking(() => SerilogCloud(cloudId: CloudId)).Should().Throw<InvalidOperationException>();

	[Test]
	public void SerilogACloudIdWinsOverAnEndpoint() => SerilogCloud(One, CloudId, "key").Nodes.Should().Equal(CloudHost);

	[Test]
	public void SerilogNeitherAnEndpointNorACloudIdIsRejected() =>
		FluentActions.Invoking(() => SerilogCloud()).Should().Throw<ArgumentException>();

	[Test]
	public void SerilogAnEndpointAloneIsASingleNodePool() => SerilogCloud(One).Pool.Should().Be("SingleNodePool");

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
	public void ExporterACloudIdWinsOverTheNodes() =>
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
		FluentActions.Invoking(() => Exporter(new ElasticsearchBenchmarkExporterOptions(One) { CloudId = CloudId })).Should().Throw<InvalidOperationException>();

	[Test]
	public void ExporterDebugMode()
	{
		var options = new ElasticsearchBenchmarkExporterOptions(One) { EnableDebugMode = true };
		TransportSnapshot.Of(new ElasticsearchBenchmarkExporter(options)).DebugMode.Should().BeTrue();
	}

	// Microsoft.Extensions.Logging ---------------------------------------------------------------------------------------------------------

	private static TransportSnapshot Provider(ElasticTransportSettings shipTo, string? fingerprint = null)
	{
		var options = new ElasticsearchLoggerOptions { ShipTo = shipTo, CertificateFingerprint = fingerprint };
		using var config = options.ToTransportSettings().CreateConfiguration();
		return TransportSnapshot.Of(config);
	}

	[Test]
	public void ProviderOneNodeIsASingleNodePool() => Provider(new ElasticTransportSettings { Nodes = [One] }).Pool.Should().Be("SingleNodePool");

	[Test]
	public void ProviderSeveralNodesSniffByDefault() => Provider(new ElasticTransportSettings { Nodes = Two }).Pool.Should().Be("SniffingNodePool");

	[Test]
	public void ProviderTheApiKeyWinsOverBasicAuthentication() =>
		Provider(new ElasticTransportSettings { Nodes = Two, ApiKey = "key", Username = "u", Password = "p" }).Authentication.Should().Be("ApiKey key");

	[Test]
	public void ProviderACloudIdWinsOverNodes()
	{
		var s = Provider(new ElasticTransportSettings { Nodes = Two, CloudId = CloudId, ApiKey = "key" });
		s.Pool.Should().Be("CloudNodePool");
		s.Nodes.Should().Equal(CloudHost);
	}

	[Test]
	public void ProviderOneNodeThatSniffsIsASniffingPool() => Provider(new ElasticTransportSettings { Nodes = [One], Sniffing = true }).Pool.Should().Be("SniffingNodePool");

	[Test]
	public void ProviderTheTopLevelFingerprintIsTheFallback() =>
		Provider(new ElasticTransportSettings { Nodes = Two }, "TOP").Fingerprint.Should().Be("TOP");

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
	public void NLogTheApiKeyWinsOverBasicAuthentication() =>
		NLog(t => { t.NodeUris = "http://node1:9200"; t.ApiKey = "key"; t.Username = "u"; t.Password = "p"; }).Authentication.Should().Be("ApiKey key");

	[Test]
	public void NLogACloudIdWinsOverNodes()
	{
		var s = NLog(t => { t.NodeUris = "http://node1:9200,http://node2:9200"; t.CloudId = CloudId; t.ApiKey = "key"; });
		s.Pool.Should().Be("CloudNodePool");
		s.Nodes.Should().Equal(CloudHost);
	}

	[Test]
	public void NLogACloudIdAloneIsACloudPool()
	{
		var s = NLog(t => { t.CloudId = CloudId; t.ApiKey = "key"; });
		s.Pool.Should().Be("CloudNodePool");
		s.Authentication.Should().Be("ApiKey key");
	}
}
