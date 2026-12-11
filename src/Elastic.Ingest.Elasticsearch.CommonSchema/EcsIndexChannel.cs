#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using Elastic.Channels.Diagnostics;
using Elastic.Ingest.Elasticsearch.Serialization;
using Elastic.CommonSchema;
using Elastic.CommonSchema.Serialization;
using Elastic.Ingest.Elasticsearch.CommonSchema.Steps;
using Elastic.Ingest.Elasticsearch.Strategies;
using Elastic.Mapping;
using Elastic.Transport;

namespace Elastic.Ingest.Elasticsearch.CommonSchema
{
	/// <summary>
	/// An channel implementation that allows you to push ECS data to Elasticsearch indices
	/// <para>Note for timeseries data <see cref="EcsDataStreamChannel{TEcsDocument}"/> ships with better defaults</para>
	/// </summary>
	public class EcsIndexChannel<TEcsDocument> : IngestChannel<TEcsDocument>
		where TEcsDocument : EcsDocument
	{
		/// <inheritdoc cref="EcsIndexChannel{TEcsDocument}"/>
		public EcsIndexChannel(IngestChannelOptions<TEcsDocument> options) : this(options, null) { }

		/// <inheritdoc cref="EcsIndexChannel{TEcsDocument}"/>
		public EcsIndexChannel(
			IngestChannelOptions<TEcsDocument> options,
			ICollection<IChannelCallbacks<TEcsDocument, BulkResponse>>? callbackListeners
		) : base(options, callbackListeners) { }

		/// <summary>
		/// Create the options of a channel that writes to the index <paramref name="indexFormat"/> formats from the timestamp of a document.
		/// </summary>
		/// <param name="transport">The transport the channel sends its bulk requests over</param>
		/// <param name="indexFormat">The index name, with the timestamp of the document as <c>{0}</c>: <c>logs-{0:yyyy.MM.dd}</c></param>
		/// <param name="indexOffset">The offset of the timestamp the index name is formatted from. Null is the local offset, use "00:00" for UTC.</param>
		/// <param name="id">
		/// A per document <c>_id</c>. A document with an id is written with an <c>index</c> operation, one without with <c>create</c>.
		/// </param>
		/// <param name="timestamp">A per document timestamp to format the index name from. The default is the <c>@timestamp</c> of the document.</param>
		/// <param name="ilmPolicy">Registers a component template that ensures the template is managed by this ilm policy</param>
		/// <param name="bootstrapMethod">
		/// Either None (the default: the templates are not registered), Silent (quiet exit), Failure (throw exceptions).
		/// The channel registers the templates before its first export.
		/// </param>
		public static IngestChannelOptions<TEcsDocument> CreateOptions(
			ITransport transport,
			string indexFormat,
			TimeSpan? indexOffset = null,
			Func<TEcsDocument, string?>? id = null,
			Func<TEcsDocument, DateTimeOffset?>? timestamp = null,
			string? ilmPolicy = null,
			BootstrapMethod bootstrapMethod = BootstrapMethod.None
		)
		{
			if (transport is null)
				throw new ArgumentNullException(nameof(transport));
			if (string.IsNullOrEmpty(indexFormat))
				throw new ArgumentNullException(nameof(indexFormat));

			// the name of the template: the format with a placeholder where the date goes, and its pattern with a wildcard
			var unversioned = string.Format(CultureInfo.InvariantCulture, indexFormat, "template");
			var wildcard = string.Format(CultureInfo.InvariantCulture, indexFormat, "*");

			var context = new ElasticsearchTypeContext(
				() => "{}", () => "{}", () => "{}", string.Empty, string.Empty, string.Empty,
				null, null, Elastic.Mapping.EntityTarget.Index
			)
			{
				GetTimestamp = d => Timestamp(timestamp?.Invoke((TEcsDocument)d) ?? ((EcsDocument)d).Timestamp ?? DateTimeOffset.UtcNow, indexOffset),
				GetId = id is null ? null : d => id((TEcsDocument)d)
			};
			var strategy = new IngestStrategy<TEcsDocument>(
				EcsBootstrap.Versioned(unversioned),
				wildcard,
				EcsBootstrap.Plan(unversioned, ilmPolicy, dataStream: false),
				IngestTarget.Index<TEcsDocument>(context, indexFormat, IngestChannelDefaults.BulkPathAndQuery),
				new NoAliasStrategy()
			);
			return new IngestChannelOptions<TEcsDocument>(transport, strategy)
			{
				BootstrapMethod = bootstrapMethod,
				SerializerContext = EcsJsonContext.Default
			};
		}

		private static DateTimeOffset Timestamp(DateTimeOffset timestamp, TimeSpan? offset) =>
			offset is { } o ? timestamp.ToOffset(o) : timestamp.ToLocalTime();
	}
}
