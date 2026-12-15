// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Channels;
using Elastic.Channels;
using Elastic.CommonSchema;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Mapping;
using Elastic.Transport;
using Serilog;
using Serilog.Configuration;
using Serilog.Core;
using Serilog.Events;

namespace Elastic.Serilog.Sinks
{
	/// <summary>
	/// Extension methods on <see cref="LoggerSinkConfiguration"/> to aid with serilog log configuration building
	/// <para>These overloads exists entirely to make configuration through <c>Serilog.Settings.Configuration</c> easier</para>
	/// </summary>
	public static class ConfigSinkExtensions
	{
		/// <summary>
		/// Write logs directly to Elasticsearch.
		/// <para>This overload makes it easy to directly specify the endpoint <paramref name="nodes"/></para>
		/// <para>Use <paramref name="loggerConfiguration"/> configure where and how data should be written</para>
		/// </summary>
		public static LoggerConfiguration Elasticsearch(
			this LoggerSinkConfiguration loggerConfiguration,
			BootstrapMethod bootstrapMethod,
			ICollection<Uri> nodes,
			bool useSniffing = false,
			string? dataStream = null,
			string? ilmPolicy = null,
			string? apiKey = null,
			string? username = null,
			string? password = null,

			bool? includeHost = null,
			bool? includeActivity = null,
			bool? includeProcess = null,
			bool? includeUser = null,
			ICollection<string>? filterProperties = null,

			int? maxRetries = null,
			int? maxConcurrency = null,
			int? maxInflight = null,
			int? maxExportSize = null,
			TimeSpan? maxLifeTime = null,
			BoundedChannelFullMode? fullMode = null,

			Uri? proxy = null,
			string? proxyUsername = null,
			string? proxyPassword = null,
			string? fingerprint = null,
			bool debugMode = false,

			LoggingLevelSwitch? levelSwitch = null,
			LogEventLevel restrictedToMinimumLevel = LevelAlias.Minimum,

			string? indexFormat = null,
			int? indexOffsetHours = null,
			bool indexIsWriteAlias = false,
			WiredStreamIngestEndpoint? wiredStream = null
		)
		{
			if (nodes.Count == 0)
				throw new ArgumentException("At least one node is required", nameof(nodes));
			var transportConfig = TransportHelper.Create(new ElasticTransportSettings
			{
				Nodes = nodes.ToArray(),
				Sniffing = useSniffing,
				ApiKey = apiKey,
				Username = username,
				Password = password,
				Proxy = proxy,
				ProxyUsername = proxyUsername,
				ProxyPassword = proxyPassword,
				CertificateFingerprint = fingerprint,
				EnableDebugMode = debugMode
			});

			var sinkOptions = CreateSinkOptions(transportConfig,
				bootstrapMethod, dataStream, ilmPolicy, includeHost, includeActivity, includeProcess, includeUser, filterProperties
			);

			SetBufferOptions(sinkOptions, maxRetries, maxConcurrency, maxInflight, maxExportSize, maxLifeTime, fullMode);
			SetIndex(sinkOptions, indexFormat, indexOffsetHours, indexIsWriteAlias);
			sinkOptions.WiredStream = wiredStream;

			return loggerConfiguration.Sink(new ElasticsearchSink(sinkOptions), restrictedToMinimumLevel, levelSwitch);
		}

		/// <summary>
		/// Write logs directly to Elastic Cloud ( https://cloud.elastic.co/ ).
		/// <para><paramref name="cloudId"/> describes your deployments endpoints (can be found in the Admin Console)</para>
		/// <para><paramref name="apiKey"/> is used for authentication.</para>
		/// <para>Use <paramref name="loggerConfiguration"/> configure where and how data should be written</para>
		/// </summary>
		public static LoggerConfiguration ElasticCloud(
			this LoggerSinkConfiguration loggerConfiguration,
			BootstrapMethod bootstrapMethod,
			Uri? endpoint = null,
			string? cloudId = null,
			string? apiKey = null,
			string? username = null,
			string? password = null,
			string? dataStream = null,
			string? ilmPolicy = null,

			bool? includeHost = null,
			bool? includeActivity = null,
			bool? includeProcess = null,
			bool? includeUser = null,
			ICollection<string>? filterProperties = null,

			int? maxRetries = null,
			int? maxConcurrency = null,
			int? maxInflight = null,
			int? maxExportSize = null,
			TimeSpan? maxLifeTime = null,
			BoundedChannelFullMode? fullMode = null,

			Uri? proxy = null,
			string? proxyUsername = null,
			string? proxyPassword = null,
			string? fingerprint = null,
			bool debugMode = false,

			LoggingLevelSwitch? levelSwitch = null,
			LogEventLevel restrictedToMinimumLevel = LevelAlias.Minimum,

			string? indexFormat = null,
			int? indexOffsetHours = null,
			bool indexIsWriteAlias = false,
			WiredStreamIngestEndpoint? wiredStream = null
		)
		{
			if (endpoint == null && string.IsNullOrEmpty(cloudId))
				throw new ArgumentException("Invalid cloud configuration: set an endpoint or a cloudId");
			var transportConfig = TransportHelper.Create(new ElasticTransportSettings
			{
				Uri = endpoint,
				Sniffing = false,
				CloudId = cloudId,
				ApiKey = apiKey,
				Username = username,
				Password = password,
				Proxy = proxy,
				ProxyUsername = proxyUsername,
				ProxyPassword = proxyPassword,
				CertificateFingerprint = fingerprint,
				EnableDebugMode = debugMode
			});

			var sinkOptions = CreateSinkOptions(transportConfig,
				bootstrapMethod, dataStream, ilmPolicy, includeHost, includeActivity, includeProcess, includeUser, filterProperties
			);

			SetBufferOptions(sinkOptions, maxRetries, maxConcurrency, maxInflight, maxExportSize, maxLifeTime, fullMode);
			SetIndex(sinkOptions, indexFormat, indexOffsetHours, indexIsWriteAlias);
			sinkOptions.WiredStream = wiredStream;

			return loggerConfiguration.Sink(new ElasticsearchSink(sinkOptions), restrictedToMinimumLevel, levelSwitch);
		}

		private static void SetIndex(ElasticsearchSinkOptions sinkOptions, string? indexFormat, int? indexOffsetHours, bool indexIsWriteAlias)
		{
			if (string.IsNullOrEmpty(indexFormat))
				return;
			sinkOptions.IndexFormat = indexFormat;
			sinkOptions.IndexIsWriteAlias = indexIsWriteAlias;
			if (indexOffsetHours.HasValue)
				sinkOptions.IndexOffset = TimeSpan.FromHours(indexOffsetHours.Value);
		}

		private static void SetBufferOptions(ElasticsearchSinkOptions sinkOptions, int? maxRetries, int? maxConcurrency, int? maxInflight, int? maxExportSize,
			TimeSpan? maxLifeTime, BoundedChannelFullMode? fullMode
		) =>
			sinkOptions.ConfigureChannel = channelOpts =>
				channelOpts.BufferOptions.Apply(maxRetries, maxConcurrency, maxInflight, maxExportSize, maxLifeTime, fullMode);

		private static ElasticsearchSinkOptions CreateSinkOptions(
			TransportConfigurationDescriptor transportConfig,
			BootstrapMethod bootstrapMethod, string? dataStream, string? ilmPolicy, bool? includeHost,
			bool? includeActivity, bool? includeProcess, bool? includeUser, ICollection<string>? filterProperties
		)
		{
			var sinkOptions = new ElasticsearchSinkOptions(new DistributedTransport(transportConfig), transportConfig);
			if (dataStream != null)
			{
				var tokens = dataStream.Split('-');
				if (tokens.Length > 3)
					throw new ArgumentOutOfRangeException(nameof(dataStream), $"Data stream name should be at most 3 tokens: {dataStream}");
				if (tokens.Length == 3)
					sinkOptions.DataStream = new DataStreamName(tokens[0], tokens[1], tokens[2]);
				if (tokens.Length == 2)
					sinkOptions.DataStream = new DataStreamName(tokens[0], tokens[1]);
				if (tokens.Length == 1)
					sinkOptions.DataStream = new DataStreamName(tokens[0]);
			}
			sinkOptions.BootstrapMethod = bootstrapMethod;

			if (ilmPolicy != null)
				sinkOptions.IlmPolicy = ilmPolicy;

			if (includeHost.HasValue)
				sinkOptions.TextFormatting.IncludeHost = includeHost.Value;
			if (includeProcess.HasValue)
				sinkOptions.TextFormatting.IncludeProcess = includeProcess.Value;
			if (includeActivity.HasValue)
				sinkOptions.TextFormatting.IncludeActivityData = includeActivity.Value;
			if (includeUser.HasValue)
				sinkOptions.TextFormatting.IncludeUser = includeUser.Value;
			if (filterProperties != null)
				sinkOptions.TextFormatting.LogEventPropertiesToFilter = new HashSet<string>(filterProperties);
			return sinkOptions;
		}
	}
}
