// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using System.Collections.Generic;
using Elastic.Channels.Diagnostics;
using Elastic.Ingest.Elasticsearch.Bulk;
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
		public EcsDataStreamChannel(EcsDataStreamChannelOptions<TEcsDocument> options) : this(options, null) { }

		/// <inheritdoc cref="EcsDataStreamChannel{TEcsDocument}"/>
		public EcsDataStreamChannel(
			EcsDataStreamChannelOptions<TEcsDocument> options,
			ICollection<IChannelCallbacks<TEcsDocument, BulkResponse>>? callbackListeners
		) : base(options, callbackListeners) => _options = options;

		private readonly EcsDataStreamChannelOptions<TEcsDocument> _options;

		/// <inheritdoc />
		protected override string BulkPathAndQuery =>
			_options?.DataStreamDecider is null ? base.BulkPathAndQuery : IngestChannelDefaults.BulkPathAndQuery;

		/// <inheritdoc />
		protected override BulkAction CreateBulkOperationHeader(TEcsDocument document)
		{
			if (_options.DataStreamDecider is not { } decider)
				return base.CreateBulkOperationHeader(document);
			// the request goes to _bulk: a document that is not decided names the data stream of the options
			var action = BulkAction.Create(null, (decider(document) ?? _options.DataStream).ToString());
			return _options.RequireDataStream ? action.WithRequireDataStream() : action;
		}
	}
}
