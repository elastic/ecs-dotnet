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
		/// The data stream to log into, defaults to <c>logs-dotnet-default</c> if neither <see cref="DataStream"/> or <see cref="Index"/> is set.
		/// Ignored when <see cref="Index"/> or <see cref="WiredStream"/> is set.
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
		/// If both <see cref="Index"/> and <see cref="DataStream"/> are set <see cref="Index"/> takes precedence, and <see cref="WiredStream"/> takes precedence over both.
		/// </para>
		/// <para>
		/// If neither <see cref="Index"/> and <see cref="DataStream"/> are set a default for <see cref="DataStream"/> will be assumed namely
		/// <c>logs-dotnet-default</c>.
		/// </para>
		/// </summary>
		public IndexNameOptions? Index { get; set; }

		/// <summary>
		/// Write to an Elasticsearch wired stream, <c>logs.ecs</c> for <c>LogsEcs</c>, instead of a data stream or an index. Wired streams are in preview:
		/// <c>logs.ecs</c> needs Elasticsearch 9.4 or serverless, and Elasticsearch manages the stream, so there is nothing to bootstrap and
		/// <see cref="BootstrapMethod"/>, <see cref="IlmPolicy"/>, <see cref="DataStream"/> and <see cref="Index"/> do not apply.
		/// </summary>
		public Elastic.Mapping.WiredStreamIngestEndpoint? WiredStream { get; set; }

		/// <summary>
		/// Gets or sets flag indicating if the logger is enabled. Default is <c>true</c>.
		/// </summary>
		public bool IsEnabled { get; set; } = true;

		/// <summary>
		/// A durable disk spool: a batch is written to <see cref="SpoolSettings.Directory"/> before it is sent, and sent again after a crash or an Elasticsearch outage
		/// that outlasts the retries, instead of being lost. Off until a directory is set (<c>Logging:Elasticsearch:Spool:Directory</c>). It delivers at least once, so a
		/// crash can send some events twice. One directory belongs to one provider. A <see cref="Elastic.Channels.BufferOptions.Spool"/> that an <see cref="IChannelSetup"/> sets wins.
		/// <para>A change of the options replaces the shipper. The new one cannot open a directory the old one holds, so when the new options have a spool the old shipper is
		/// shut down first: events logged until the new one is ready are not written.</para>
		/// </summary>
		public SpoolSettings? Spool { get; set; }

		/// <summary>
		/// Gets or sets the separate to use for <c>IList</c> semantic values.
		/// </summary>
		public string ListSeparator { get; set; } = ", ";

		/// <summary>
		/// Gets or sets the type of connection and details to use, e.g. pool URIs, cloud API key, etc.
		/// </summary>
		public ElasticTransportSettings ShipTo { get; set; } = new ElasticTransportSettings();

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
		/// A copy of <see cref="ShipTo"/> with the settings of this logger that <see cref="ShipTo"/> leaves open: the top level
		/// <see cref="CertificateFingerprint"/> is the fallback.
		/// </summary>
		public ElasticTransportSettings ToTransportSettings()
		{
			var settings = ShipTo.Clone();
			if (settings.CertificateFingerprint.IsNullOrEmpty())
				settings.CertificateFingerprint = CertificateFingerprint;
			return settings;
		}
	}
}
