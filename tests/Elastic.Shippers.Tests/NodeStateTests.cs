// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using AwesomeAssertions;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary> A node going out of rotation, and coming back, reaches the callback of <see cref="ElasticTransportSettings"/> </summary>
public class NodeStateTests
{
	[Test]
	public async Task ANodeThatFailsIsReportedAsOutAndOneThatAnswersAgainAsBack()
	{
		var changes = new List<NodeStateChange>();
		var broken = new BrokenNode("node1");
		var settings = new ElasticTransportSettings
		{
			Nodes = [new Uri("http://node1:9200"), new Uri("http://node2:9200")],
			NodePool = ElasticNodePoolKind.Static,
			DisablePing = true,
			DeadTimeout = TimeSpan.FromMilliseconds(50),
			RequestInvoker = broken,
			OnNodeStateChanged = c => { lock (changes) changes.Add(c); }
		};
		using var configuration = settings.CreateConfiguration();
		var transport = new DistributedTransport(configuration);

		for (var i = 0; i < 4; i++)
			await transport.RequestAsync<StringResponse>(Elastic.Transport.HttpMethod.GET, "/");

		changes.Should().Contain(c => c.Kind == NodeStateChangeKind.MarkedDead && c.Node.Uri.Host == "node1");
		ElasticTransportSettings.Describe(changes.First(c => c.Kind == NodeStateChangeKind.MarkedDead))
			.Should().Contain("node1").And.Contain("out of rotation");

		broken.Heal();
		await Task.Delay(200);
		for (var i = 0; i < 4; i++)
			await transport.RequestAsync<StringResponse>(Elastic.Transport.HttpMethod.GET, "/");

		var recovered = changes.FirstOrDefault(c => c.Kind == NodeStateChangeKind.Recovered);
		recovered.Should().NotBeNull("the node answered again");
		ElasticTransportSettings.Describe(recovered!).Should().Contain("back in rotation");
	}

	/// <summary> Answers 503 for one host until it is healed </summary>
	private sealed class BrokenNode(string host) : IRequestInvoker
	{
		private readonly InMemoryRequestInvoker _ok = new([], statusCode: 200);
		private readonly InMemoryRequestInvoker _unavailable = new([], statusCode: 503);
		private volatile bool _healed;

		public void Heal() => _healed = true;

		public ResponseFactory ResponseFactory => _ok.ResponseFactory;

		public TResponse Request<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
			where TResponse : TransportResponse, new()
		{
			return Pick(endpoint).Request<TResponse>(endpoint, boundConfiguration, postData);
		}

		public Task<TResponse> RequestAsync<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData, CancellationToken cancellationToken)
			where TResponse : TransportResponse, new()
		{
			return Pick(endpoint).RequestAsync<TResponse>(endpoint, boundConfiguration, postData, cancellationToken);
		}

		private InMemoryRequestInvoker Pick(Endpoint endpoint) => !_healed && endpoint.Uri.Host == host ? _unavailable : _ok;

		public void Dispose() { }
	}
}
