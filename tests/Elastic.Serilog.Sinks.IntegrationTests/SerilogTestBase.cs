// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Collections.Generic;
using Elastic.Clients.Elasticsearch;
using Elasticsearch.IntegrationDefaults;

namespace Elastic.Serilog.Sinks.IntegrationTests;

public abstract class SerilogTestBase<TCluster>
	where TCluster : TestClusterBase, new()
{
	protected ElasticsearchClient Client { get; }

	protected SerilogTestBase(SerilogCluster cluster, Func<ICollection<Uri>, ICollection<Uri>>? alterNodes = null) =>
		Client = cluster.CreateClient(alterNodes);
}

public abstract class SerilogTestBase : SerilogTestBase<SerilogCluster>
{
	protected SerilogTestBase(SerilogCluster cluster, Func<ICollection<Uri>, ICollection<Uri>>? alterNodes = null)
		: base(cluster, alterNodes) { }
}
