// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Transport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Configuration;
using Microsoft.Extensions.Options;

namespace Elastic.Extensions.Logging
{
	/// <summary>
	/// Provides builder extension methods to <see cref="ILoggingBuilder"/>
	/// </summary>
	public static class LoggingBuilderExtensions
	{
		/// <summary>
		/// Log to Elastic Cloud ( https://cloud.elastic.co/ )
		/// <para>using <paramref name="cloudId"/> to describe your running instance.</para>
		/// <para>Using <paramref name="apiKey"/> for authentication</para>
		/// </summary>
		// ReSharper disable once UnusedMember.Global
		public static ILoggingBuilder AddElasticCloud(this ILoggingBuilder builder, string cloudId, string apiKey)
		{
			if (string.IsNullOrEmpty(cloudId))
				throw new ArgumentException("cloudId may not be empty.", nameof(cloudId));

			if (string.IsNullOrEmpty(apiKey))
				throw new ArgumentException("apiKey may not be empty.", nameof(apiKey));

			builder.AddElasticsearch();

			void configure(ElasticsearchLoggerOptions options)
			{
				options.ShipTo.NodePoolType = ElasticNodePoolKind.Cloud;
				options.ShipTo.CloudId = cloudId;
				options.ShipTo.ApiKey = apiKey;
			}

			builder.Services.Configure((Action<ElasticsearchLoggerOptions>)configure);
			return builder;
		}

		/// <summary>
		/// Log to Elastic Cloud ( https://cloud.elastic.co/ )
		/// <para>using <paramref name="cloudId"/> to describe your running instance.</para>
		/// <para>Using <paramref name="username"/> and <paramref name="password"/> for basic authentication</para>
		/// </summary>
		// ReSharper disable once UnusedMember.Global
		// ReSharper disable once UnusedMember.Global
		public static ILoggingBuilder AddElasticCloud(this ILoggingBuilder builder, string cloudId, string username, string password)
		{
			if (string.IsNullOrEmpty(cloudId))
				throw new ArgumentException("cloudId may not be empty.", nameof(cloudId));

			if (string.IsNullOrEmpty(username))
				throw new ArgumentException("username may not be empty.", nameof(username));

			if (string.IsNullOrEmpty(password))
				throw new ArgumentException("password may not be empty.", nameof(password));

			builder.AddElasticsearch();

			void configure(ElasticsearchLoggerOptions options)
			{
				options.ShipTo.NodePoolType = ElasticNodePoolKind.Cloud;
				options.ShipTo.CloudId = cloudId;
				options.ShipTo.Username = username;
				options.ShipTo.Password = password;
			}

			builder.Services.Configure((Action<ElasticsearchLoggerOptions>)configure);
			return builder;
		}

		/// <summary>
		/// Log to Elasticsearch
		/// <para>This overload will use the configured options provider to configure the output</para>
		/// </summary>
		public static ILoggingBuilder AddElasticsearch(this ILoggingBuilder builder)
		{
			builder.Services.TryAddEnumerable(ServiceDescriptor
				.Singleton<ILoggerProvider, ElasticsearchLoggerProvider>());
			builder.Services.TryAddEnumerable(ServiceDescriptor
				.Singleton<IConfigureOptions<ElasticsearchLoggerOptions>, ElasticsearchLoggerOptionsSetup>());
			builder.Services.TryAddEnumerable(ServiceDescriptor
				.Singleton<IOptionsChangeTokenSource<ElasticsearchLoggerOptions>, LoggerProviderOptionsChangeTokenSource<ElasticsearchLoggerOptions, ElasticsearchLoggerProvider>>());
			return builder;
		}

		/// <summary>
		/// Log to Elasticsearch
		/// <para>This overload will use the configured options provider to configure the output</para>
		/// <para>Further configuration can be provided through the <paramref name="configure"/> parameter</para>
		/// </summary>
		public static ILoggingBuilder AddElasticsearch(this ILoggingBuilder builder, Action<ElasticsearchLoggerOptions> configure)
		{
			if (configure == null)
				throw new ArgumentNullException(nameof(configure));

			builder.AddElasticsearch();
			builder.Services.Configure(configure);
			return builder;
		}

		/// <summary>
		/// Log to Elasticsearch
		/// <para>This overload will use the configured options provider to configure the output</para>
		/// <para>Further configuration can be provided through the <paramref name="configure"/> parameter</para>
		/// <para>Expert channel configuration can be provided to the <paramref name="configureChannel"/> parameter</para>
		/// </summary>
		public static ILoggingBuilder AddElasticsearch(this ILoggingBuilder builder, Action<ElasticsearchLoggerOptions> configure,
			Action<IngestChannelOptionsBase<LogEvent>> configureChannel
		)
		{
			if (configure == null)
				throw new ArgumentNullException(nameof(configure));
			if (configureChannel == null)
				throw new ArgumentNullException(nameof(configureChannel));

			builder.AddElasticsearch();
			builder.Services.Configure(configure);
			builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IChannelSetup>(new ChannelSetup(configureChannel)));
			return builder;
		}

		/// <summary>
		/// Log to Elasticsearch
		/// <para>This overload also allows you to reuse an instance of <see cref="ITransport"/></para>
		/// <para>Further configuration can be provided through the <paramref name="configure"/> parameter</para>
		/// <para>Expert channel configuration can be provided to the <paramref name="configureChannel"/> parameter</para>
		/// </summary>
		public static ILoggingBuilder AddElasticsearch(
			this ILoggingBuilder builder,
			ITransport transport,
			Action<ElasticsearchLoggerOptions>? configure = null,
			Action<IngestChannelOptionsBase<LogEvent>>? configureChannel = null
		)
		{
			builder.AddElasticsearch();
			builder.Services.Configure<ElasticsearchLoggerOptions>(opts =>
			{
				opts.Transport = transport;
				configure?.Invoke(opts);
			});
			configureChannel ??= b => { };
			builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IChannelSetup>(new ChannelSetup(configureChannel)));
			return builder;
		}

		/// <summary>
		/// Log to Elasticsearch through an <see cref="ITransport"/> the application registered, for example with
		/// <c>AddElasticTransport</c> of <c>Elastic.Transport.Extensions.DependencyInjection</c>
		/// <para>
		/// The transport belongs to the application: the logger never disposes it. Register it with <c>DisableLogging</c> set, or
		/// a failing request logs into the logger that ships it.
		/// </para>
		/// <para>Further configuration can be provided through the <paramref name="configure"/> parameter</para>
		/// <para>Expert channel configuration can be provided to the <paramref name="configureChannel"/> parameter</para>
		/// </summary>
		/// <param name="builder">The logging builder</param>
		/// <param name="transportFactory">Resolves the transport, for example <c>sp => sp.GetRequiredKeyedService&lt;ITransport&gt;("logs")</c></param>
		/// <param name="configure">Further configuration</param>
		/// <param name="configureChannel">Expert channel configuration</param>
		public static ILoggingBuilder AddElasticsearch(
			this ILoggingBuilder builder,
			Func<IServiceProvider, ITransport> transportFactory,
			Action<ElasticsearchLoggerOptions>? configure = null,
			Action<IngestChannelOptionsBase<LogEvent>>? configureChannel = null
		)
		{
			if (transportFactory == null)
				throw new ArgumentNullException(nameof(transportFactory));

			builder.AddElasticsearch();
			builder.Services.AddOptions<ElasticsearchLoggerOptions>().Configure<IServiceProvider>((opts, services) =>
			{
				opts.Transport = transportFactory(services);
				configure?.Invoke(opts);
			});
			configureChannel ??= b => { };
			builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IChannelSetup>(new ChannelSetup(configureChannel)));
			return builder;
		}

		/// <summary>
		/// Log to Elasticsearch through the <see cref="ITransport"/> the application registered, under <paramref name="serviceKey"/>
		/// when one is given. See <see cref="AddElasticsearch(ILoggingBuilder, Func{IServiceProvider, ITransport}, Action{ElasticsearchLoggerOptions}, Action{IngestChannelOptionsBase{LogEvent}})"/>.
		/// </summary>
		public static ILoggingBuilder AddElasticsearchWithRegisteredTransport(
			this ILoggingBuilder builder,
			object? serviceKey = null,
			Action<ElasticsearchLoggerOptions>? configure = null,
			Action<IngestChannelOptionsBase<LogEvent>>? configureChannel = null
		) =>
			builder.AddElasticsearch(
				services => serviceKey == null ? services.GetRequiredService<ITransport>() : services.GetRequiredKeyedService<ITransport>(serviceKey),
				configure,
				configureChannel
			);
	}
}
