// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text;
using AwesomeAssertions;
using Elastic.CommonSchema;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// An index channel that writes to a write alias registers a template over the indices behind the alias, and tells the lifecycle policy which alias to roll over (#447).
/// </summary>
public class WriteAliasBootstrapTests
{
	private static async Task<Dictionary<string, string>> BootstrapAsync(EcsIndexChannelOptions<EcsDocument> options, Recorder cluster)
	{
		using var channel = new EcsIndexChannel<EcsDocument>(options);
		(await channel.BootstrapElasticsearchAsync(BootstrapMethod.Failure)).Should().BeTrue();
		return cluster.Accepted;
	}

	private static (Recorder Cluster, ITransport Transport) NewCluster()
	{
		var cluster = new Recorder();
		return (cluster, new DistributedTransport(new TransportConfigurationDescriptor(new SingleNodePool(new Uri("http://localhost:9200")), invoker: cluster,
			productRegistration: ElasticsearchProductRegistration.Default)));
	}

	[Test]
	public async Task TheTemplateOfAWriteAliasIsOverTheIndicesBehindItAndTheRolloverAliasIsSet()
	{
		var (cluster, transport) = NewCluster();
		var accepted = await BootstrapAsync(new EcsIndexChannelOptions<EcsDocument>(transport, "app-write", isWriteAlias: true) { IlmPolicy = "my-policy" }, cluster);

		accepted.Single(kv => kv.Key.StartsWith("_index_template/", StringComparison.Ordinal)).Value.Should().Contain("\"app-write-*\"");
		var settings = accepted.Single(kv => kv.Key.EndsWith("-settings", StringComparison.Ordinal)).Value;
		settings.Should().Contain("\"index.lifecycle.name\": \"my-policy\"").And.Contain("\"index.lifecycle.rollover_alias\": \"app-write\"");
	}

	[Test]
	public async Task TheTemplateOfAnIndexFormatIsOverItsWildcardWithoutARolloverAlias()
	{
		var (cluster, transport) = NewCluster();
		var accepted = await BootstrapAsync(new EcsIndexChannelOptions<EcsDocument>(transport, "app-{0:yyyy.MM.dd}") { IlmPolicy = "my-policy" }, cluster);

		accepted.Single(kv => kv.Key.StartsWith("_index_template/", StringComparison.Ordinal)).Value.Should().Contain("\"app-*\"");
		var settings = accepted.Single(kv => kv.Key.EndsWith("-settings", StringComparison.Ordinal)).Value;
		settings.Should().Contain("\"index.lifecycle.name\": \"my-policy\"").And.NotContain("rollover_alias");
	}

	[Test]
	public void AWriteAliasIsAFixedNameAndHasNoPlaceholder()
	{
		var (_, transport) = NewCluster();

		var act = () => new EcsIndexChannelOptions<EcsDocument>(transport, "app-{0:yyyy}", isWriteAlias: true);

		act.Should().Throw<ArgumentException>().WithMessage("*write alias*");
		new EcsIndexChannelOptions<EcsDocument>(transport, "app-write", isWriteAlias: true).IsWriteAlias.Should().BeTrue();
		new EcsIndexChannelOptions<EcsDocument>(transport, "app-{0:yyyy}").IsWriteAlias.Should().BeFalse();
	}

	/// <summary> Has no template yet, and keeps what is put </summary>
	private sealed class Recorder : IRequestInvoker
	{
		private readonly InMemoryRequestInvoker _ok = new([], statusCode: 200);
		private readonly InMemoryRequestInvoker _missing = new([], statusCode: 404);

		public Dictionary<string, string> Accepted { get; } = [];

		public ResponseFactory ResponseFactory => _ok.ResponseFactory;

		public TResponse Request<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
			where TResponse : TransportResponse, new() =>
			Pick(endpoint, boundConfiguration, postData).Request<TResponse>(endpoint, boundConfiguration, postData);

		public Task<TResponse> RequestAsync<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData, CancellationToken cancellationToken)
			where TResponse : TransportResponse, new() =>
			Pick(endpoint, boundConfiguration, postData).RequestAsync<TResponse>(endpoint, boundConfiguration, postData, cancellationToken);

		private InMemoryRequestInvoker Pick(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
		{
			if (endpoint.Method == Elastic.Transport.HttpMethod.HEAD)
				return _missing;
			if (endpoint.Method != Elastic.Transport.HttpMethod.PUT || postData is null)
				return _ok;
			using var stream = new MemoryStream();
			postData.Write(stream, boundConfiguration.ConnectionSettings, false);
			lock (Accepted)
				Accepted[endpoint.Uri.AbsolutePath.TrimStart('/')] = Encoding.UTF8.GetString(stream.ToArray());
			return _ok;
		}

		public void Dispose() { }
	}
}
