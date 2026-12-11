// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using Elastic.Clients.Elasticsearch;
using Elastic.Elasticsearch.Ephemeral;
using Elastic.TUnit.Elasticsearch.Core;
using Elastic.Transport;
using static Elastic.Elasticsearch.Managed.DetectedProxySoftware;

namespace Elasticsearch.IntegrationDefaults;

public static class TestClusterExtensions
{
	public static ElasticsearchClient CreateElasticsearchClient(
		this IEphemeralCluster cluster,
		Func<ElasticsearchClientSettings, ElasticsearchClientSettings> updateSettings,
		Func<ICollection<Uri>, ICollection<Uri>>? alterNodes = null
	)
	{
		var isCi = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI"));
		var nodes = cluster.NodesUris();
		if (alterNodes != null) nodes = alterNodes(nodes);
		var connectionPool = new StaticNodePool(nodes);
		var settings = new ElasticsearchClientSettings(connectionPool)
			.RequestTimeout(TimeSpan.FromSeconds(5))
			.ServerCertificateValidationCallback(CertificateValidations.AllowAll)
			.OnRequestCompleted(d =>
			{
				try
				{
					// ON CI only logged failed requests
					// Locally we just log everything for ease of development
					if (isCi)
					{
						if (!d.HasSuccessfulStatusCode)
							Console.WriteLine(d.DebugInformation);
					}
					else Console.WriteLine(d.DebugInformation);
				}
				catch
				{
					// ignored
				}
			})
			.EnableDebugMode();
		if (cluster.DetectedProxy != None)
		{
			var proxyUrl = cluster.DetectedProxy == Fiddler ? "ipv4.fiddler" : "localhost";
			settings = settings.Proxy(new Uri($"http://{proxyUrl}:8080"), null!, null!);
		}

		return new ElasticsearchClient(updateSettings(settings));
	}
}

/// <summary> Declare our cluster that we want to inject into our test classes </summary>
public abstract class TestClusterBase : ElasticsearchCluster<ElasticsearchConfiguration>
{
	private ElasticsearchClient? _client;

	protected TestClusterBase(int port = 9200, ClusterFeatures features = ClusterFeatures.None)
		: base(new ElasticsearchConfiguration("9.6.1", features) { StartingPortNumber = port, AutoWireKnownProxies = true }) { }

	protected virtual ElasticsearchClientSettings UpdateClientSettings(ElasticsearchClientSettings settings) => settings;

	/// <summary> The client of this cluster, or a new one when the nodes are altered </summary>
	public ElasticsearchClient CreateClient(Func<ICollection<Uri>, ICollection<Uri>>? alterNodes = null) =>
		alterNodes != null
			? this.CreateElasticsearchClient(UpdateClientSettings, alterNodes)
			: _client ??= this.CreateElasticsearchClient(UpdateClientSettings);
}
