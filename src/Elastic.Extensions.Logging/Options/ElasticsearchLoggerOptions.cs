// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using Elastic.CommonSchema;
using Elastic.Extensions.Logging.Common;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Transport;

namespace Elastic.Extensions.Logging.Options
{
	/// <summary>
	/// Provide options to <see cref="ElasticsearchLogger"/> to control how data gets written to Elasticsearch
	/// </summary>
	public class ElasticsearchLoggerOptions : ILogEventCreationOptions<LogEvent>
	{
		/// <summary>
		/// Gets or sets a flag indicating whether host details should be included in the message. Defaults to <c>true</c>.
		/// </summary>
		public bool IncludeHost { get; set; } = true;

		/// <summary>
		/// Gets or sets a flag indicating whether process details should be included in the message. Defaults to <c>true</c>.
		/// </summary>
		public bool IncludeProcess { get; set; } = true;

		/// <summary>
		/// Gets or sets a flag indicating whether scopes should be included in the message. Defaults to <c>true</c>.
		/// </summary>
		public bool IncludeScopes { get; set; } = true;

		/// <summary>
		/// Gets or sets a flag indicating whether user details should be included in the message. Defaults to <c>true</c>.
		/// </summary>
		public bool IncludeUser { get; set; } = true;

		/// <summary>
		/// Gets or sets a flag indicating whether TraceId/SpanId should be included in the message. Defaults to <c>true</c>.
		/// </summary>
		public bool IncludeActivityData { get; set; } = true;

		/// <summary>
		/// The data stream to log into, defaults to <c>logs-generic-default</c> if neither <see cref="DataStream"/> or <see cref="Index"/> is set.
		/// </summary>
		public DataStreamNameOptions? DataStream { get; set; }

		/// <summary>
		/// Indicates how to bootstrap the target <see cref="DataStream"/> or <see cref="Index"/> automatically.
		/// The default is to do no bootstrapping, assuming the target <see cref="DataStream"/> or <see cref="Index"/> is already properly setup.
		/// </summary>
		public BootstrapMethod BootstrapMethod { get; set; } = BootstrapMethod.None;

		/// <inheritdoc cref="ITransportConfiguration.CertificateFingerprint"/>
		public string? CertificateFingerprint { get; set; }

		/// <summary>
		/// The ILM Policy to apply, see the following for more details:
		/// <para>https://www.elastic.co/guide/en/elasticsearch/reference/current/index-lifecycle-management.html</para>
		/// Defaults to `logs` which is shipped by default with Elasticsearch
		/// </summary>
		public string? IlmPolicy { get; set; }

		/// <summary>
		/// The index to log into, if this is not set the logger integration will assume it will write into datastreams <see cref="DataStream"/>.
		/// <para>
		/// If both <see cref="Index"/> and <see cref="DataStream"/> are set <see cref="DataStream"/> takes precedence.
		/// </para>
		/// <para>
		/// If neither <see cref="Index"/> and <see cref="DataStream"/> are set a default for <see cref="DataStream"/> will be assumed namely
		/// <c>logs-dotnet-default</c>.
		/// </para>
		/// </summary>
		public IndexNameOptions? Index { get; set; }

		/// <summary>
		/// Gets or sets flag indicating if the logger is enabled. Default is <c>true</c>.
		/// </summary>
		public bool IsEnabled { get; set; } = true;

		/// <summary>
		/// Gets or sets the separate to use for <c>IList</c> semantic values.
		/// </summary>
		public string ListSeparator { get; set; } = ", ";

		/// <summary>
		/// Gets or sets the type of connection and details to use, e.g. pool URIs, cloud API key, etc.
		/// </summary>
		public ShipToOptions ShipTo { get; set; } = new ShipToOptions();

		/// <summary>
		/// Gets or sets additional tags to pass in the message, for example you can tag with the environment name ('Development',
		/// 'Production', etc).
		/// </summary>
		public string[]? Tags { get; set; }

		/// <summary>
		/// Allows the direct setting of a <see cref="ITransport{TConfiguration}"/> to be used to communicate with Elasticsearch.
		/// <para>If set takes precedence over <see cref="ShipTo"/> </para>
		/// </summary>
		public ITransport? Transport { get; set; }

		/// <inheritdoc cref="ILogEventCreationOptions{TEcsDocument}.MapCustom"/>
		public Action<LogEvent>? MapCustom { get; set; }

		/// <summary>
		/// Maps <see cref="ShipTo"/> to the settings shared by the shippers. Throws an <see cref="InvalidOperationException"/> when keys that are
		/// aliases of each other are both set.
		/// </summary>
		public ElasticTransportSettings ToTransportSettings()
		{
			var loggerOptions = this;
			var shipTo = loggerOptions.ShipTo;
			if (shipTo.NodeUris is { Length: > 0 } && shipTo.Nodes is { Length: > 0 })
				throw new InvalidOperationException($"Both '{nameof(ShipToOptions.NodeUris)}' and '{nameof(ShipToOptions.Nodes)}' are set: they are the same key, use one of them");

			var kind = shipTo.NodePoolType switch
			{
				NodePoolType.Unknown => ElasticNodePoolKind.Auto,
				NodePoolType.SingleNode => ElasticNodePoolKind.Single,
				NodePoolType.Sniffing => ElasticNodePoolKind.Sniffing,
				NodePoolType.Static => ElasticNodePoolKind.Static,
				NodePoolType.Sticky => ElasticNodePoolKind.Sticky,
				NodePoolType.StickySniffing => ElasticNodePoolKind.StickySniffing,
				NodePoolType.Cloud => ElasticNodePoolKind.Cloud,
				_ => throw new ArgumentException($"Unrecognised connection pool type '{shipTo.NodePoolType}' specified in the configuration.", nameof(loggerOptions))
			};

			return new ElasticTransportSettings
			{
				Uri = shipTo.Uri,
				Nodes = shipTo.NodeUris is { Length: > 0 } ? shipTo.NodeUris : shipTo.Nodes,
				NodePool = kind,
				Sniffing = shipTo.Sniffing,
				CloudId = shipTo.CloudId,
				ApiKey = shipTo.ApiKey,
				Username = shipTo.Username,
				Password = shipTo.Password,
				RequestTimeout = shipTo.RequestTimeout,
				PingTimeout = shipTo.PingTimeout,
				DeadTimeout = shipTo.DeadTimeout,
				MaxDeadTimeout = shipTo.MaxDeadTimeout,
				MaxRetryTimeout = shipTo.MaxRetryTimeout,
				DnsRefreshTimeout = shipTo.DnsRefreshTimeout,
				SniffLifeSpan = shipTo.SniffLifeSpan,
				MaximumRetries = shipTo.MaximumRetries,
				ConnectionLimit = shipTo.ConnectionLimit,
				EnableHttpCompression = shipTo.EnableHttpCompression,
				DisablePing = shipTo.DisablePing,
				DisableMetaHeader = shipTo.DisableMetaHeader,
				SniffOnStartup = shipTo.SniffOnStartup,
				SniffOnConnectionFault = shipTo.SniffOnConnectionFault,
				CertificateFingerprint = shipTo.CertificateFingerprint.IsNullOrEmpty() ? loggerOptions.CertificateFingerprint : shipTo.CertificateFingerprint,
				Proxy = shipTo.Proxy,
				ProxyUsername = shipTo.ProxyUsername,
				ProxyPassword = shipTo.ProxyPassword
			};
		}
	}
}
