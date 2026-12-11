// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization.Metadata;
using Elastic.Channels;
using Elastic.Channels.Buffers;
using Elastic.Channels.Diagnostics;
using Elastic.CommonSchema.NLog;
using Elastic.CommonSchema.Serialization;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Ingest.Elasticsearch.Indices;
using Elastic.Ingest.Elasticsearch.Serialization;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using NLog.Layouts;
using static Elastic.CommonSchema.NLog.EcsLayout;

namespace NLog.Targets
{
	/// <summary>
	/// NLog target for writing logs directly to Elasticsearch or Elastic Cloud
	/// </summary>
	[Target("Elasticsearch")]
	public class ElasticsearchTarget : TargetWithLayout
	{
		/// <inheritdoc />
		public override Layout Layout { get => _layout; set => _layout = value as EcsLayout ?? _layout; }
		private EcsLayout _layout = new EcsLayout();
		private IngestChannel<NLogEcsDocument>? _channel;
		// the configuration of the transport this target created, disposed when the target closes
		private IDisposable? _ownedConfiguration;

		/// <summary>
		/// Gets or sets the connection pool type. Default for multiple nodes is <c>Sniffing</c>; other supported values are
		/// <c>Static</c>, <c>Sticky</c>, or force to <c>SingleNode</c>.
		/// </summary>
		public ElasticPoolType NodePoolType { get; set; }

		/// <summary>
		/// Gets or sets the URIs of the Elasticsearch nodes in the connection pool. If not specified the default single node
		/// "http://localhost:9200" is used.
		/// </summary>
		public Layout? NodeUris { get; set; }

		/// <summary>
		/// Allows the target datastream to be bootstrapped. The default is no bootstrapping
		/// since we assume the configured user might not have management privileges
		/// </summary>
		public BootstrapMethod BootstrapMethod { get; set; }

		/// <summary> Generic type describing the data</summary>
		public Layout? DataStreamType { get; set; } = "logs";
		/// <summary> Describes the data ingested and its structure</summary>
		public Layout? DataStreamSet { get; set; } = "dotnet";
		/// <summary> User-configurable arbitrary grouping</summary>
		public Layout? DataStreamNamespace { get; set; } = "default";

		/// <inheritdoc cref="ITransportConfiguration.CertificateFingerprint"/>
		public Layout? CertificateFingerprint { get; set; }

		/// <summary>
		/// Gets or sets the format string for the Elastic search index. The current <c>DateTimeOffset</c> is passed as parameter 0.
		///
		/// <para> Example: "dotnet-{0:yyyy.MM.dd}"</para>
		/// <para> If no {0} parameter is defined the index name is effectively fixed</para>
		/// </summary>
		public Layout? IndexFormat { get; set; }

		/// <summary>
		/// Gets or sets the offset to use for the index <c>DateTimeOffset</c>. Default value is null, which uses the system local offset.
		/// Use "0" for UTC.
		/// </summary>
		public Layout? IndexOffsetHours { get; set; }

		/// <summary>
		/// No longer used. Elastic.Ingest.Elasticsearch 1.0 chooses the operation of each document: a document with an
		/// <see cref="IndexEventId"/> is written with an <c>index</c> operation, one without with <c>create</c>.
		/// </summary>
		[Obsolete("Elastic.Ingest.Elasticsearch 1.0 chooses the bulk operation: index for a document with an IndexEventId, create for one without.")]
		public string? IndexOperation { get; set; }

		/// <summary>
		/// Gets or sets the optional override of the per document `_id`.
		/// </summary>
		public Layout? IndexEventId
		{
			get => _layout.EventId;
			set
			{
				_layout.EventId = value;
				_hasIndexEventId = value is not null;
			}
		}
		private bool _hasIndexEventId;

		/// <summary>
		/// The maximum number of in flight instances that can be queued in memory. If this threshold is reached, events will be dropped
		/// <para>Defaults to <c>100_000</c></para>
		/// </summary>
		public int InboundBufferMaxSize { get; set; }

		/// <summary>
		/// The maximum size to export to <see cref="BufferedChannelBase{TChannelOptions,TEvent,TResponse}.ExportAsync"/> at once.
		/// <para>Defaults to <c>1_000</c></para>
		/// </summary>
		public int OutboundBufferMaxSize { get; set; }

		/// <summary>
		/// The maximum lifetime of a buffer to export to <see cref="BufferedChannelBase{TChannelOptions,TEvent,TResponse}.ExportAsync"/>.
		/// If a buffer is older then the configured <see cref="OutboundBufferMaxLifetimeSeconds"/> it will be flushed to
		/// <see cref="BufferedChannelBase{TChannelOptions,TEvent,TResponse}.ExportAsync"/> regardless of it's current size
		/// <para>Defaults to <c>5 seconds</c></para>
		/// </summary>
		public int OutboundBufferMaxLifetimeSeconds { get; set; }

		/// <summary>
		/// The maximum number of consumers allowed to poll for new events on the channel.
		/// <para>Defaults to <c>1</c>, increase to introduce concurrency.</para>
		/// </summary>
		public int ExportMaxConcurrency { get; set; }

		/// <summary>
		/// The times to retry an export if <see cref="BufferedChannelBase{TChannelOptions,TEvent,TResponse}.RetryBuffer"/> yields items to retry.
		/// <para>Whether or not items are selected for retrying depends on the actual channel implementation</para>
		/// <para>Defaults to <c>3</c>, when <see cref="BufferedChannelBase{TChannelOptions,TEvent,TResponse}.RetryBuffer"/> yields any items</para>
		/// </summary>
		public int ExportMaxRetries { get; set; } = -1;

		/// <summary>
		/// Turns on settings that aid in debugging like DisableDirectStreaming() and PrettyJson()
		/// so that the original request and response JSON can be inspected. It also always asks the server for the full stack trace on errors
		/// </summary>
		public bool EnableDebugMode { get; set; }

		/// <summary>
		/// The ILM Policy to apply, see the following for more details:
		/// <para>https://www.elastic.co/guide/en/elasticsearch/reference/current/index-lifecycle-management.html</para>
		/// Defaults to `logs` which is shipped by default with Elasticsearch
		/// </summary>
		public Layout? IlmPolicy { get; set; }

		/// <summary>
		/// Gets or sets the cloud ID, where connection pool type is Cloud.
		/// </summary>
		public Layout? CloudId
		{
			get => _cloudId;
			set
			{
				_cloudId = value;
				if (NodePoolType == ElasticPoolType.Unknown && value != null)
					NodePoolType = ElasticPoolType.Cloud;
			}
		}
		private Layout? _cloudId;

		/// <summary>
		/// Gets or sets the API Key, where connection pool type is Cloud, and authenticating via API Key.
		/// </summary>
		public Layout? ApiKey { get; set; }

		/// <summary>
		/// Gets or sets the password, where connection pool type is Cloud, and authenticating via username/password.
		/// </summary>
		public Layout? Password { get; set; }

		/// <summary>
		/// Gets or sets the username, where connection pool type is Cloud, and authenticating via username/password.
		/// </summary>
		public Layout? Username { get; set; }

		/// <summary>
		/// If your connection has to go through proxy, use this method to specify the proxy url
		/// </summary>
		public Layout? ProxyUrl { get; set; }

		/// <summary>
		/// If your connection has to go through proxy, use this method to specify the proxy-login username
		/// </summary>
		public Layout? ProxyUsername { get; set; }

		/// <summary>
		/// If your connection has to go through proxy, use this method to specify the proxy-login password
		/// </summary>
		public Layout? ProxyPassword { get; set; }

		/// <summary>
		/// Provide callbacks to further configure <see cref="IngestChannelOptionsBase{TEvent}"/>
		/// </summary>
		public Action<IngestChannelOptionsBase<NLogEcsDocument>>? ConfigureChannel { get; set; }

		/// <summary> Provide a <see cref="IRequestInvoker"/> to the <see cref="ITransport{TConfiguration}"/> this target uses</summary>
		public IRequestInvoker? RequestInvoker { get; set; }

		/// <inheritdoc cref="IChannelDiagnosticsListener"/>
		public IChannelDiagnosticsListener? DiagnosticsListener => _channel?.DiagnosticsListener;

		/// <inheritdoc />
		protected override void InitializeTarget()
		{
			var indexFormat = IndexFormat?.Render(LogEventInfo.CreateNullEvent()) ?? string.Empty;
			var indexOffsetHours = IndexOffsetHours?.Render(LogEventInfo.CreateNullEvent()) ?? string.Empty;
			var indexOffset = string.IsNullOrEmpty(indexOffsetHours) ? default(TimeSpan?) : TimeSpan.FromHours(int.Parse(indexOffsetHours));

			TransportConfigurationDescriptor config;
			try
			{
				config = CreateTransportSettings().CreateConfiguration();
			}
			catch (InvalidOperationException e)
			{
				throw new NLogConfigurationException($"ElasticSearch {e.Message}", e);
			}

			var transport = new DistributedTransport<ITransportConfiguration>(config);
			try
			{
				_channel = !string.IsNullOrEmpty(indexFormat)
					? CreateIndexChannel(transport, indexFormat, indexOffset)
					: CreateDataStreamChannel(transport);
			}
			catch
			{
				// a target that cannot be initialized is not closed: nobody else disposes what this attempt created
				((IDisposable)config).Dispose();
				throw;
			}
			_ownedConfiguration = config;
		}

		private void SetupChannelOptions(IngestChannelOptionsBase<NLogEcsDocument> channelOptions)
		{
			if (InboundBufferMaxSize > 0)
				channelOptions.BufferOptions.InboundBufferMaxSize = InboundBufferMaxSize;
			if (OutboundBufferMaxSize > 0)
				channelOptions.BufferOptions.OutboundBufferMaxSize = OutboundBufferMaxSize;
			if (OutboundBufferMaxLifetimeSeconds > 0)
				channelOptions.BufferOptions.OutboundBufferMaxLifetime = TimeSpan.FromSeconds(OutboundBufferMaxLifetimeSeconds);
			if (ExportMaxConcurrency > 0)
				channelOptions.BufferOptions.ExportMaxConcurrency = ExportMaxConcurrency;
			if (ExportMaxRetries >= 0)
				channelOptions.BufferOptions.ExportMaxRetries = ExportMaxRetries;
			ConfigureChannel?.Invoke(channelOptions);
		}

		private EcsDataStreamChannel<NLogEcsDocument> CreateDataStreamChannel(DistributedTransport<ITransportConfiguration> transport)
		{
			var ilmPolicy = IlmPolicy?.Render(LogEventInfo.CreateNullEvent());
			var dataStreamType = DataStreamType?.Render(LogEventInfo.CreateNullEvent()) ?? string.Empty;
			var dataStreamSet = DataStreamSet?.Render(LogEventInfo.CreateNullEvent()) ?? string.Empty;
			var dataStreamNamespace = DataStreamNamespace?.Render(LogEventInfo.CreateNullEvent()) ?? string.Empty;
			var channelOptions = new EcsDataStreamChannelOptions<NLogEcsDocument>(
				transport,
				new DataStreamName(dataStreamType, dataStreamSet, dataStreamNamespace))
			{
				IlmPolicy = ilmPolicy,
				BootstrapMethod = BootstrapMethod,
				SerializerContexts = [EcsJsonContext.Default, NLogEcsJsonContext.Default]
			};
			SetupChannelOptions(channelOptions);
			// the channel registers the templates, when asked to, before its first export: initializing the target does not wait for Elasticsearch
			return new EcsDataStreamChannel<NLogEcsDocument>(channelOptions, new[] { new InternalLoggerCallbackListener<NLogEcsDocument>() });
		}

		private EcsIndexChannel<NLogEcsDocument> CreateIndexChannel(DistributedTransport<ITransportConfiguration> transport, string indexFormat, TimeSpan? indexOffset)
		{
#pragma warning disable CS0618 // IndexOperation is kept so that an existing configuration still loads
			if (!string.IsNullOrEmpty(IndexOperation))
				Common.InternalLogger.Warn("ElasticSearch - IndexOperation is no longer used: a document with an IndexEventId is written with an index operation, one without with create");
#pragma warning restore CS0618

			var indexChannelOptions = new EcsIndexChannelOptions<NLogEcsDocument>(transport, indexFormat)
			{
				IndexOffset = indexOffset,
				Id = _hasIndexEventId ? logEvent => logEvent.Event?.Id : null,
				SerializerContexts = [EcsJsonContext.Default, NLogEcsJsonContext.Default]
			};
			SetupChannelOptions(indexChannelOptions);
			return new EcsIndexChannel<NLogEcsDocument>(indexChannelOptions);
		}

		/// <inheritdoc />
		protected override void CloseTarget()
		{
			try
			{
				// the channel first: it can still be exporting through the transport
				if (_channel != null)
				{
					// disposing a channel is not a flush: wait, bounded, for what was accepted to be exported (bootstrap included)
					try
					{ _channel.WaitForDrainAsync().AsTask().GetAwaiter().GetResult(); }
					catch (Exception e) when (e is not OutOfMemoryException)
					{ Common.InternalLogger.Error(e, "ElasticSearch - Failed to wait for the events to be exported"); }
					_channel.Dispose();
				}
			}
			finally
			{
				_ownedConfiguration?.Dispose();
				_ownedConfiguration = null;
			}
			base.CloseTarget();
		}

		/// <inheritdoc />
		protected override void Write(Common.AsyncLogEventInfo logEvent)
		{
			try
			{
				var ecsDoc = _layout.RenderEcsDocument(logEvent.LogEvent);
				if (_channel?.TryWrite(ecsDoc) == true)
					logEvent.Continuation(null);
				else
				{
					Common.InternalLogger.Error("ElasticSearch - Failed writing to Elastic channel (Buffer full)");
					logEvent.Continuation(new System.Threading.Tasks.TaskCanceledException("Failed writing to Elastic channel (Buffer full)"));
				}
			}
			catch (Exception ex)
			{
				logEvent.Continuation(ex);
				throw;
			}
		}

		private ElasticTransportSettings CreateTransportSettings()
		{
			string Render(Layout? layout) => layout?.Render(LogEventInfo.CreateNullEvent()) ?? string.Empty;

			var nodeUris = Render(NodeUris).Split(new[] { ',' }).Select(uri => uri.Trim()).Where(uri => !string.IsNullOrEmpty(uri)).Select(uri => new Uri(uri)).ToArray();
			var proxyUrl = Render(ProxyUrl);
			return new ElasticTransportSettings
			{
				Nodes = nodeUris,
				NodePool = NodePoolType switch
				{
					ElasticPoolType.Unknown => ElasticNodePoolKind.Auto,
					ElasticPoolType.SingleNode => ElasticNodePoolKind.Single,
					ElasticPoolType.Sniffing => ElasticNodePoolKind.Sniffing,
					ElasticPoolType.Static => ElasticNodePoolKind.Static,
					ElasticPoolType.Sticky => ElasticNodePoolKind.Sticky,
					ElasticPoolType.StickySniffing => ElasticNodePoolKind.StickySniffing,
					ElasticPoolType.Cloud => ElasticNodePoolKind.Cloud,
					_ => throw new NLogConfigurationException($"Unrecognised ElasticSearch connection pool type '{NodePoolType}' specified in the configuration.")
				},
				CloudId = Render(CloudId),
				ApiKey = Render(ApiKey),
				Username = Render(Username),
				Password = Render(Password),
				RequestInvoker = RequestInvoker,
				OnNodeStateChanged = change => Common.InternalLogger.Warn("ElasticSearch - {0}", ElasticTransportSettings.Describe(change)),
				EnableDebugMode = EnableDebugMode,
				Proxy = string.IsNullOrEmpty(proxyUrl) ? null : new Uri(proxyUrl),
				ProxyUsername = Render(ProxyUsername),
				ProxyPassword = Render(ProxyPassword),
				CertificateFingerprint = Render(CertificateFingerprint)
			};
		}
	}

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
