// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using Elastic.Ingest.Elasticsearch.CommonSchema;

namespace Elastic.Extensions.Logging.Options
{
	/// <summary>
	/// Configures where to write Elasticsearch logs to
	/// </summary>
	public class ShipToOptions
	{
		/// <summary>
		/// Gets or sets the API Key, where connection pool type is Cloud, and authenticating via API Key.
		/// </summary>
		public string? ApiKey { get; set; }

		/// <summary>
		/// Gets or sets the cloud ID, where connection pool type is Cloud.
		/// </summary>
		public string? CloudId { get; set; }

		/// <summary>
		/// Gets or sets the connection pool type. Default for multiple nodes is <c>Sniffing</c>; other supported values are
		/// <c>Static</c>, <c>Sticky</c>, or force to <c>SingleNode</c>.
		/// </summary>
		public ElasticNodePoolKind NodePoolType { get; set; }

		/// <summary>
		/// Gets or sets the URIs of the Elasticsearch nodes in the connection pool. If not specified the default single node
		/// "http://localhost:9200" is used.
		/// </summary>
		public Uri[]? NodeUris { get; set; }

		/// <summary>
		/// Gets or sets the password, where connection pool type is Cloud, and authenticating via username/password.
		/// </summary>
		public string? Password { get; set; } = "";

		/// <summary>
		/// Gets or sets the username, where connection pool type is Cloud, and authenticating via username/password.
		/// </summary>
		public string? Username { get; set; } = "";

		/// <summary>
		/// A single node. The same key as <c>Elastic.Transport.Extensions.DependencyInjection</c>. Cannot be combined with
		/// <see cref="Nodes"/> or <see cref="NodeUris"/>.
		/// </summary>
		public Uri? Uri { get; set; }

		/// <summary>
		/// The nodes of the cluster. The same key as <c>Elastic.Transport.Extensions.DependencyInjection</c>, and an alias of
		/// <see cref="NodeUris"/>: set one of them.
		/// </summary>
		public Uri[]? Nodes { get; set; }

		/// <summary>
		/// <c>true</c> for a sniffing pool, <c>false</c> for a static one, when <see cref="NodePoolType"/> is not set and there are
		/// several nodes. Without it several nodes get a sniffing pool.
		/// </summary>
		public bool? Sniffing { get; set; }

		/// <summary> The timeout of one request </summary>
		public TimeSpan? RequestTimeout { get; set; }

		/// <summary> The timeout of a ping </summary>
		public TimeSpan? PingTimeout { get; set; }

		/// <summary> How long a node stays out of rotation after it failed </summary>
		public TimeSpan? DeadTimeout { get; set; }

		/// <summary> The longest a node stays out of rotation </summary>
		public TimeSpan? MaxDeadTimeout { get; set; }

		/// <summary> The longest a request may keep retrying on other nodes </summary>
		public TimeSpan? MaxRetryTimeout { get; set; }

		/// <summary> How often the DNS entry of a node is refreshed </summary>
		public TimeSpan? DnsRefreshTimeout { get; set; }

		/// <summary> How long sniffed cluster information is trusted </summary>
		public TimeSpan? SniffLifeSpan { get; set; }

		/// <summary> The number of retries on other nodes </summary>
		public int? MaximumRetries { get; set; }

		/// <summary> The number of connections to a node </summary>
		public int? ConnectionLimit { get; set; }

		/// <summary> Whether to compress request bodies </summary>
		public bool? EnableHttpCompression { get; set; }

		/// <summary> Whether to skip the ping before a request to a node </summary>
		public bool? DisablePing { get; set; }

		/// <summary> Whether to leave out the client meta header </summary>
		public bool? DisableMetaHeader { get; set; }

		/// <summary> Whether to sniff the cluster before the first request </summary>
		public bool? SniffOnStartup { get; set; }

		/// <summary> Whether to sniff the cluster when a node fails </summary>
		public bool? SniffOnConnectionFault { get; set; }

		/// <summary>
		/// The SHA-256 fingerprint of the certificate the server has to present. Takes precedence over
		/// <see cref="ElasticsearchLoggerOptions.CertificateFingerprint"/>.
		/// </summary>
		public string? CertificateFingerprint { get; set; }

		/// <summary> A proxy to connect through </summary>
		public Uri? Proxy { get; set; }

		/// <summary> The user name for <see cref="Proxy"/> </summary>
		public string? ProxyUsername { get; set; }

		/// <summary> The password for <see cref="Proxy"/> </summary>
		public string? ProxyPassword { get; set; }

		/// <summary>
		/// Accepted so a configuration section written for <c>Elastic.Transport.Extensions.DependencyInjection</c> binds, and ignored:
		/// this logger never writes the log of its own transport to <c>ILogger</c>, because a failing request would log into the logger
		/// that ships it.
		/// </summary>
		public bool? DisableLogging { get; set; }
	}
}
