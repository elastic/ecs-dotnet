// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using Elastic.CommonSchema;
using Elastic.CommonSchema.Serialization;
using Elastic.Ingest.Elasticsearch.CommonSchema.Steps;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Ingest.Elasticsearch.Strategies;
using Elastic.Transport;

namespace Elastic.Ingest.Elasticsearch.CommonSchema
{
	/// <summary>
	/// The options of an <see cref="EcsDataStreamChannel{TEcsDocument}"/>: the transport and the data stream it writes to.
	/// </summary>
	public class EcsDataStreamChannelOptions<TEcsDocument> : IngestChannelOptions<TEcsDocument>
		where TEcsDocument : EcsDocument
	{
		private readonly Holder _holder;

		/// <param name="transport">The transport the channel sends its bulk requests over</param>
		/// <param name="dataStream">The data stream to write to</param>
		public EcsDataStreamChannelOptions(ITransport transport, DataStreamName dataStream)
			: this(transport, dataStream, new Holder()) { }

		private EcsDataStreamChannelOptions(ITransport transport, DataStreamName dataStream, Holder holder)
			: base(transport, CreateStrategy(transport, dataStream, holder))
		{
			_holder = holder;
			SerializerContext = EcsJsonContext.Default;
			// the templates are not registered unless asked for
			BootstrapMethod = BootstrapMethod.None;
		}

		/// <summary> Registers a component template that ensures the template is managed by this ilm policy </summary>
		public string? IlmPolicy
		{
			get => _holder.IlmPolicy;
			set => _holder.IlmPolicy = value;
		}

		private static IngestStrategy<TEcsDocument> CreateStrategy(ITransport transport, DataStreamName dataStream, Holder holder)
		{
			if (transport is null)
				throw new ArgumentNullException(nameof(transport));
			if (dataStream is null)
				throw new ArgumentNullException(nameof(dataStream));

			var unversioned = dataStream.GetTemplateName();
			return new IngestStrategy<TEcsDocument>(
				EcsBootstrap.Versioned(unversioned),
				dataStream.GetNamespaceWildcard(),
				EcsBootstrap.Plan(unversioned, () => holder.IlmPolicy, dataStream: true),
				IngestTarget.DataStream<TEcsDocument>(dataStream.ToString(), IngestChannelDefaults.BulkPathAndQuery),
				new NoAliasStrategy(),
				dataStreamType: dataStream.Type
			);
		}

		// the strategy is fixed by the constructor, the bootstrap steps read the settings from here when they run
		private sealed class Holder
		{
			public string? IlmPolicy { get; set; }
		}
	}
}
