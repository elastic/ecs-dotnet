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
			: this(transport, indexFormat, false, new Holder()) { }

		/// <param name="transport">The transport the channel sends its bulk requests over</param>
		/// <param name="indexName">
		/// The name of the index, or of the alias when <paramref name="isWriteAlias"/> is set. With an alias this is the name as is, and a format with a placeholder is refused.
		/// Otherwise it is the format of <see cref="EcsIndexChannelOptions{TEcsDocument}(ITransport, string)"/>
		/// </param>
		/// <param name="isWriteAlias">
		/// The name is the write alias of the indices: the channel writes to it as it is and Elasticsearch decides, with rollover, which index the documents go to.
		/// The alias and its first index (<c>&lt;name&gt;-000001</c>, with the alias as <c>is_write_index</c>) have to exist: the channel does not create them.
		/// What a bootstrap registers is a template over <c>&lt;name&gt;-*</c>, and with an <see cref="IlmPolicy"/> it sets <c>index.lifecycle.rollover_alias</c> in it.
		/// </param>
		public EcsIndexChannelOptions(ITransport transport, string indexName, bool isWriteAlias)
			: this(transport, indexName, isWriteAlias, new Holder()) { }

		private EcsIndexChannelOptions(ITransport transport, string indexFormat, bool isWriteAlias, Holder holder)
			: base(transport, CreateStrategy(transport, indexFormat, isWriteAlias, holder), holder.Context)
		{
			_holder = holder;
			IsWriteAlias = isWriteAlias;
			SerializerContext = EcsJsonContext.Default;
			// the templates are not registered unless asked for
			BootstrapMethod = BootstrapMethod.None;
		}

		/// <summary> Whether the name is the write alias of the indices, see <see cref="EcsIndexChannelOptions{TEcsDocument}(ITransport, string, bool)"/> </summary>
		public bool IsWriteAlias { get; }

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

		private static IngestStrategy<TEcsDocument> CreateStrategy(ITransport transport, string indexFormat, bool isWriteAlias, Holder holder)
		{
			if (transport is null)
				throw new ArgumentNullException(nameof(transport));
			if (string.IsNullOrEmpty(indexFormat))
				throw new ArgumentNullException(nameof(indexFormat));

			if (isWriteAlias && indexFormat.IndexOf('{') >= 0)
				throw new ArgumentException($"A write alias is a name as it is, not a format with a placeholder: '{indexFormat}'", nameof(indexFormat));

			// the name of the template: the format with a placeholder where the date goes, and its pattern with a wildcard.
			// The backing indices of an alias are named after it: <alias>-000001
			var unversioned = isWriteAlias ? indexFormat : string.Format(CultureInfo.InvariantCulture, indexFormat, "template");
			var wildcard = isWriteAlias ? indexFormat + "-*" : string.Format(CultureInfo.InvariantCulture, indexFormat, "*");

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
				EcsBootstrap.Plan(unversioned, () => holder.IlmPolicy, dataStream: false, rolloverAlias: isWriteAlias ? indexFormat : null),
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
