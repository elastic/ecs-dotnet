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
using Elastic.CommonSchema.Serialization;
using Elastic.Extensions.Logging.Common;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Ingest.Elasticsearch.Indices;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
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
		private readonly IChannelSetup[] _channelConfigurations;
		private readonly IOptionsMonitor<ElasticsearchLoggerOptions> _options;
		private readonly IDisposable? _optionsReloadToken;
		private IExternalScopeProvider? _scopeProvider;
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
		)
		{
			_options = options ?? throw new ArgumentNullException(nameof(options));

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
			new ElasticsearchLogger(name, this, _options.CurrentValue, _scopeProvider);

		/// <inheritdoc cref="IDisposable.Dispose"/>
		public void Dispose()
		{
			_optionsReloadToken?.Dispose();
			_shipper.Dispose();
		}

		/// <inheritdoc cref="ISupportExternalScope.SetScopeProvider"/>
		public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopeProvider = scopeProvider;

		private static void SetupChannelOptions(
			IChannelSetup[] channelConfigurations,
			IngestChannelOptionsBase<LogEvent> channelOptions
		)
		{
			foreach (var channelSetup in channelConfigurations)
				channelSetup.ConfigureChannel(channelOptions);
		}

		/// <summary>
		/// Returns the transport to ship with. <paramref name="owned"/> is the configuration of a transport created here, which the
		/// caller has to dispose, and null when the transport was supplied through <see cref="ElasticsearchLoggerOptions.Transport"/>:
		/// that one belongs to the application.
		/// </summary>
		private static ITransport CreateTransport(ElasticsearchLoggerOptions loggerOptions, out IDisposable? owned)
		{
			// TODO: Check if Uri has changed before recreating
			// TODO: Injectable factory? Or some way of testing.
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
			var newShipper = CreateShipper(loggerOptions);
			var oldShipper = Interlocked.Exchange(ref _shipper, newShipper);
			if (oldShipper != null)
			{
				// Disposing a channel waits for its export to finish, which takes seconds when the endpoint hangs. That must not
				// hold up the thread that raised the options change.
				_ = Task.Run(() =>
				{
					try
					{ oldShipper.Dispose(); }
					catch (Exception e) when (e is not OutOfMemoryException)
					{
						// nobody is waiting for this: the old shipper is already out of use
						System.Diagnostics.Debug.WriteLine($"Disposing the replaced Elasticsearch shipper failed: {e}");
					}
				});
			}
		}

		private Shipper CreateShipper(ElasticsearchLoggerOptions loggerOptions)
		{
			var transport = CreateTransport(loggerOptions, out var owned);
			try
			{
				var channel = CreateIngestChannel(loggerOptions, transport);
				return new Shipper(channel, owned);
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
			if (loggerOptions.Index != null)
			{
				var indexChannelOptions = EcsIndexChannel<LogEvent>.CreateOptions(transport, loggerOptions.Index.Format, loggerOptions.Index.IndexOffset);
				indexChannelOptions.SerializerContexts = [LogEventJsonContext.Default, EcsJsonContext.Default];
				SetupChannelOptions(_channelConfigurations, indexChannelOptions);
				return new EcsIndexChannel<LogEvent>(indexChannelOptions);
			}
			else
			{
				var dataStreamNameOptions = loggerOptions.DataStream ?? new DataStreamNameOptions();

				var dataStreamChannelOptions = EcsDataStreamChannel<LogEvent>.CreateOptions(
					transport,
					new DataStreamName(dataStreamNameOptions.Type, dataStreamNameOptions.DataSet, dataStreamNameOptions.Namespace),
					loggerOptions.IlmPolicy,
					loggerOptions.BootstrapMethod
				);
				dataStreamChannelOptions.EventWriter = LogEventWriterInstance;
				dataStreamChannelOptions.SerializerContexts = [LogEventJsonContext.Default, EcsJsonContext.Default];

				SetupChannelOptions(_channelConfigurations, dataStreamChannelOptions);
				return new EcsDataStreamChannel<LogEvent>(dataStreamChannelOptions);
			}
		}

		/// <inheritdoc cref="IChannelProvider.GetChannel"/>
		public IBufferedChannel<LogEvent> GetChannel() => _shipper.Channel;

		/// <summary> A channel and the configuration of the transport it ships through, when this provider created that transport </summary>
		private sealed class Shipper : IDisposable
		{
			private readonly IDisposable? _ownedConfiguration;

			public Shipper(IngestChannel<LogEvent> channel, IDisposable? ownedConfiguration)
			{
				Channel = channel;
				_ownedConfiguration = ownedConfiguration;
			}

			public IngestChannel<LogEvent> Channel { get; }

			public void Dispose()
			{
				// the channel first: it can still be exporting through the transport
				try
				{
					// disposing a channel is not a flush: wait, bounded, for what was accepted to be exported (bootstrap included)
					try
					{ Channel.WaitForDrainAsync().AsTask().GetAwaiter().GetResult(); }
					catch (Exception e) when (e is not OutOfMemoryException)
					{ System.Diagnostics.Debug.WriteLine($"Waiting for the Elasticsearch events to be exported failed: {e}"); }
					Channel.Dispose();
				}
				finally { _ownedConfiguration?.Dispose(); }
			}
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
