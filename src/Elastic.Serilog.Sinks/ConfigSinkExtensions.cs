// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Channels;
using Elastic.Channels;
using Elastic.Channels.DiskSpooling;
using Elastic.CommonSchema;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Mapping;
using Elastic.Transport;
using Microsoft.Extensions.Configuration;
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

			string? spoolDirectory = null,
			long? spoolMaxBytes = null,
			SpoolDurability? spoolDurability = null,
			SpoolFullMode? spoolFullMode = null,
			TimeSpan? spoolMaxAge = null,
			TimeSpan? spoolDrainWait = null,

			string? indexFormat = null,
			int? indexOffsetHours = null,
			bool? indexIsWriteAlias = null,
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
			SetIndexOptions(sinkOptions, indexFormat, indexOffsetHours, indexIsWriteAlias, wiredStream);
			sinkOptions.Spool = Spool(spoolDirectory, spoolMaxBytes, spoolDurability, spoolFullMode, spoolMaxAge, spoolDrainWait);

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

			string? spoolDirectory = null,
			long? spoolMaxBytes = null,
			SpoolDurability? spoolDurability = null,
			SpoolFullMode? spoolFullMode = null,
			TimeSpan? spoolMaxAge = null,
			TimeSpan? spoolDrainWait = null,

			string? indexFormat = null,
			int? indexOffsetHours = null,
			bool? indexIsWriteAlias = null,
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
			SetIndexOptions(sinkOptions, indexFormat, indexOffsetHours, indexIsWriteAlias, wiredStream);
			sinkOptions.Spool = Spool(spoolDirectory, spoolMaxBytes, spoolDurability, spoolFullMode, spoolMaxAge, spoolDrainWait);

			return loggerConfiguration.Sink(new ElasticsearchSink(sinkOptions), restrictedToMinimumLevel, levelSwitch);
		}

		/// <summary>
		/// Write logs to Elasticsearch, configured by one section of the configuration: with <c>Serilog.Settings.Configuration</c>
		/// <code>
		/// { "Name": "Elasticsearch", "Args": { "settings": { "Nodes": [ "https://localhost:9200" ], "ApiKey": "...", "IndexFormat": "app-{0:yyyy.MM.dd}" } } }
		/// </code>
		/// <para>
		/// The keys of the transport are those of <c>Elastic.Transport.Extensions.DependencyInjection</c> (<c>Uri</c>, <c>Nodes</c>, <c>CloudId</c>, <c>ApiKey</c>, <c>Username</c>, <c>Password</c>,
		/// <c>Sniffing</c>, the timeouts, <c>Proxy</c>, <c>CertificateFingerprint</c> and the others, exactly one of <c>CloudId</c>, <c>Uri</c> and <c>Nodes</c>). The keys of the sink are
		/// <c>BootstrapMethod</c>, <c>DataStream</c>, <c>IlmPolicy</c>, <c>IndexFormat</c>, <c>IndexOffsetHours</c>, <c>IndexIsWriteAlias</c>, <c>WiredStream</c>, <c>IncludeHost</c>,
		/// <c>IncludeActivity</c>, <c>IncludeProcess</c>, <c>IncludeUser</c>, <c>FilterProperties</c>, <c>MaxRetries</c>, <c>MaxConcurrency</c>, <c>MaxInflight</c>, <c>MaxExportSize</c>,
		/// <c>MaxLifeTime</c>, <c>FullMode</c> and the disk spool: <c>SpoolDirectory</c>, <c>SpoolMaxBytes</c>, <c>SpoolDurability</c>, <c>SpoolFullMode</c>, <c>SpoolMaxAge</c> and <c>SpoolDrainWait</c>.
		/// </para>
		/// <para>Unlike the overloads with an argument for each setting, a key that is not known is an error: it is not ignored.</para>
		/// </summary>
		/// <exception cref="InvalidOperationException">The section has a key that is not known, a value that does not parse, or settings that conflict</exception>
		public static LoggerConfiguration Elasticsearch(
			this LoggerSinkConfiguration loggerConfiguration,
			IConfigurationSection settings,
			LoggingLevelSwitch? levelSwitch = null,
			LogEventLevel restrictedToMinimumLevel = LevelAlias.Minimum
		)
		{
			if (settings is null)
				throw new ArgumentNullException(nameof(settings));
			var transportSettings = TransportSettingsConfiguration.Read(settings, SinkKeys);
			var transportConfig = TransportHelper.Create(transportSettings);

			var sinkOptions = CreateSinkOptions(transportConfig,
				Enum<BootstrapMethod>(settings, "BootstrapMethod") ?? BootstrapMethod.None, Text(settings, "DataStream"), Text(settings, "IlmPolicy"),
				Bool(settings, "IncludeHost"), Bool(settings, "IncludeActivity"), Bool(settings, "IncludeProcess"), Bool(settings, "IncludeUser"),
				settings.GetSection("FilterProperties").Exists() ? settings.GetSection("FilterProperties").GetChildren().Select(c => c.Value).Where(v => !string.IsNullOrEmpty(v)).Select(v => v!).ToList() : null);

			SetBufferOptions(sinkOptions, Int(settings, "MaxRetries"), Int(settings, "MaxConcurrency"), Int(settings, "MaxInflight"), Int(settings, "MaxExportSize"),
				Time(settings, "MaxLifeTime"), Enum<BoundedChannelFullMode>(settings, "FullMode"));
			SetIndexOptions(sinkOptions, Text(settings, "IndexFormat"), Int(settings, "IndexOffsetHours"), Bool(settings, "IndexIsWriteAlias"),
				Enum<WiredStreamIngestEndpoint>(settings, "WiredStream"));
			sinkOptions.Spool = Spool(Text(settings, "SpoolDirectory"), Long(settings, "SpoolMaxBytes"), Enum<SpoolDurability>(settings, "SpoolDurability"),
				Enum<SpoolFullMode>(settings, "SpoolFullMode"), Time(settings, "SpoolMaxAge"), Time(settings, "SpoolDrainWait"));

			return loggerConfiguration.Sink(new ElasticsearchSink(sinkOptions), restrictedToMinimumLevel, levelSwitch);
		}

		private static readonly string[] SinkKeys =
		[
			"BootstrapMethod", "DataStream", "IlmPolicy", "IndexFormat", "IndexOffsetHours", "IndexIsWriteAlias", "WiredStream",
			"IncludeHost", "IncludeActivity", "IncludeProcess", "IncludeUser", "FilterProperties",
			"MaxRetries", "MaxConcurrency", "MaxInflight", "MaxExportSize", "MaxLifeTime", "FullMode",
			"SpoolDirectory", "SpoolMaxBytes", "SpoolDurability", "SpoolFullMode", "SpoolMaxAge", "SpoolDrainWait"
		];

		private static InvalidOperationException Invalid(IConfigurationSection section, string key, string value, string expected) =>
			new($"The sink configuration at '{section.Path}' has '{value}' for {key}, which is not {expected}.");

		private static string? Text(IConfigurationSection section, string key) => section[key] is { Length: > 0 } value ? value : null;

		private static int? Int(IConfigurationSection section, string key) =>
			Text(section, key) is { } value
				? int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var number) ? number : throw Invalid(section, key, value, "a whole number")
				: null;

		private static long? Long(IConfigurationSection section, string key) =>
			Text(section, key) is { } value
				? long.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var number) ? number : throw Invalid(section, key, value, "a whole number")
				: null;

		private static SpoolSettings? Spool(string? directory, long? maxBytes, SpoolDurability? durability, SpoolFullMode? fullMode, TimeSpan? maxAge, TimeSpan? drainWait) =>
			string.IsNullOrWhiteSpace(directory)
				? null
				: new SpoolSettings { Directory = directory, MaxBytes = maxBytes, Durability = durability, FullMode = fullMode, MaxAge = maxAge, DrainWait = drainWait };

		private static bool? Bool(IConfigurationSection section, string key) =>
			Text(section, key) is { } value ? bool.TryParse(value, out var flag) ? flag : throw Invalid(section, key, value, "true or false") : null;

		private static TimeSpan? Time(IConfigurationSection section, string key) =>
			Text(section, key) is { } value
				? TimeSpan.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out var time) ? time : throw Invalid(section, key, value, "a time span such as 00:00:30")
				: null;

		private static TEnum? Enum<TEnum>(IConfigurationSection section, string key) where TEnum : struct, Enum =>
			Text(section, key) is { } value
				? System.Enum.TryParse<TEnum>(value, true, out var parsed) && System.Enum.IsDefined(typeof(TEnum), parsed)
					? parsed
					: throw Invalid(section, key, value, "one of " + string.Join(", ", System.Enum.GetNames(typeof(TEnum))))
				: null;

		private static void SetBufferOptions(ElasticsearchSinkOptions sinkOptions, int? maxRetries, int? maxConcurrency, int? maxInflight, int? maxExportSize,
			TimeSpan? maxLifeTime, BoundedChannelFullMode? fullMode
		) =>
			sinkOptions.ConfigureChannel = channelOpts =>
				channelOpts.BufferOptions.Apply(maxRetries, maxConcurrency, maxInflight, maxExportSize, maxLifeTime, fullMode);

		// the index, alias or wired stream to write to: a wired stream wins over an index format, which wins over the data stream (the sink decides)
		private static void SetIndexOptions(ElasticsearchSinkOptions sinkOptions, string? indexFormat, int? indexOffsetHours, bool? indexIsWriteAlias,
			WiredStreamIngestEndpoint? wiredStream
		)
		{
			if (!string.IsNullOrEmpty(indexFormat))
			{
				sinkOptions.IndexFormat = indexFormat;
				sinkOptions.IndexIsWriteAlias = indexIsWriteAlias ?? false;
				if (indexOffsetHours is { } hours)
					sinkOptions.IndexOffset = TimeSpan.FromHours(hours);
			}
			sinkOptions.WiredStream = wiredStream;
		}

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
