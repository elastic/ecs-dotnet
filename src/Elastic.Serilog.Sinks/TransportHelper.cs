// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Collections.Generic;
using System.Linq;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Transport;
using Elastic.Transport.Products;
using Elastic.Transport.Products.Elasticsearch;
using Serilog.Debugging;

namespace Elastic.Serilog.Sinks
{
	internal static class TransportHelper
	{
		private static readonly ProductRegistration DefaultProduct = ElasticsearchProductRegistration.Default;

		private static void Log(NodeStateChange change) => SelfLog.WriteLine("{0}", ElasticTransportSettings.Describe(change));

		public static TransportConfiguration Default() =>
			new TransportConfiguration(new Uri("http://localhost:9200"), DefaultProduct) { OnNodeStateChanged = Log };

		/// <summary> The one way the sink builds a transport configuration: through <see cref="ElasticTransportSettings"/>, which owns the precedence rules </summary>
		public static TransportConfigurationDescriptor Create(ElasticTransportSettings settings)
		{
			settings.OnNodeStateChanged = Log;
			return settings.CreateConfiguration();
		}

		public static TransportConfigurationDescriptor Nodes(ICollection<Uri> nodes, bool sniffing)
		{
			if (nodes.Count == 0)
				throw new ArgumentException("At least one node is required", nameof(nodes));
			return Create(new ElasticTransportSettings { Nodes = nodes.ToArray(), Sniffing = sniffing });
		}

		public static TransportConfigurationDescriptor Cloud(string cloudId, string apiKey) =>
			Create(new ElasticTransportSettings { CloudId = cloudId, ApiKey = apiKey });

		public static TransportConfigurationDescriptor Cloud(string cloudId, string username, string password) =>
			Create(new ElasticTransportSettings { CloudId = cloudId, Username = username, Password = password });
	}
}
