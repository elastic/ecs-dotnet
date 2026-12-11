// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text.Json;
using Elastic.Channels;
using Elastic.Clients.Elasticsearch.IndexManagement;
using Elastic.CommonSchema;
using Elastic.CommonSchema.Serialization;
using Elastic.Ingest.Elasticsearch.Indices;
using Elastic.Transport;
using AwesomeAssertions;
using TUnit.Core;
using HttpMethod = Elastic.Transport.HttpMethod;

namespace Elastic.Ingest.Elasticsearch.CommonSchema.IntegrationTests;

[ClassDataSource<IngestionCluster>(Shared = SharedType.Keyed, Key = nameof(IngestionCluster))]
public class IndexIngestionTests : IntegrationTestBase
{
	public IndexIngestionTests(IngestionCluster cluster) : base(cluster)
	{
	}

	[Test]
	public async Task EnsureDocumentsEndUpInIndex()
	{
		var suffix = Guid.NewGuid().ToString("N")[..8];
		var indexPrefix = $"catalog-data-{suffix}-";
		var slim = new CountdownEvent(1);
		var options = new EcsIndexChannelOptions<CatalogDocument>(Client.Transport, indexPrefix + "{0:yyyy.MM.dd}")
		{
			IndexOffset = TimeSpan.Zero,
			Id = c => c.Id,
			Timestamp = c => c.Created,
			IlmPolicy = "7-days-default",
			BufferOptions = new BufferOptions
			{
				WaitHandle = slim, ExportMaxConcurrency = 1,
				// the default lifetime (10s) is also the test's wait: flush a single document promptly
				OutboundBufferMaxLifetime = TimeSpan.FromSeconds(1),
			}
		};
		var channel = new EcsIndexChannel<CatalogDocument>(options);
		var bootstrapped = await channel.BootstrapElasticsearchAsync(BootstrapMethod.Failure);
		bootstrapped.Should().BeTrue("Expected to be able to bootstrap index channel");

		var date = DateTimeOffset.Parse("2024-05-27T10:00:00Z");
		var indexName = string.Format(indexPrefix + "{0:yyyy.MM.dd}", date);

		var index = await Client.Indices.GetAsync(new GetIndexRequest(indexName));
		index.Indices.Should().BeNullOrEmpty();

		channel.TryWrite(new CatalogDocument { Created = date, Title = "Hello World!", Id = "hello-world" });
		if (!slim.WaitHandle.WaitOne(TimeSpan.FromSeconds(30)))
			throw new Exception($"No flush occurred in 30 seconds: {channel.DiagnosticsListener}", channel.DiagnosticsListener?.ObservedException);

		// Wait for the document to become searchable.
		var searchResult = await WaitForDocumentAsync<CatalogDocument>(indexName, TimeSpan.FromSeconds(10));
		searchResult.Should().NotBeNull();
		searchResult.Total.Should().Be(1);

		var storedDocument = searchResult.Documents.First();
		storedDocument.Id.Should().Be("hello-world");
		storedDocument.Title.Should().Be("Hello World!");

		var hit = searchResult.Hits.First();
		hit.Index.Should().Be(indexName);

		// bug in client
		// https://github.com/elastic/elasticsearch-net/issues/7221
		var indexResponse =
			await Client.Transport.RequestAsync<StringResponse>(HttpMethod.GET, $"/{indexName}");

		indexResponse.ApiCallDetails.HasSuccessfulStatusCode.Should().BeTrue("{0}", indexResponse.ApiCallDetails.DebugInformation);

		// Bug in client, for now assume template was applied because the ILM policy is set on the index.
		indexResponse.ApiCallDetails.DebugInformation.Should().Contain(@"""7-days-default""");
	}

	[Test]
	public async Task UseCustomEventWriter()
	{
		var suffix = Guid.NewGuid().ToString("N")[..8];
		var indexPrefix = $"custom-catalog-data-{suffix}-";
		var slim = new CountdownEvent(1);
		// the document is dated in UTC: the index of its day, whatever the local offset
		var options = new EcsIndexChannelOptions<CatalogDocument>(Client.Transport, indexPrefix + "{0:yyyy.MM.dd}")
		{
			IndexOffset = TimeSpan.Zero,
			Id = c => c.Id,
			Timestamp = c => c.Created,
			IlmPolicy = "7-days-default",
			BufferOptions = new BufferOptions
			{
				WaitHandle = slim, ExportMaxConcurrency = 1,
				// the default lifetime (10s) is also the test's wait: flush a single document promptly
				OutboundBufferMaxLifetime = TimeSpan.FromSeconds(1),
			}
		};
		options.EventWriter = new CustomEventWriter<CatalogDocument>();
		var channel = new EcsIndexChannel<CatalogDocument>(options);

		var bootstrapped = await channel.BootstrapElasticsearchAsync(BootstrapMethod.Failure);
		bootstrapped.Should().BeTrue("Expected to be able to bootstrap index channel");

		var date = DateTimeOffset.Parse("2024-05-27T23:56:15.785Z");
		var indexName = string.Format(indexPrefix + "{0:yyyy.MM.dd}", date);

		var index = await Client.Indices.GetAsync(new GetIndexRequest(indexName));
		index.Indices.Should().BeNullOrEmpty();

		channel.TryWrite(new CatalogDocument
		{
			Created = date,
			Title = "Hello World!",
			Id = "hello-world",
			Metadata = new MetadataDictionary { { "MyEnum", MyEnum.Two } }
		});

		if (!slim.WaitHandle.WaitOne(TimeSpan.FromSeconds(30)))
			throw new Exception($"No flush occurred in 30 seconds: {channel.DiagnosticsListener}", channel.DiagnosticsListener?.ObservedException);

		// Wait for the document to become searchable.
		var searchResult = await WaitForDocumentAsync<JsonDocument>(indexName, TimeSpan.FromSeconds(10));
		searchResult.Should().NotBeNull();
		searchResult.Total.Should().Be(1);

		var root = searchResult.Documents.First().RootElement;
		root.GetProperty("created").GetString().Should().Be("2024-05-27T23:56:15.785+00:00");
		root.GetProperty("title").GetString().Should().Be("Hello World!");
		root.GetProperty("id").GetString().Should().Be("hello-world");
		root.GetProperty("metadata").GetProperty("MyEnum").GetString().Should().Be("Two");
	}

	private async Task<Clients.Elasticsearch.SearchResponse<T>?> WaitForDocumentAsync<T>(string indexName, TimeSpan timeout)
	{
		var stopwatch = System.Diagnostics.Stopwatch.StartNew();
		
		while (stopwatch.Elapsed < timeout)
		{
			var refreshResult = await Client.Indices.RefreshAsync(indexName);
			refreshResult.IsValidResponse.Should().BeTrue("{0}", refreshResult.DebugInformation);

			var searchResult = await Client.SearchAsync<T>(s => s.Indices(indexName));
			if (searchResult.Total != 0)
				return searchResult;

			await Task.Delay(200);
		}

		return null;    // Failed to find document within the timeout period.
	}
}
