// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using Elastic.Ingest.Elasticsearch.CommonSchema;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Elastic.Channels.Diagnostics;
using Elastic.Clients.Elasticsearch.IndexManagement;
using Elastic.CommonSchema;
using Elastic.Ingest.Elasticsearch;
using AwesomeAssertions;
using TUnit.Core;

namespace NLog.Targets.Elastic.IntegrationTests
{
	[ClassDataSource<LoggingCluster>(Shared = SharedType.Keyed, Key = nameof(LoggingCluster))]
	public class LoggingToIndexIngestionTests : TestBase
	{
		public LoggingToIndexIngestionTests(LoggingCluster cluster) : base(cluster) { }

		[Test]
		public async Task EnsureDocumentsEndUpInIndex()
		{
			var indexPrefix = "catalog-data-";
			var indexFormat = indexPrefix + "{0:yyyy.MM.dd}";

			using var _ = CreateLogger(out var logger, out var provider, out var @namespace, out var waitHandle, out var listener, (cfg) =>
			{
				cfg.IndexFormat = indexFormat;
				cfg.DataStreamType = "x";
				cfg.DataStreamSet = "dotnet";
				var nodesUris = string.Join(",", Client.ElasticsearchClientSettings.NodePool.Nodes.Select(n => n.Uri.ToString()).ToArray());
				cfg.NodeUris = nodesUris;
				cfg.NodePoolType = ElasticNodePoolKind.Static;
			});

			// the event is stamped by NLog's time source: pin it, so the index of the event is known
			var date = new DateTimeOffset(2024, 5, 27, 10, 0, 0, TimeSpan.Zero);
			var timeSource = global::NLog.Time.TimeSource.Current;
			global::NLog.Time.TimeSource.Current = new FixedTimeSource(date.UtcDateTime);
			try
			{
			var indexName = string.Format(indexFormat, date.ToLocalTime());

			var index = await Client.Indices.GetAsync(new GetIndexRequest(indexName));
			index.Indices.Should().BeNullOrEmpty();

			logger.Error("an error occurred!");

			if (!waitHandle.WaitOne(TimeSpan.FromSeconds(10)))
				throw new Exception($"No flush occurred in 10 seconds: {listener}", listener.ObservedException);

			listener.PublishSuccess.Should().BeTrue("{0}", listener);
			listener.ObservedException.Should().BeNull();

			var refreshResult = await Client.Indices.RefreshAsync(indexName);
			refreshResult.IsValidResponse.Should().BeTrue("{0}", refreshResult.DebugInformation);
			var searchResult = await Client.SearchAsync<EcsDocument>(s => s.Indices(indexName));
			searchResult.Total.Should().Be(1);

			var storedDocument = searchResult.Documents.First();
			storedDocument.Message.Should().Be("an error occurred!");

			var hit = searchResult.Hits.First();
			hit.Index.Should().Be(indexName);
			}
			finally
			{
				global::NLog.Time.TimeSource.Current = timeSource;
			}
		}

		private sealed class FixedTimeSource(DateTime utc) : global::NLog.Time.TimeSource
		{
			public override DateTime Time => utc;
			public override DateTime FromSystemTime(DateTime systemTime) => systemTime.ToUniversalTime();
		}
	}
}
