// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using Elastic.Clients.Elasticsearch;

namespace Elastic.Ingest.Elasticsearch.CommonSchema.IntegrationTests;

public abstract class IntegrationTestBase
{
	protected ElasticsearchClient Client { get; }

	protected IntegrationTestBase(IngestionCluster cluster) =>
		Client = cluster.CreateClient();
}
