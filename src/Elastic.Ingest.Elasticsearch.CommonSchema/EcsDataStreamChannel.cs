#nullable enable
using System;
using System.Collections.Generic;
using Elastic.Channels.Diagnostics;
using Elastic.Ingest.Elasticsearch.Serialization;
using Elastic.CommonSchema;
using Elastic.CommonSchema.Serialization;
using Elastic.Ingest.Elasticsearch.CommonSchema.Steps;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Ingest.Elasticsearch.Strategies;
using Elastic.Transport;

namespace Elastic.Ingest.Elasticsearch.CommonSchema
{
	/// <summary>
	/// An channel implementation that allows you to push ECS data to Elasticsearch data streams
	/// </summary>
	public class EcsDataStreamChannel<TEcsDocument> : IngestChannel<TEcsDocument>
		where TEcsDocument : EcsDocument
	{
		/// <inheritdoc cref="EcsDataStreamChannel{TEcsDocument}"/>
		public EcsDataStreamChannel(IngestChannelOptions<TEcsDocument> options) : this(options, null) { }

		/// <inheritdoc cref="EcsDataStreamChannel{TEcsDocument}"/>
		public EcsDataStreamChannel(
			IngestChannelOptions<TEcsDocument> options,
			ICollection<IChannelCallbacks<TEcsDocument, BulkResponse>>? callbackListeners
		) : base(options, callbackListeners) { }

		/// <summary>
		/// Create the options of a channel that writes to <paramref name="dataStream"/>.
		/// </summary>
		/// <param name="transport">The transport the channel sends its bulk requests over</param>
		/// <param name="dataStream">The data stream to write to</param>
		/// <param name="ilmPolicy">Registers a component template that ensures the template is managed by this ilm policy</param>
		/// <param name="bootstrapMethod">
		/// Either None (the default: the templates are not registered), Silent (quiet exit), Failure (throw exceptions).
		/// The channel registers the templates before its first export.
		/// </param>
		public static IngestChannelOptions<TEcsDocument> CreateOptions(
			ITransport transport,
			DataStreamName dataStream,
			string? ilmPolicy = null,
			BootstrapMethod bootstrapMethod = BootstrapMethod.None
		)
		{
			if (transport is null)
				throw new ArgumentNullException(nameof(transport));
			if (dataStream is null)
				throw new ArgumentNullException(nameof(dataStream));

			var unversioned = dataStream.GetTemplateName();
			var strategy = new IngestStrategy<TEcsDocument>(
				EcsBootstrap.Versioned(unversioned),
				dataStream.GetNamespaceWildcard(),
				EcsBootstrap.Plan(unversioned, ilmPolicy, dataStream: true),
				IngestTarget.DataStream<TEcsDocument>(dataStream.ToString(), IngestChannelDefaults.BulkPathAndQuery),
				new NoAliasStrategy(),
				dataStreamType: dataStream.Type
			);
			return new IngestChannelOptions<TEcsDocument>(transport, strategy)
			{
				BootstrapMethod = bootstrapMethod,
				SerializerContext = EcsJsonContext.Default
			};
		}
	}
}
