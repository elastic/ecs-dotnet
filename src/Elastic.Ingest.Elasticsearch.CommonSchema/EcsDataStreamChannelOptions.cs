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
			DataStream = dataStream;
			SerializerContext = EcsJsonContext.Default;
			// the templates are not registered unless asked for
			BootstrapMethod = BootstrapMethod.None;
		}

		/// <summary> The data stream the channel writes to, for a document that <see cref="DataStreamDecider"/> does not decide </summary>
		public DataStreamName DataStream { get; }

		/// <summary> Registers a component template that ensures the template is managed by this ilm policy </summary>
		public string? IlmPolicy
		{
			get => _holder.IlmPolicy;
			set => _holder.IlmPolicy = value;
		}

		/// <summary>
		/// Decides the data stream of each document, when it is not the one of the constructor: <c>logs-app-{level}</c> for instance. Return <c>null</c> for the data stream of the constructor.
		/// <para>
		/// Set it before the channel is created. The bulk request goes to <c>_bulk</c> and each document carries its own data stream, in an <c>_index</c> of the <c>create</c> action.
		/// </para>
		/// <para>
		/// What is bootstrapped (the component templates, the index template, the ILM policy) is the one of the data stream of the constructor, and nothing is for the
		/// names the decider returns: these need an index template that matches them (a data stream that is not created yet is created by the first document
		/// when a template says so; the built-in <c>logs-*-*</c> templates of Elasticsearch do). The decider runs for each document on the thread that writes it:
		/// keep it cheap and return a cached <see cref="DataStreamName"/> where you can.
		/// </para>
		/// </summary>
		public Func<TEcsDocument, DataStreamName?>? DataStreamDecider { get; set; }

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
