// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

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
		public EcsIndexChannel(EcsIndexChannelOptions<TEcsDocument> options) : this(options, null) { }

		/// <inheritdoc cref="EcsIndexChannel{TEcsDocument}"/>
		public EcsIndexChannel(
			EcsIndexChannelOptions<TEcsDocument> options,
			ICollection<IChannelCallbacks<TEcsDocument, BulkResponse>>? callbackListeners
		) : base(options, callbackListeners) { }
	}
}
