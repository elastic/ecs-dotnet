// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using Elastic.CommonSchema;
using Elastic.CommonSchema.Serialization;
using Elastic.Ingest.Elasticsearch.Steps;
using Elastic.Ingest.Elasticsearch.Strategies;
using Elastic.Mapping;
using Elastic.Transport;

namespace Elastic.Ingest.Elasticsearch.CommonSchema
{
	/// <summary>
	/// The options of an <see cref="EcsWiredStreamChannel{TEcsDocument}"/>: the transport and the root stream of the Elasticsearch wired streams it writes to.
	/// <para>
	/// Wired streams are in preview. <see cref="WiredStreamIngestEndpoint.LogsEcs"/> (<c>logs.ecs</c>) stores the ECS field names as they are and needs Elasticsearch 9.4
	/// or serverless. <see cref="WiredStreamIngestEndpoint.LogsOtel"/> (<c>logs.otel</c>) is for OpenTelemetry field names. <see cref="WiredStreamIngestEndpoint.Logs"/> (<c>logs</c>) normalises documents to
	/// OpenTelemetry on 9.2 and 9.3, ECS documents included.
	/// </para>
	/// <para>Elasticsearch manages a wired stream: nothing is bootstrapped, and the documents are written with <c>create</c> to <c>&lt;endpoint&gt;/_bulk</c>.</para>
	/// </summary>
	public class EcsWiredStreamChannelOptions<TEcsDocument> : IngestChannelOptions<TEcsDocument>
		where TEcsDocument : EcsDocument
	{
		/// <param name="transport">The transport the channel sends its bulk requests over</param>
		/// <param name="endpoint">The root stream to write to</param>
		public EcsWiredStreamChannelOptions(ITransport transport, WiredStreamIngestEndpoint endpoint = WiredStreamIngestEndpoint.LogsEcs)
			: this(transport, endpoint, CreateContext(endpoint)) { }

		private EcsWiredStreamChannelOptions(ITransport transport, WiredStreamIngestEndpoint endpoint, ElasticsearchTypeContext context)
			: base(transport, CreateStrategy(transport, context), context)
		{
			Endpoint = endpoint;
			SerializerContext = EcsJsonContext.Default;
			// a wired stream is managed by Elasticsearch: there is no template to register
			BootstrapMethod = BootstrapMethod.None;
		}

		/// <summary> The root stream the channel writes to </summary>
		public WiredStreamIngestEndpoint Endpoint { get; }

		private static ElasticsearchTypeContext CreateContext(WiredStreamIngestEndpoint endpoint) =>
			new(() => "{}", () => "{}", () => "{}", string.Empty, string.Empty, string.Empty, null, null, Elastic.Mapping.EntityTarget.WiredStream)
			{
				WiredStreamIngestEndpoint = endpoint,
				GetTimestamp = d => ((EcsDocument)d).Timestamp
			};

		private static IngestStrategy<TEcsDocument> CreateStrategy(ITransport transport, ElasticsearchTypeContext context)
		{
			if (transport is null)
				throw new ArgumentNullException(nameof(transport));
			// there is no template: the name is the stream, for what is reported
			var stream = context.ResolveWiredStreamBulkPathPrefix();
			return new IngestStrategy<TEcsDocument>(stream, stream, BootstrapPlans.None(), IngestTarget.WiredStream<TEcsDocument>(IngestChannelDefaults.BulkPathAndQuery, context.WiredStreamIngestEndpoint), new NoAliasStrategy());
		}
	}
}
