// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using System.Globalization;
using Elastic.CommonSchema;
using Elastic.CommonSchema.Serialization;
using Elastic.Ingest.Elasticsearch.CommonSchema.Steps;
using Elastic.Ingest.Elasticsearch.Strategies;
using Elastic.Mapping;
using Elastic.Transport;

namespace Elastic.Ingest.Elasticsearch.CommonSchema
{
	/// <summary>
	/// The options of an <see cref="EcsIndexChannel{TEcsDocument}"/>: the transport and the name of the index it writes to.
	/// </summary>
	public class EcsIndexChannelOptions<TEcsDocument> : IngestChannelOptions<TEcsDocument>
		where TEcsDocument : EcsDocument
	{
		private readonly Holder _holder;

		/// <param name="transport">The transport the channel sends its bulk requests over</param>
		/// <param name="indexFormat">The index name, with the timestamp of the document as <c>{0}</c>: <c>logs-{0:yyyy.MM.dd}</c></param>
		public EcsIndexChannelOptions(ITransport transport, string indexFormat)
			: this(transport, indexFormat, new Holder()) { }

		private EcsIndexChannelOptions(ITransport transport, string indexFormat, Holder holder)
			: base(transport, CreateStrategy(transport, indexFormat, holder), holder.Context)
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

		/// <summary> The offset of the timestamp the index name is formatted from. Null is the local offset, use <c>TimeSpan.Zero</c> for UTC. </summary>
		public TimeSpan? IndexOffset
		{
			get => _holder.IndexOffset;
			set => _holder.IndexOffset = value;
		}

		/// <summary>
		/// A per document <c>_id</c>. A document with an id is written with an <c>index</c> operation, one without with <c>create</c>.
		/// </summary>
		public Func<TEcsDocument, string?>? Id
		{
			get => _holder.Id;
			set => _holder.Id = value;
		}

		/// <summary> A per document timestamp to format the index name from. The default is the <c>@timestamp</c> of the document. </summary>
		public Func<TEcsDocument, DateTimeOffset?>? Timestamp
		{
			get => _holder.Timestamp;
			set => _holder.Timestamp = value;
		}

		private static IngestStrategy<TEcsDocument> CreateStrategy(ITransport transport, string indexFormat, Holder holder)
		{
			if (transport is null)
				throw new ArgumentNullException(nameof(transport));
			if (string.IsNullOrEmpty(indexFormat))
				throw new ArgumentNullException(nameof(indexFormat));

			// the name of the template: the format with a placeholder where the date goes, and its pattern with a wildcard
			var unversioned = string.Format(CultureInfo.InvariantCulture, indexFormat, "template");
			var wildcard = string.Format(CultureInfo.InvariantCulture, indexFormat, "*");

			holder.Context = new ElasticsearchTypeContext(
				() => "{}", () => "{}", () => "{}", string.Empty, string.Empty, string.Empty,
				null, null, Elastic.Mapping.EntityTarget.Index
			)
			{
				GetTimestamp = d => Shift(holder.Timestamp?.Invoke((TEcsDocument)d) ?? ((EcsDocument)d).Timestamp ?? DateTimeOffset.UtcNow, holder.IndexOffset),
				// the id is read per document: a document without one is written with create
				GetId = d => holder.Id?.Invoke((TEcsDocument)d)
			};
			return new IngestStrategy<TEcsDocument>(
				EcsBootstrap.Versioned(unversioned),
				wildcard,
				EcsBootstrap.Plan(unversioned, () => holder.IlmPolicy, dataStream: false),
				IngestTarget.Index<TEcsDocument>(holder.Context, indexFormat, IngestChannelDefaults.BulkPathAndQuery),
				new NoAliasStrategy()
			);
		}

		private static DateTimeOffset Shift(DateTimeOffset timestamp, TimeSpan? offset) =>
			offset is { } o ? timestamp.ToOffset(o) : timestamp.ToLocalTime();

		private sealed class Holder
		{
			public ElasticsearchTypeContext Context { get; set; } = null!;
			public string? IlmPolicy { get; set; }
			public TimeSpan? IndexOffset { get; set; }
			public Func<TEcsDocument, string?>? Id { get; set; }
			public Func<TEcsDocument, DateTimeOffset?>? Timestamp { get; set; }
		}
	}
}
