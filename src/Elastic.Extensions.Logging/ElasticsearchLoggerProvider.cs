// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using Elastic.Channels;
using Elastic.Channels.Diagnostics;
using Elastic.CommonSchema;
using Elastic.CommonSchema.Serialization;
using Elastic.Extensions.Logging.Common;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Ingest.Elasticsearch.Indices;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Elastic.Extensions.Logging
{
	/// <summary>
	/// An <see cref="ILoggerProvider"/> implementation that exposes a way to create <see cref="ElasticsearchLogger"/>
	/// instances to <see cref="LoggerFactory"/>
	/// </summary>
	[ProviderAlias("Elasticsearch")]
	public class ElasticsearchLoggerProvider : ILoggerProvider, ISupportExternalScope, IChannelProvider
	{
		private readonly EcsDocumentCreationCache? _creationCache;
		private readonly IChannelSetup[] _channelConfigurations;
		private readonly IOptionsMonitor<ElasticsearchLoggerOptions> _options;
		private readonly IDisposable? _optionsReloadToken;
		private IExternalScopeProvider? _scopeProvider;

		// The lifecycle: Running until Dispose, then Disposed for good. A reload builds its shipper without the lock and installs it
		// under the lock, and only while Running: one that finishes after Dispose is retired instead of installed. Both a reload and
		// Dispose hand the shipper they replace to Retire, which disposes it off the calling thread and remembers the work, so that
		// Dispose does not return while a shipper is still exporting what it accepted.
		private enum State { Running, Disposed }

		private readonly object _gate = new();
		private readonly HashSet<Task> _retiring = [];
		private State _state = State.Running;
		private Shipper _shipper;

		private static readonly LogEventWriter LogEventWriterInstance = new()
		{
			WriteToStreamAsync = static async (stream, logEvent, ctx) => await logEvent.SerializeAsync(stream, ctx).ConfigureAwait(false),
#if NETSTANDARD2_1_OR_GREATER || NET8_0_OR_GREATER
			WriteToArrayBuffer = static (arrayBufferWriter, logEvent) => logEvent.Serialize(arrayBufferWriter)
#endif
		};

		/// <inheritdoc cref="IChannelDiagnosticsListener"/>
		public IChannelDiagnosticsListener? DiagnosticsListener { get; }

		/// <inheritdoc cref="ElasticsearchLoggerProvider"/>
		public ElasticsearchLoggerProvider(IOptionsMonitor<ElasticsearchLoggerOptions> options,
			IEnumerable<IChannelSetup> channelConfigurations
		) : this(options, channelConfigurations, null) { }

		/// <summary>
		/// As <see cref="ElasticsearchLoggerProvider(IOptionsMonitor{ElasticsearchLoggerOptions}, IEnumerable{IChannelSetup})"/>, with the environment of the host:
		/// its <see cref="IHostEnvironment.ApplicationName"/> and <see cref="IHostEnvironment.EnvironmentName"/> are the <c>service.name</c> and <c>service.environment</c>
		/// of the documents, unless OpenTelemetry or Elastic APM settings give them. The host is optional: without one the defaults apply.
		/// </summary>
		public ElasticsearchLoggerProvider(IOptionsMonitor<ElasticsearchLoggerOptions> options,
			IEnumerable<IChannelSetup> channelConfigurations, IHostEnvironment? hostEnvironment
		)
		{
			_options = options ?? throw new ArgumentNullException(nameof(options));
			_creationCache = hostEnvironment is null
				? null
				: new EcsDocumentCreationCache { HostApplicationName = hostEnvironment.ApplicationName, HostEnvironmentName = hostEnvironment.EnvironmentName };

			if (channelConfigurations is null)
				throw new ArgumentNullException(nameof(channelConfigurations));

			_channelConfigurations = channelConfigurations.ToArray();

			_shipper = CreateShipper(options.CurrentValue);
			_optionsReloadToken = _options.OnChange(o => ReloadShipper(o));
			DiagnosticsListener = _shipper.Channel.DiagnosticsListener;
		}

		// ReSharper disable once AutoPropertyCanBeMadeGetOnly.Global
		/// <summary> Returns <see cref="DateTimeOffset.UtcNow"/></summary>
		public static Func<DateTimeOffset> LocalDateTimeProvider { get; set; } = () => DateTimeOffset.UtcNow;

		/// <inheritdoc cref="ILoggerProvider.CreateLogger"/>
		public ILogger CreateLogger(string name) =>
			new ElasticsearchLogger(name, this, _options.CurrentValue, _scopeProvider, _creationCache);

		/// <inheritdoc cref="IDisposable.Dispose"/>
		public void Dispose()
		{
			Shipper current;
			lock (_gate)
			{
				if (_state == State.Disposed)
					return;
				_state = State.Disposed;
				current = _shipper;
			}

			_optionsReloadToken?.Dispose();
			DisposeShipper(current);

			Task[] pending;
			lock (_gate)
				pending = [.. _retiring];
			try
			{ Task.WaitAll(pending); }
			catch (AggregateException)
			{ /* each retirement reports its own failure */ }
		}

		/// <inheritdoc cref="ISupportExternalScope.SetScopeProvider"/>
		public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopeProvider = scopeProvider;

		// a spool writes each event as the bulk operation that goes on the wire, with the serializer of the channel: a custom writer frames events its own way,
		// and a channel with one does not take a spool. The events are the same documents either way.
		private static LogEventWriter? EventWriterFor(ElasticsearchLoggerOptions loggerOptions) =>
			loggerOptions.Spool?.Enabled == true ? null : LogEventWriterInstance;

		private static void SetupChannelOptions(
			IChannelSetup[] channelConfigurations,
			IngestChannelOptionsBase<LogEvent> channelOptions,
			SpoolSettings? spool
		)
		{
			foreach (var channelSetup in channelConfigurations)
				channelSetup.ConfigureChannel(channelOptions);
			// after the setups: a spool that one of them sets wins
			spool?.Apply(channelOptions.BufferOptions);
		}

		/// <summary>
		/// Returns the transport to ship with. <paramref name="owned"/> is the configuration of a transport created here, which the
		/// caller has to dispose, and null when the transport was supplied through <see cref="ElasticsearchLoggerOptions.Transport"/>:
		/// that one belongs to the application.
		/// </summary>
		private static ITransport CreateTransport(ElasticsearchLoggerOptions loggerOptions, out IDisposable? owned)
		{
			owned = null;
			if (loggerOptions.Transport != null)
				return loggerOptions.Transport;

			var settings = loggerOptions.ToTransportSettings();
			// the provider cannot log through itself: a node going out of rotation is for a debugger
			settings.OnNodeStateChanged ??= change => System.Diagnostics.Debug.WriteLine(ElasticTransportSettings.Describe(change));
			var config = settings.CreateConfiguration();
			var transport = new DistributedTransport<ITransportConfiguration>(config);
			owned = config;
			return transport;
		}

		private void ReloadShipper(ElasticsearchLoggerOptions loggerOptions)
		{
			lock (_gate)
			{
				if (_state == State.Disposed)
					return;
			}

			// a spool belongs to one channel: the old shipper lets go of its directory before the new one opens it, or the new one would
			// find it locked and fall back to memory
			Shipper? released = null;
			if (loggerOptions.Spool?.Enabled == true)
			{
				lock (_gate)
				{
					if (_shipper.HasSpool)
						released = _shipper;
				}
				if (released is not null)
					DisposeShipper(released);
			}

			var newShipper = CreateShipper(loggerOptions);
			Shipper? replaced;
			lock (_gate)
			{
				if (_state == State.Disposed)
					replaced = newShipper; // Dispose won the race: nobody owns this shipper, retire it
				else
				{
					replaced = released is null ? _shipper : null;
					_shipper = newShipper;
				}
			}

			if (replaced is not null)
				Retire(replaced);
		}

		// Disposing a channel waits for its export to finish, which takes seconds when the endpoint hangs. That must not hold up the
		// thread that raised the options change.
		private void Retire(Shipper shipper)
		{
			var retirement = Task.Run(() => DisposeShipper(shipper));
			lock (_gate)
				_retiring.Add(retirement);
			_ = retirement.ContinueWith(done =>
			{
				lock (_gate)
					_retiring.Remove(done);
			}, TaskScheduler.Default);
		}

		private static void DisposeShipper(Shipper shipper)
		{
			try
			{ shipper.Dispose(); }
			catch (Exception e) when (e is not OutOfMemoryException)
			{
				// nobody is waiting for this: the shipper is already out of use
				System.Diagnostics.Debug.WriteLine($"Disposing the Elasticsearch shipper failed: {e}");
			}
		}

		private Shipper CreateShipper(ElasticsearchLoggerOptions loggerOptions)
		{
			var transport = CreateTransport(loggerOptions, out var owned);
			try
			{
				var channel = CreateIngestChannel(loggerOptions, transport);
				return new Shipper(channel, owned, loggerOptions.Spool?.DrainWait);
			}
			catch
			{
				owned?.Dispose();
				throw;
			}
		}

		private IngestChannel<LogEvent> CreateIngestChannel(ElasticsearchLoggerOptions loggerOptions, ITransport transport)
		{
			// the channel registers the templates, when asked to, before its first export: creating it does not wait for Elasticsearch
			if (loggerOptions.WiredStream is { } wiredStream)
			{
				var wiredOptions = new EcsWiredStreamChannelOptions<LogEvent>(transport, wiredStream)
				{
					EventWriter = EventWriterFor(loggerOptions),
					SerializerContexts = [LogEventJsonContext.Default, EcsJsonContext.Default]
				};
				SetupChannelOptions(_channelConfigurations, wiredOptions, loggerOptions.Spool);
				return new EcsWiredStreamChannel<LogEvent>(wiredOptions);
			}
			if (loggerOptions.Index != null)
			{
				var indexChannelOptions = new EcsIndexChannelOptions<LogEvent>(transport, loggerOptions.Index.Format, loggerOptions.Index.IsWriteAlias)
				{
					IndexOffset = loggerOptions.Index.IndexOffset,
					SerializerContexts = [LogEventJsonContext.Default, EcsJsonContext.Default]
				};
				SetupChannelOptions(_channelConfigurations, indexChannelOptions, loggerOptions.Spool);
				return new EcsIndexChannel<LogEvent>(indexChannelOptions);
			}
			else
			{
				var dataStreamNameOptions = loggerOptions.DataStream ?? new DataStreamNameOptions();

				var dataStreamChannelOptions = new EcsDataStreamChannelOptions<LogEvent>(
					transport,
					new DataStreamName(dataStreamNameOptions.Type, dataStreamNameOptions.DataSet, dataStreamNameOptions.Namespace))
				{
					IlmPolicy = loggerOptions.IlmPolicy,
					BootstrapMethod = loggerOptions.BootstrapMethod,
					EventWriter = EventWriterFor(loggerOptions),
					SerializerContexts = [LogEventJsonContext.Default, EcsJsonContext.Default]
				};

				SetupChannelOptions(_channelConfigurations, dataStreamChannelOptions, loggerOptions.Spool);
				return new EcsDataStreamChannel<LogEvent>(dataStreamChannelOptions);
			}
		}

		/// <inheritdoc cref="IChannelProvider.GetChannel"/>
		public IBufferedChannel<LogEvent> GetChannel() => _shipper.Channel;

		/// <summary> A channel and the configuration of the transport it ships through, when this provider created that transport </summary>
		private sealed class Shipper : IDisposable
		{
			private readonly IDisposable? _ownedConfiguration;

			private readonly TimeSpan? _drainWait;

			public Shipper(IngestChannel<LogEvent> channel, IDisposable? ownedConfiguration, TimeSpan? drainWait)
			{
				Channel = channel;
				_ownedConfiguration = ownedConfiguration;
				_drainWait = drainWait;
			}

			public IngestChannel<LogEvent> Channel { get; }

			/// <summary> Whether the channel keeps a disk spool, and with it a directory that nothing else can open </summary>
			public bool HasSpool => Channel.Options.BufferOptions.Spool is not null;

			public void Dispose() => ChannelShutdown.DrainAndDispose(Channel, _ownedConfiguration,
					e => System.Diagnostics.Debug.WriteLine($"Waiting for the Elasticsearch events to be exported failed: {e}"), _drainWait);
		}

		private sealed class LogEventWriter : IElasticsearchEventWriter<LogEvent>
		{
#if NETSTANDARD2_1_OR_GREATER || NET8_0_OR_GREATER
			public Action<System.Buffers.ArrayBufferWriter<byte>, LogEvent>? WriteToArrayBuffer { get; set; }
#endif

			public Func<Stream, LogEvent, CancellationToken, Task>? WriteToStreamAsync { get; set; }
		}
	}
}
