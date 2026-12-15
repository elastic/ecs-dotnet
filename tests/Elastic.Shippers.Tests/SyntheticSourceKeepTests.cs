// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text;
using AwesomeAssertions;
using Elastic.CommonSchema;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// The component templates of ECS 9 set <c>synthetic_source_keep</c>, which an Elasticsearch before 8.15 refuses (#532). Where the cluster refuses it,
/// the template is registered without the parameter, which is what such a cluster does anyway: <c>"none"</c> is the default.
/// </summary>
public class SyntheticSourceKeepTests
{
	private const string Parameter = "synthetic_source_keep";
	private static readonly DataStreamName Stream = new("logs", "synthetic", "tests");

	private const string Refusal =
		"{\"error\":{\"type\":\"mapper_parsing_exception\",\"reason\":\"Failed to parse mapping: unknown parameter [synthetic_source_keep] on mapper [tags] of type [keyword]\"},\"status\":400}";

	[Test]
	public async Task AClusterThatDoesNotKnowTheParameterGetsTheTemplatesWithoutIt()
	{
		var cluster = new Cluster(knowsTheParameter: false);

		(await BootstrapAsync(cluster)).Should().BeTrue();

		cluster.Accepted.Should().NotBeEmpty();
		cluster.Accepted.Values.Should().OnlyContain(body => !body.Contains(Parameter), "the cluster accepted only what it knows");
		cluster.Accepted.Keys.Should().Contain(k => k.StartsWith("_index_template/", StringComparison.Ordinal), "the bootstrap went on to the index template");
		cluster.Rejected.Should().NotBeEmpty();
	}

	[Test]
	public async Task AClusterThatKnowsTheParameterGetsItAndIsAskedOnce()
	{
		var cluster = new Cluster(knowsTheParameter: true);

		(await BootstrapAsync(cluster)).Should().BeTrue();

		cluster.Rejected.Should().BeEmpty();
		cluster.Accepted.Values.Should().Contain(body => body.Contains(Parameter));
		cluster.Puts.Should().OnlyHaveUniqueItems("a template that is accepted is not sent again");
	}

	[Test]
	public async Task AnotherRefusalOfATemplateStaysAFailure()
	{
		var cluster = new Cluster(knowsTheParameter: true, refuseWith: "{\"error\":{\"type\":\"illegal_argument_exception\",\"reason\":\"no\"},\"status\":400}");

		await FluentActions.Awaiting(() => BootstrapAsync(cluster)).Should().ThrowAsync<Exception>().WithMessage("*Failure to create component template*");

		cluster.Puts.Should().OnlyHaveUniqueItems("a refusal that is not about the parameter is not retried");
	}

	private static Task<bool> BootstrapAsync(Cluster cluster) =>
		new EcsDataStreamChannel<EcsDocument>(new EcsDataStreamChannelOptions<EcsDocument>(
				new DistributedTransport(new TransportConfigurationDescriptor(new SingleNodePool(new Uri("http://localhost:9200")), invoker: cluster,
					productRegistration: ElasticsearchProductRegistration.Default)), Stream))
			.BootstrapElasticsearchAsync(BootstrapMethod.Failure);

	/// <summary> Refuses a component template that has the parameter, when it does not know it, and says what it would refuse otherwise </summary>
	private sealed class Cluster(bool knowsTheParameter, string? refuseWith = null) : IRequestInvoker
	{
		private readonly InMemoryRequestInvoker _ok = new([], statusCode: 200);
		private readonly InMemoryRequestInvoker _missing = new([], statusCode: 404);

		public Dictionary<string, string> Accepted { get; } = [];
		public List<string> Rejected { get; } = [];
		public List<string> Puts { get; } = [];

		public ResponseFactory ResponseFactory => _ok.ResponseFactory;

		public TResponse Request<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
			where TResponse : TransportResponse, new() =>
			Pick(endpoint, boundConfiguration, postData).Request<TResponse>(endpoint, boundConfiguration, postData);

		public Task<TResponse> RequestAsync<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData, CancellationToken cancellationToken)
			where TResponse : TransportResponse, new() =>
			Pick(endpoint, boundConfiguration, postData).RequestAsync<TResponse>(endpoint, boundConfiguration, postData, cancellationToken);

		private InMemoryRequestInvoker Pick(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
		{
			var path = endpoint.Uri.AbsolutePath.TrimStart('/');
			if (endpoint.Method == Elastic.Transport.HttpMethod.HEAD)
				return _missing;
			if (endpoint.Method != Elastic.Transport.HttpMethod.PUT || postData is null)
				return _ok;

			using var stream = new MemoryStream();
			postData.Write(stream, boundConfiguration.ConnectionSettings, false);
			var body = Encoding.UTF8.GetString(stream.ToArray());
			lock (Puts)
				Puts.Add(path);
			var refusal = refuseWith ?? (!knowsTheParameter && body.Contains(Parameter, StringComparison.Ordinal) ? Refusal : null);
			if (refusal is not null && path.StartsWith("_component_template/", StringComparison.Ordinal))
			{
				lock (Rejected)
					Rejected.Add(path);
				return new InMemoryRequestInvoker(Encoding.UTF8.GetBytes(refusal), statusCode: 400);
			}
			lock (Accepted)
				Accepted[path] = body;
			return _ok;
		}

		public void Dispose() { }
	}
}
