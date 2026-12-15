// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System.Collections.Generic;
using Elastic.Channels.Diagnostics;
using Elastic.CommonSchema;
using Elastic.Ingest.Elasticsearch.Serialization;

namespace Elastic.Ingest.Elasticsearch.CommonSchema
{
	/// <summary>
	/// A channel that pushes ECS data to the Elasticsearch wired streams: <c>logs.ecs</c>, <c>logs.otel</c> or <c>logs</c>.
	/// <para>Wired streams are in preview, see <see cref="EcsWiredStreamChannelOptions{TEcsDocument}"/>.</para>
	/// </summary>
	public class EcsWiredStreamChannel<TEcsDocument> : IngestChannel<TEcsDocument>
		where TEcsDocument : EcsDocument
	{
		/// <inheritdoc cref="EcsWiredStreamChannel{TEcsDocument}"/>
		public EcsWiredStreamChannel(EcsWiredStreamChannelOptions<TEcsDocument> options) : this(options, null) { }

		/// <inheritdoc cref="EcsWiredStreamChannel{TEcsDocument}"/>
		public EcsWiredStreamChannel(
			EcsWiredStreamChannelOptions<TEcsDocument> options,
			ICollection<IChannelCallbacks<TEcsDocument, BulkResponse>>? callbackListeners
		) : base(options, callbackListeners) { }
	}
}
