// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Collections.Generic;
using Elastic.Channels.Buffers;
using Elastic.Channels.Diagnostics;
using Elastic.CommonSchema.NLog;
using Elastic.Ingest.Elasticsearch.Serialization;
using Elastic.Transport.Products.Elasticsearch;

namespace NLog.Targets
{
	internal class InternalLoggerCallbackListener<TNLogEcsDocument> : IChannelCallbacks<TNLogEcsDocument, BulkResponse> where TNLogEcsDocument : NLogEcsDocument, new()
	{
		public Action<Exception>? ExportExceptionCallback { get; }
		public Action<BulkResponse, IWriteTrackingBuffer>? ExportResponseCallback { get; }
		public Action? PublishToInboundChannelFailureCallback { get; }
		public Action? PublishToOutboundChannelFailureCallback { get; }

		// ReSharper disable UnassignedGetOnlyAutoProperty
		public Action<int, int>? ExportItemsAttemptCallback { get; }
		public Action<IReadOnlyCollection<TNLogEcsDocument>>? ExportMaxRetriesCallback { get; }
		public Action<IReadOnlyCollection<TNLogEcsDocument>>? ExportRetryCallback { get; }
		public Action? PublishToInboundChannelCallback { get; }
		public Action? PublishToOutboundChannelCallback { get; }
		public Action? OutboundChannelStartedCallback { get; }
		public Action? OutboundChannelExitedCallback { get; }
		public Action? InboundChannelStartedCallback { get; }
		public Action? ExportBufferCallback { get; }
		public Action<int>? ExportRetryableCountCallback { get; }
		public Action<TNLogEcsDocument, long>? ItemExceedsBytesBudgetCallback { get; }
		public Action<long>? ItemsAbandonedCallback { get; }
		// ReSharper enable UnassignedGetOnlyAutoProperty

		public InternalLoggerCallbackListener()
		{
			ItemExceedsBytesBudgetCallback = (_, bytes) =>
				Common.InternalLogger.Error("ElasticSearch - An event of {0} bytes is larger than the size budget of a bulk request and is dropped", bytes);
			ItemsAbandonedCallback = count =>
				Common.InternalLogger.Error("ElasticSearch - {0} events were abandoned: the target was closed before they were exported", count);
			ExportExceptionCallback = ex =>
			{
				Common.InternalLogger.Error(ex, "ElasticSearch - Export Exception");
			};
			PublishToInboundChannelFailureCallback = () =>
			{
				Common.InternalLogger.Error("ElasticSearch - Inbound Channel Failure (Buffer full)");
			};
			PublishToOutboundChannelFailureCallback = () =>
			{
				Common.InternalLogger.Error("ElasticSearch - Outbound Channel Failure (Flush failed)");
			};
			ExportResponseCallback = (response, _) =>
			{
				if (response is null)
					return;

				if (response.TryGetElasticsearchServerError(out var error))
					Common.InternalLogger.Error("ElasticSearch - Export Response Server Error - {0}", error);

				if (response.Items?.Count > 0)
				{
					foreach (var itemResult in response.Items)
					{
						if (itemResult?.Status >= 300)
							Common.InternalLogger.Error("ElasticSearch - Export Item failed to {0} document status {1} - {2}", itemResult.Action, itemResult.Status, itemResult.Error);
					}
				}
			};
		}
	}
}
