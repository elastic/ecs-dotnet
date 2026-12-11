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
		private IBufferedChannel<NLogEcsDocument>? _channel;
		// the configuration of the transport this target created, disposed when the target closes
		private IDisposable? _ownedConfiguration;
		private System.Threading.CancellationTokenSource _bootstrapCancellation = new();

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
		/// Control the operation header for each bulk operation. Default value is Auto.
		///
		/// <para> Can explicit specify Auto, Index or Create</para>
		/// </summary>
		public OperationMode IndexOperation { get; set; }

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
		/// Provide callbacks to further configure <see cref="DataStreamChannelOptions{TEvent}"/>
		/// </summary>
		public Action<ElasticsearchChannelOptionsBase<NLogEcsDocument>>? ConfigureChannel { get; set; }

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
			_ownedConfiguration = config;
			_bootstrapCancellation = new System.Threading.CancellationTokenSource();
			if (!string.IsNullOrEmpty(indexFormat))
				_channel = CreateIndexChannel(transport, indexFormat, indexOffset, IndexOperation);
			else
				_channel = CreateDataStreamChannel(transport);
		}

		private void SetupChannelOptions(ElasticsearchChannelOptionsBase<NLogEcsDocument> channelOptions)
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
			var channelOptions = new DataStreamChannelOptions<NLogEcsDocument>(transport)
			{
				DataStream = new DataStreamName(dataStreamType, dataStreamSet, dataStreamNamespace),
				SerializerContexts = [EcsJsonContext.Default, NLogEcsJsonContext.Default]
			};
			SetupChannelOptions(channelOptions);
			var channel = new EcsDataStreamChannel<NLogEcsDocument>(channelOptions, new[] { new InternalLoggerCallbackListener<NLogEcsDocument>() });
			// registering the templates is a request to Elasticsearch: it runs in the background, not on the thread that initializes the target
			var bootstrapMethod = BootstrapMethod;
			if (bootstrapMethod != BootstrapMethod.None)
				_ = System.Threading.Tasks.Task.Run(() => BootstrapAsync(channel, bootstrapMethod, ilmPolicy));
			return channel;
		}

		private async System.Threading.Tasks.Task BootstrapAsync(EcsDataStreamChannel<NLogEcsDocument> channel, BootstrapMethod method, string? ilmPolicy)
		{
			try
			{ await channel.BootstrapElasticsearchAsync(method, ilmPolicy, _bootstrapCancellation.Token).ConfigureAwait(false); }
			catch (OperationCanceledException) when (_bootstrapCancellation.IsCancellationRequested)
			{ }
			catch (Exception e)
			{
				Common.InternalLogger.Error(e, "ElasticSearch - Failed to bootstrap the templates");
			}
		}

		private EcsIndexChannel<NLogEcsDocument> CreateIndexChannel(DistributedTransport<ITransportConfiguration> transport, string indexFormat, TimeSpan? indexOffset, OperationMode indexOperation)
		{
			var indexChannelOptions = new IndexChannelOptions<NLogEcsDocument>(transport)
			{
				IndexFormat = indexFormat,
				IndexOffset = indexOffset,
				TimestampLookup = l => l.Timestamp,
				OperationMode = indexOperation,
				SerializerContexts = [EcsJsonContext.Default, NLogEcsJsonContext.Default]
			};

			if (_hasIndexEventId)
				indexChannelOptions.BulkOperationIdLookup = (logEvent) => (logEvent.Event?.Id)!;

			SetupChannelOptions(indexChannelOptions);
			return new EcsIndexChannel<NLogEcsDocument>(indexChannelOptions);
		}

		/// <inheritdoc />
		protected override void CloseTarget()
		{
			_bootstrapCancellation.Cancel();
			try
			{
				// the channel first: it can still be exporting through the transport
				_channel?.Dispose();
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
		// ReSharper enable UnassignedGetOnlyAutoProperty

		public InternalLoggerCallbackListener()
		{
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
