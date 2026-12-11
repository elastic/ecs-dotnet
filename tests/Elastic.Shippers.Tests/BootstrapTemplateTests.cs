// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using Elastic.CommonSchema;
using Elastic.CommonSchema.Serialization;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Ingest.Elasticsearch.Indices;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using AwesomeAssertions;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// The channel registers the template of ECS documents under a name with the ECS version. An older release registered it
/// without the version, in the asynchronous bootstrap. Whichever of the two is there already is the template:
/// registering the other would overlap its index pattern, which Elasticsearch rejects.
/// </summary>
public class BootstrapTemplateTests
{
	private static readonly DataStreamName Stream = new("logs", "bootstrap", "tests");
	private const string IndexFormat = "bootstrap-tests-{0:yyyy.MM.dd}";

	private static string Plain(Kind kind) => kind == Kind.DataStream ? Stream.GetTemplateName() : "bootstrap-tests-template";
	private static string Versioned(Kind kind) => $"{Plain(kind)}-{EcsDocument.Version}";

	public enum Kind { DataStream, Index }

	[Test]
	[Arguments(Kind.DataStream)]
	[Arguments(Kind.Index)]
	public async Task RespectsATemplateWithoutTheEcsVersion(Kind kind)
	{
		var cluster = new TemplateCluster(Plain(kind));

		var registered = await BootstrapAsync(kind, cluster);

		registered.Should().BeTrue("a template that is there already is a bootstrap that succeeded");
		cluster.Puts.Should().BeEmpty();
	}

	[Test]
	[Arguments(Kind.DataStream)]
	[Arguments(Kind.Index)]
	public async Task RespectsATemplateWithTheEcsVersion(Kind kind)
	{
		var cluster = new TemplateCluster(Versioned(kind));

		var registered = await BootstrapAsync(kind, cluster);

		registered.Should().BeTrue();
		cluster.Puts.Should().BeEmpty();
	}

	[Test]
	[Arguments(Kind.DataStream)]
	[Arguments(Kind.Index)]
	public async Task RegistersTheTemplateWithTheEcsVersionOnAnEmptyCluster(Kind kind)
	{
		var cluster = new TemplateCluster();

		(await BootstrapAsync(kind, cluster)).Should().BeTrue();

		cluster.Puts.Should().Contain($"_index_template/{Versioned(kind)}");
		cluster.Puts.Where(p => p.StartsWith("_component_template/", StringComparison.Ordinal)).Should().NotBeEmpty();
		cluster.Puts.Should().NotContain($"_index_template/{Plain(kind)}");
	}

	[Test]
	[Arguments(Kind.DataStream)]
	[Arguments(Kind.Index)]
	public async Task NoneSendsNothing(Kind kind)
	{
		var cluster = new TemplateCluster();

		(await BootstrapAsync(kind, cluster, BootstrapMethod.None)).Should().BeTrue();

		cluster.Requests.Should().BeEmpty();
	}

	[Test]
	[Arguments(Kind.DataStream)]
	[Arguments(Kind.Index)]
	public async Task AnIlmPolicyGetsItsOwnComponentTemplate(Kind kind)
	{
		var cluster = new TemplateCluster();

		(await BootstrapAsync(kind, cluster, ilmPolicy: "my-policy")).Should().BeTrue();

		cluster.Puts.Should().Contain($"_component_template/{Versioned(kind)}-settings");
		cluster.Bodies[$"_component_template/{Versioned(kind)}-settings"].Should().Contain("\"index.lifecycle.name\": \"my-policy\"");
		cluster.Bodies[$"_index_template/{Versioned(kind)}"].Should().Contain($"{Versioned(kind)}-settings");
	}

	[Test]
	public async Task OnlyADataStreamTemplateIsADataStream()
	{
		var stream = new TemplateCluster();
		var index = new TemplateCluster();

		await BootstrapAsync(Kind.DataStream, stream);
		await BootstrapAsync(Kind.Index, index);

		stream.Bodies[$"_index_template/{Versioned(Kind.DataStream)}"].Should().Contain("\"data_stream\"");
		index.Bodies[$"_index_template/{Versioned(Kind.Index)}"].Should().NotContain("\"data_stream\"");
	}

	private static Task<bool> BootstrapAsync(Kind kind, TemplateCluster cluster, BootstrapMethod method = BootstrapMethod.Failure, string? ilmPolicy = null) =>
		kind == Kind.DataStream
			? new EcsDataStreamChannel<EcsDocument>(new EcsDataStreamChannelOptions<EcsDocument>(Transport(cluster), Stream) { IlmPolicy = ilmPolicy })
				.BootstrapElasticsearchAsync(method)
			: new EcsIndexChannel<EcsDocument>(new EcsIndexChannelOptions<EcsDocument>(Transport(cluster), IndexFormat) { IlmPolicy = ilmPolicy })
				.BootstrapElasticsearchAsync(method);

	private static ITransport Transport(TemplateCluster cluster) =>
		new DistributedTransport(new TransportConfigurationDescriptor(
			new SingleNodePool(new Uri("http://localhost:9200")),
			invoker: cluster,
			productRegistration: ElasticsearchProductRegistration.Default));

	/// <summary> Answers HEAD on the index templates it was given with a 200 and others with a 404, everything else with a 200, and records the writes. </summary>
	private sealed class TemplateCluster(params string[] templates) : IRequestInvoker
	{
		private readonly InMemoryRequestInvoker _found = new([], statusCode: 200);
		private readonly InMemoryRequestInvoker _missing = new([], statusCode: 404);

		public List<string> Puts { get; } = [];
		public List<string> Requests { get; } = [];
		public Dictionary<string, string> Bodies { get; } = [];

		public ResponseFactory ResponseFactory => _found.ResponseFactory;

		public TResponse Request<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
			where TResponse : TransportResponse, new()
		{
			Record(endpoint, boundConfiguration, postData);
			return Invoker(endpoint).Request<TResponse>(endpoint, boundConfiguration, postData);
		}

		public Task<TResponse> RequestAsync<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData, CancellationToken cancellationToken)
			where TResponse : TransportResponse, new()
		{
			Record(endpoint, boundConfiguration, postData);
			return Invoker(endpoint).RequestAsync<TResponse>(endpoint, boundConfiguration, postData, cancellationToken);
		}

		private void Record(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
		{
			if (endpoint.Method != Elastic.Transport.HttpMethod.PUT || postData is null)
				return;
			using var stream = new MemoryStream();
			postData.Write(stream, boundConfiguration.ConnectionSettings, false);
			Bodies[endpoint.Uri.AbsolutePath.TrimStart('/')] = System.Text.Encoding.UTF8.GetString(stream.ToArray());
		}

		private InMemoryRequestInvoker Invoker(Endpoint endpoint)
		{
			var path = endpoint.Uri.AbsolutePath.TrimStart('/');
			Requests.Add($"{endpoint.Method} {path}");
			if (endpoint.Method == Elastic.Transport.HttpMethod.HEAD)
				return templates.Any(t => path == $"_index_template/{t}") ? _found : _missing;
			if (endpoint.Method == Elastic.Transport.HttpMethod.PUT)
				Puts.Add(path);
			return _found;
		}

		public void Dispose() { }
	}
}
