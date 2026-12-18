// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Collections.Generic;
using System.Linq;
using Elastic.Channels;
using Elastic.Channels.Buffers;
using Elastic.Channels.Diagnostics;
using Elastic.CommonSchema;
using Elastic.CommonSchema.Serialization;
using Elastic.CommonSchema.Serilog;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Ingest.Elasticsearch.Serialization;
using Elastic.Mapping;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using Serilog.Core;
using Serilog.Debugging;
using Serilog.Events;

namespace Elastic.Serilog.Sinks
{

	/// <summary>
	/// A read only view of the options provided to <see cref="ElasticsearchSink"/>
	/// </summary>
	public interface IElasticsearchSinkOptions
	{
		/// <inheritdoc cref="BootstrapMethod"/>
		BootstrapMethod BootstrapMethod { get; }

		/// <inheritdoc cref="IEcsTextFormatterConfiguration"/>
		IEcsTextFormatterConfiguration EcsTextFormatterConfiguration { get; }

		/// <inheritdoc cref="DataStreamName"/>
		DataStreamName DataStream { get; }

		/// <summary>
		/// The ILM Policy to apply, see the following for more details:
		/// <para>https://www.elastic.co/guide/en/elasticsearch/reference/current/index-lifecycle-management.html</para>
		/// Defaults to <c>null</c>: the bootstrap then sets no ILM policy in the template
		/// </summary>
		string? IlmPolicy { get; }

	}

	/// <summary>
	/// Provides configuration options to <see cref="ElasticsearchSink"/> to control how and where data gets written
	/// </summary>
	public class ElasticsearchSinkOptions : ElasticsearchSinkOptions<LogEventEcsDocument>
	{
		/// <inheritdoc cref="ElasticsearchSinkOptions"/>
		public ElasticsearchSinkOptions() { }

		/// <inheritdoc cref="ElasticsearchSinkOptions"/>
		public ElasticsearchSinkOptions(ITransport transport) : base(transport) { }

		internal ElasticsearchSinkOptions(ITransport transport, IDisposable ownedConfiguration) : base(transport, ownedConfiguration) { }
	}

	/// <inheritdoc cref="ElasticsearchSinkOptions{TEcsDocument}"/>
	public class ElasticsearchSinkOptions<TEcsDocument>
		: IElasticsearchSinkOptions
		where TEcsDocument : LogEventEcsDocument, new()
	{
		/// <inheritdoc cref="ElasticsearchSinkOptions"/>
		public ElasticsearchSinkOptions() : this(TransportHelper.Default()) { }

		/// <inheritdoc cref="ElasticsearchSinkOptions"/>
		/// <remarks>The <paramref name="transport"/> belongs to the caller: the sink does not dispose it</remarks>
		public ElasticsearchSinkOptions(ITransport transport) => Transport = transport;

		private ElasticsearchSinkOptions(TransportConfiguration configuration)
			: this(new DistributedTransport(configuration), configuration) { }

		internal ElasticsearchSinkOptions(ITransport transport, IDisposable ownedConfiguration)
		{
			Transport = transport;
			OwnedConfiguration = ownedConfiguration;
		}

		/// <summary> The configuration of a transport created for these options. The sink disposes it, a supplied transport it does not </summary>
		internal IDisposable? OwnedConfiguration { get; }

		/// <inheritdoc cref="ITransport{TConfiguration}"/>
		internal ITransport Transport { get; }

		IEcsTextFormatterConfiguration IElasticsearchSinkOptions.EcsTextFormatterConfiguration => TextFormatting;

		/// <inheritdoc cref="EcsTextFormatterConfiguration{TEcsDocument}"/>
		public EcsTextFormatterConfiguration<TEcsDocument> TextFormatting { get; set; } = new();

		/// <inheritdoc cref="DataStreamName"/>
		public DataStreamName DataStream { get; set; } = new("logs", "dotnet");

		/// <summary>
		/// Decides the data stream of each event, <c>logs-app-warning</c> for the level of the event for instance, in place of <see cref="DataStream"/>. Return
		/// <c>null</c> for <see cref="DataStream"/>. It applies when the sink writes to data streams: not with <see cref="WiredStream"/> or <see cref="IndexFormat"/>.
		/// <para>
		/// Only <see cref="DataStream"/> is bootstrapped (templates, ILM policy): the data streams the decider names need an index template that matches them.
		/// See <see cref="EcsDataStreamChannelOptions{TEcsDocument}.DataStreamDecider"/>.
		/// </para>
		/// </summary>
		public Func<LogEvent, DataStreamName?>? DataStreamDecider { get; set; }

		/// <summary>
		/// Write to an Elasticsearch wired stream, <c>logs.ecs</c> for <see cref="WiredStreamIngestEndpoint.LogsEcs"/>, instead of a data stream or an index. Wired streams are in preview:
		/// <c>logs.ecs</c> needs Elasticsearch 9.4 or serverless, and Elasticsearch manages the stream, so there is nothing to bootstrap and <see cref="BootstrapMethod"/>,
		/// <see cref="IlmPolicy"/>, <see cref="DataStream"/> and <see cref="IndexFormat"/> do not apply. See <see cref="EcsWiredStreamChannelOptions{TEcsDocument}"/>.
		/// </summary>
		public WiredStreamIngestEndpoint? WiredStream { get; set; }

		/// <summary>
		/// Write to an index (or an alias) instead of the <see cref="DataStream"/>: the name, or with a placeholder the format of the name, the timestamp of the event is
		/// <c>{0}</c> of: <c>logs-{0:yyyy.MM.dd}</c>. A name without a placeholder is one fixed index. When this is set, <see cref="DataStream"/> is not used.
		/// <para>Data streams are the better choice for logs, this is for the cases that need an index, or a rollover that Elasticsearch does.</para>
		/// </summary>
		public string? IndexFormat { get; set; }

		/// <summary>
		/// The offset of the timestamp the <see cref="IndexFormat"/> is formatted from. Null is the local offset, use <c>TimeSpan.Zero</c> for UTC.
		/// </summary>
		public TimeSpan? IndexOffset { get; set; }

		/// <summary>
		/// <see cref="IndexFormat"/> is the write alias of the indices, a name as it is: documents are written to the alias and Elasticsearch rolls the index over.
		/// The alias and its first index (<c>&lt;alias&gt;-000001</c> with <c>is_write_index</c>) have to exist, the sink does not create them.
		/// </summary>
		public bool IndexIsWriteAlias { get; set; }

		/// <summary>
		/// Allows you to configure the <see cref="EcsDataStreamChannel{TEcsDocument}"/> (or <see cref="EcsIndexChannel{TEcsDocument}"/>, with <see cref="IndexFormat"/>) used by the sink to send data to Elasticsearch
		/// </summary>
		public Action<IngestChannelOptions<TEcsDocument>>? ConfigureChannel { get; set; }

		/// <summary>
		/// Allows programmatic access to active channel diagnostics listener when its created.
		/// </summary>
		public Action<IChannelDiagnosticsListener>? ChannelDiagnosticsCallback { get; set; }

		/// <summary>
		/// A durable disk spool: a batch is written to <see cref="SpoolSettings.Directory"/> before it is sent, and sent again after a crash or an Elasticsearch outage
		/// that outlasts the retries, instead of being lost. Off until a directory is set. It delivers at least once, so a crash can send some events twice.
		/// One directory belongs to one sink. A <see cref="BufferOptions.Spool"/> that <see cref="ConfigureChannel"/> sets wins.
		/// </summary>
		public SpoolSettings? Spool { get; set; }

		/// <inheritdoc cref="BootstrapMethod"/>
		public BootstrapMethod BootstrapMethod { get; set; }

		/// <inheritdoc cref="IElasticsearchSinkOptions.IlmPolicy"/>
		public string? IlmPolicy { get; set; }

		/// <summary>
		/// Provide an explicit minimum <see cref="LogEventLevel"/> for the Elasticsearch sink.
		/// <para>This allows you to separately configure the sink to filter out messages.</para>
		/// <para>E.g: Configure default logging at <see cref="LogEventLevel.Verbose"/> but only write <see cref="LogEventLevel.Error"/>
		/// to Elasticsearch</para>
		/// </summary>
		public LogEventLevel? MinimumLevel { get; set; }

		/// <summary>
		/// A switch allowing the pass-through minimum level to be changed at runtime.
		/// <para>Takes precedence over <see cref="MinimumLevel"/> if both are configured</para>
		/// </summary>
		public LoggingLevelSwitch? LevelSwitch { get; set; }

	}

	/// <summary>
	/// This sink allows you to write serilog logs directly to Elasticsearch or Elastic Cloud
	/// </summary>
	public class ElasticsearchSink : ElasticsearchSink<LogEventEcsDocument>
	{
		/// <inheritdoc cref="ElasticsearchSink"/>>
		public ElasticsearchSink(ElasticsearchSinkOptions options) : base(options) { }
	}

	/// <inheritdoc cref="ElasticsearchSink"/>>
	public class ElasticsearchSink<TEcsDocument> : ILogEventSink, IDisposable, ISetLoggingFailureListener
		where TEcsDocument : LogEventEcsDocument, new()
	{
		private static readonly Agent SinkAgent = EcsDocument.CreateAgent(typeof(ElasticsearchSink));

		private readonly EcsTextFormatterConfiguration<TEcsDocument> _formatterConfiguration;
		private readonly IngestChannel<TEcsDocument> _channel;
		private readonly IDisposable? _ownedConfiguration;
		private readonly TimeSpan? _drainWait;
		private ILoggingFailureListener _failureListener = SelfLog.FailureListener;

		/// <inheritdoc cref="IElasticsearchSinkOptions"/>
		public IElasticsearchSinkOptions Options { get; }

		/// <inheritdoc cref="ElasticsearchSink"/>>
		public ElasticsearchSink(ElasticsearchSinkOptions<TEcsDocument> options)
		{
			Options = options;
			_ownedConfiguration = options.OwnedConfiguration;
			_drainWait = options.Spool?.DrainWait;
			_formatterConfiguration = options.TextFormatting;
			var listeners = new[] { new SelfLogCallbackListener<TEcsDocument>(options) };
			// the channel registers the templates, when asked to, before its first export: nothing here waits for Elasticsearch
			if (options.WiredStream is { } wiredStream)
			{
				var wiredOptions = new EcsWiredStreamChannelOptions<TEcsDocument>(options.Transport, wiredStream)
				{
					ExportMaxRetriesCallback = EmitExportFailures
				};
				options.ConfigureChannel?.Invoke(wiredOptions);
				options.Spool?.Apply(wiredOptions.BufferOptions);
				_channel = new EcsWiredStreamChannel<TEcsDocument>(wiredOptions, listeners);
			}
			else if (!string.IsNullOrEmpty(options.IndexFormat))
			{
				var indexOptions = new EcsIndexChannelOptions<TEcsDocument>(options.Transport, options.IndexFormat!, options.IndexIsWriteAlias)
				{
					IndexOffset = options.IndexOffset,
					IlmPolicy = options.IlmPolicy,
					BootstrapMethod = options.BootstrapMethod,
					ExportMaxRetriesCallback = EmitExportFailures
				};
				options.ConfigureChannel?.Invoke(indexOptions);
				options.Spool?.Apply(indexOptions.BufferOptions);
				_channel = new EcsIndexChannel<TEcsDocument>(indexOptions, listeners);
			}
			else
			{
				var channelOptions = new EcsDataStreamChannelOptions<TEcsDocument>(options.Transport, options.DataStream)
				{
					IlmPolicy = options.IlmPolicy,
					BootstrapMethod = options.BootstrapMethod,
					ExportMaxRetriesCallback = EmitExportFailures
				};
				if (options.DataStreamDecider is { } decider)
					channelOptions.DataStreamDecider = document => decider(document.LogEvent);
				options.ConfigureChannel?.Invoke(channelOptions);
				options.Spool?.Apply(channelOptions.BufferOptions);
				_channel = new EcsDataStreamChannel<TEcsDocument>(channelOptions, listeners);
			}
			if (_channel.DiagnosticsListener != null)
				options.ChannelDiagnosticsCallback?.Invoke(_channel.DiagnosticsListener);
		}

		private void EmitExportFailures(IReadOnlyCollection<TEcsDocument> documents)
		{
			var logs = documents
				.Select(d => d.LogEvent)
				.ToArray();
			_failureListener.OnLoggingFailed(
				this,
				LoggingFailureKind.Permanent,
				"Failure to export events over to Elasticsearch.",
				logs,
				exception: null
			);
		}

		/// <inheritdoc cref="ILogEventSink.Emit"/>
		public void Emit(LogEvent logEvent)
		{
			var ecsDoc = LogEventConverter.ConvertToEcs(logEvent, _formatterConfiguration);
			// the sink is the agent that ships the event, unless the event says otherwise: a formatter that writes to a file leaves it to the agent that collects the file
			ecsDoc.Agent ??= SinkAgent;
			ecsDoc.LogEvent = logEvent;
			if (!_channel.TryWrite(ecsDoc))
			{
				_failureListener.OnLoggingFailed(
					this,
					LoggingFailureKind.Permanent,
					"Failure to push event over the channel.",
					[logEvent],
					exception: null
				);
			}
		}

		/// <summary> Disposes and flushed <see cref="EcsDataStreamChannel{TEcsDocument}"/> </summary>
		public void Dispose() => ChannelShutdown.DrainAndDispose(_channel, _ownedConfiguration, e => SelfLog.WriteLine("Failure to wait for the events to be exported: {0}", e), _drainWait);

		void ISetLoggingFailureListener.SetFailureListener(ILoggingFailureListener failureListener) =>
			_failureListener = failureListener ?? throw new ArgumentNullException(nameof(failureListener));
	}

	internal class SelfLogCallbackListener<TEcsDocument> : IChannelCallbacks<TEcsDocument, BulkResponse>
		where TEcsDocument : LogEventEcsDocument, new()
	{
		public Action<Exception>? ExportExceptionCallback { get; }
		public Action<BulkResponse, IWriteTrackingBuffer>? ExportResponseCallback { get; }

		// ReSharper disable UnassignedGetOnlyAutoProperty
		public Action<int, int>? ExportItemsAttemptCallback { get; }
		public Action<IReadOnlyCollection<TEcsDocument>>? ExportMaxRetriesCallback { get; }
		public Action<IReadOnlyCollection<TEcsDocument>>? ExportRetryCallback { get; }
		public Action? PublishToInboundChannelCallback { get; }
		public Action? PublishToInboundChannelFailureCallback { get; }
		public Action? PublishToOutboundChannelCallback { get; }
		public Action? OutboundChannelStartedCallback { get; }
		public Action? OutboundChannelExitedCallback { get; }
		public Action? InboundChannelStartedCallback { get; }
		public Action? PublishToOutboundChannelFailureCallback { get; }
		public Action? ExportBufferCallback { get; }
		public Action<int>? ExportRetryableCountCallback { get; }
		public Action<TEcsDocument, long>? ItemExceedsBytesBudgetCallback { get; }
		public Action<long>? ItemsAbandonedCallback { get; }
		// ReSharper enable UnassignedGetOnlyAutoProperty

		private static string Target(ElasticsearchSinkOptions<TEcsDocument> options) =>
			options.WiredStream is { } wired ? wired.ToBulkPathPrefix() : string.IsNullOrEmpty(options.IndexFormat) ? options.DataStream.ToString() : options.IndexFormat!;

		public SelfLogCallbackListener(ElasticsearchSinkOptions<TEcsDocument> options)
		{
			ItemExceedsBytesBudgetCallback = (_, bytes) =>
				SelfLog.WriteLine("An event of {0} bytes is larger than the size budget of a bulk request to {1} and is dropped", bytes, Target(options));
			ItemsAbandonedCallback = count =>
				SelfLog.WriteLine("{0} events were abandoned: the sink was disposed before they were exported to {1}", count, options.DataStream);
			ExportExceptionCallback = e =>
			{
				SelfLog.WriteLine("Observed an exception while writing to {0}", Target(options));
				SelfLog.WriteLine("{0}", e);
			};
			ExportResponseCallback = (response, _) =>
			{
				if (response == null)
					return;

				if (response.TryGetElasticsearchServerError(out var error))
					SelfLog.WriteLine("{0}", error);
				// ReSharper disable once ConditionalAccessQualifierIsNonNullableAccordingToAPIContract
				var errorItems = response.Items?.Where(i => i.Status >= 300).ToArray() ?? Array.Empty<BulkResponseItem>();
				foreach (var errorItem in errorItems)
					SelfLog.WriteLine("{0}", $"Failed to {errorItem.Action} document status: {errorItem.Status}, error: {errorItem.Error}");

			};
		}
	}
}
