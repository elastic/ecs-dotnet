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
using FluentAssertions;
using Xunit;

namespace Elastic.Shippers.Tests;

/// <summary>
/// The synchronous bootstrap names its template with the ECS version, the asynchronous one does not. Whichever of the two
/// is there already is the template: registering the other would overlap its index pattern, which Elasticsearch rejects.
/// </summary>
public class BootstrapTemplateTests
{
	private static readonly DataStreamName Stream = new("logs", "bootstrap", "tests");
	private const string IndexFormat = "bootstrap-tests-{0:yyyy.MM.dd}";

	private static string Plain(Kind kind) => kind == Kind.DataStream ? Stream.GetTemplateName() : "bootstrap-tests-template";
	private static string Versioned(Kind kind) => $"{Plain(kind)}-{EcsDocument.Version}";

	public enum Kind { DataStream, Index }

	[Theory]
	[InlineData(Kind.DataStream)]
	[InlineData(Kind.Index)]
	public void SynchronousBootstrapRespectsATemplateOfTheAsynchronousOne(Kind kind)
	{
		var cluster = new TemplateCluster(Plain(kind));

		var registered = Bootstrap(kind, cluster, async: false);

		registered.Should().BeFalse("the template exists");
		cluster.Puts.Should().BeEmpty();
	}

	[Theory]
	[InlineData(Kind.DataStream)]
	[InlineData(Kind.Index)]
	public async Task AsynchronousBootstrapRespectsATemplateOfTheSynchronousOne(Kind kind)
	{
		var cluster = new TemplateCluster(Versioned(kind));

		var registered = await BootstrapAsync(kind, cluster);

		registered.Should().BeFalse("the template exists");
		cluster.Puts.Should().BeEmpty();
	}

	[Theory]
	[InlineData(Kind.DataStream)]
	[InlineData(Kind.Index)]
	public async Task BothRegisterTheTemplatesOfAnEmptyCluster(Kind kind)
	{
		var sync = new TemplateCluster();
		var async = new TemplateCluster();

		Bootstrap(kind, sync, async: false).Should().BeTrue();
		(await BootstrapAsync(kind, async)).Should().BeTrue();

		sync.Puts.Should().NotBeEmpty();
		async.Puts.Should().NotBeEmpty();
	}

	private static bool Bootstrap(Kind kind, TemplateCluster cluster, bool async) =>
		kind == Kind.DataStream
			? CreateDataStream(cluster).BootstrapElasticsearch(BootstrapMethod.Failure)
			: CreateIndex(cluster).BootstrapElasticsearch(BootstrapMethod.Failure);

	private static Task<bool> BootstrapAsync(Kind kind, TemplateCluster cluster) =>
		kind == Kind.DataStream
			? CreateDataStream(cluster).BootstrapElasticsearchAsync(BootstrapMethod.Failure)
			: CreateIndex(cluster).BootstrapElasticsearchAsync(BootstrapMethod.Failure);

	private static EcsDataStreamChannel<EcsDocument> CreateDataStream(TemplateCluster cluster) =>
		new(new DataStreamChannelOptions<EcsDocument>(Transport(cluster)) { DataStream = Stream, SerializerContext = EcsJsonContext.Default });

	private static EcsIndexChannel<EcsDocument> CreateIndex(TemplateCluster cluster) =>
		new(new IndexChannelOptions<EcsDocument>(Transport(cluster)) { IndexFormat = IndexFormat, SerializerContext = EcsJsonContext.Default });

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

		public ResponseFactory ResponseFactory => _found.ResponseFactory;

		public TResponse Request<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
			where TResponse : TransportResponse, new() =>
			Invoker(endpoint).Request<TResponse>(endpoint, boundConfiguration, postData);

		public Task<TResponse> RequestAsync<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData, CancellationToken cancellationToken)
			where TResponse : TransportResponse, new() =>
			Invoker(endpoint).RequestAsync<TResponse>(endpoint, boundConfiguration, postData, cancellationToken);

		private InMemoryRequestInvoker Invoker(Endpoint endpoint)
		{
			var path = endpoint.Uri.AbsolutePath.TrimStart('/');
			if (endpoint.Method == Elastic.Transport.HttpMethod.HEAD)
				return templates.Any(t => path == $"_index_template/{t}") ? _found : _missing;
			if (endpoint.Method == Elastic.Transport.HttpMethod.PUT)
				Puts.Add(path);
			return _found;
		}

		public void Dispose() { }
	}
}
