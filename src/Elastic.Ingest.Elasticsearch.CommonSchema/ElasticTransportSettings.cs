// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;

namespace Elastic.Ingest.Elasticsearch.CommonSchema
{
	/// <summary> The kind of node pool to connect with </summary>
	public enum ElasticNodePoolKind
	{
		/// <summary>
		/// Not configured: a <see cref="CloudNodePool"/> when a cloud id is given (it wins over nodes), otherwise a single node when one is
		/// given (a <see cref="SniffingNodePool"/> when <see cref="ElasticTransportSettings.Sniffing"/> is <c>true</c>), a
		/// <see cref="SniffingNodePool"/> for several (a <see cref="StaticNodePool"/> when <see cref="ElasticTransportSettings.Sniffing"/> is
		/// <c>false</c>) and <c>http://localhost:9200</c> when nothing is
		/// </summary>
		Unknown = 0,
		/// <inheritdoc cref="SingleNodePool"/>
		SingleNode,
		/// <inheritdoc cref="SniffingNodePool"/>
		Sniffing,
		/// <inheritdoc cref="StaticNodePool"/>
		Static,
		/// <inheritdoc cref="StickyNodePool"/>
		Sticky,
		/// <inheritdoc cref="StickySniffingNodePool"/>
		StickySniffing,
		/// <inheritdoc cref="CloudNodePool"/>
		Cloud
	}

	/// <summary>
	/// Where and how the log shippers connect to Elasticsearch, and the one place that turns those settings into a
	/// <see cref="TransportConfigurationDescriptor"/>.
	/// <para>
	/// The setting names follow the configuration keys of <c>Elastic.Transport.Extensions.DependencyInjection</c>, so one section of
	/// configuration reads the same in both. <c>DisableLogging</c> is not a setting: a shipper never logs through <c>ILogger</c>, because
	/// a failing request would log into the logger that ships it.
	/// </para>
	/// </summary>
	public sealed class ElasticTransportSettings
	{
		/// <summary>
		/// Called when a node is taken out of rotation after a failure, and when one that was out answers again. It runs on the thread of
		/// the request that found out: it must return quickly and not block. See <see cref="Describe"/> for a one line description.
		/// </summary>
		public Action<NodeStateChange>? OnNodeStateChanged { get; set; }

		/// <summary> A one line description of <paramref name="change"/>, for the log a shipper keeps of its own failures </summary>
		public static string Describe(NodeStateChange change)
		{
			var uri = change.Node.Uri;
			return change.Kind == NodeStateChangeKind.MarkedDead
				? $"Elasticsearch node {uri} is out of rotation after {change.FailedAttempts} failed attempt(s), until {change.DeadUntil:O}"
				: $"Elasticsearch node {uri} is back in rotation after {change.FailedAttempts} failed attempt(s)";
		}

		/// <summary> A single node. Cannot be combined with <see cref="Nodes"/> </summary>
		public Uri? Uri { get; set; }

		/// <summary> The nodes of the cluster. Cannot be combined with <see cref="Uri"/> </summary>
		public Uri[]? Nodes { get; set; }

		/// <summary> An alias of <see cref="Nodes"/>, the name the Microsoft.Extensions.Logging and NLog configuration used first: set one of the two </summary>
		public Uri[]? NodeUris { get; set; }

		/// <summary>
		/// Accepted so that a configuration section shared with <c>Elastic.Transport.Extensions.DependencyInjection</c> binds, and ignored:
		/// a shipper cannot log through the logger it ships, see <see cref="OnNodeStateChanged"/> for node changes
		/// </summary>
		public bool? DisableLogging { get; set; }

		/// <summary> The kind of pool, see <see cref="ElasticNodePoolKind.Unknown"/> for the default </summary>
		public ElasticNodePoolKind NodePoolType { get; set; }

		/// <summary> <c>true</c> for a <see cref="SniffingNodePool"/>, <c>false</c> for a <see cref="StaticNodePool"/>, when <see cref="NodePoolType"/> is not set </summary>
		public bool? Sniffing { get; set; }

		/// <summary> The Elastic Cloud id, which wins over <see cref="Uri"/> and <see cref="Nodes"/>. Needs <see cref="ApiKey"/> or <see cref="Username"/> and <see cref="Password"/> </summary>
		public string? CloudId { get; set; }

		/// <summary> An API key. It wins over <see cref="Username"/> and <see cref="Password"/> when both are set </summary>
		public string? ApiKey { get; set; }

		/// <summary> The user name for basic authentication </summary>
		public string? Username { get; set; }

		/// <summary> The password for basic authentication </summary>
		public string? Password { get; set; }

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

		/// <summary> Whether to stop recording the audit trail of a request </summary>
		public bool? DisableAuditTrail { get; set; }

		/// <summary> Whether a failed request throws instead of returning the failed response </summary>
		public bool? ThrowExceptions { get; set; }

		/// <summary> Whether to leave out the client meta header </summary>
		public bool? DisableMetaHeader { get; set; }

		/// <summary> Whether to sniff the cluster before the first request </summary>
		public bool? SniffOnStartup { get; set; }

		/// <summary> Whether to sniff the cluster when a node fails </summary>
		public bool? SniffOnConnectionFault { get; set; }

		/// <summary> Turns on the debug mode of the transport </summary>
		public bool EnableDebugMode { get; set; }

		/// <summary> The SHA-256 fingerprint of the certificate the server has to present </summary>
		public string? CertificateFingerprint { get; set; }

		/// <summary> A proxy to connect through </summary>
		public Uri? Proxy { get; set; }

		/// <summary> The user name for <see cref="Proxy"/> </summary>
		public string? ProxyUsername { get; set; }

		/// <summary> The password for <see cref="Proxy"/> </summary>
		public string? ProxyPassword { get; set; }

		/// <summary> Replaces the request invoker of the transport </summary>
		public IRequestInvoker? RequestInvoker { get; set; }

		/// <summary> A shallow copy, for a caller that adjusts the settings without changing the original </summary>
		public ElasticTransportSettings Clone() => (ElasticTransportSettings)MemberwiseClone();

		/// <summary>
		/// Creates the node pool, or throws an <see cref="InvalidOperationException"/> when the settings contradict each other or lack
		/// what the pool needs
		/// </summary>
		public NodePool CreateNodePool()
		{
			if (NodeUris is { Length: > 0 } && Nodes is { Length: > 0 })
				throw new InvalidOperationException($"Both '{nameof(NodeUris)}' and '{nameof(Nodes)}' are set: they are the same key, use one of them");
			var listed = NodeUris is { Length: > 0 } ? NodeUris : Nodes;
			if (Uri != null && listed is { Length: > 0 })
				throw new InvalidOperationException($"Both '{nameof(Uri)}' and '{(ReferenceEquals(listed, NodeUris) ? nameof(NodeUris) : nameof(Nodes))}' are set: use one of them");

			var nodes = Uri != null ? [Uri] : listed ?? [];
			var kind = NodePoolType;
			if (Sniffing.HasValue && kind != ElasticNodePoolKind.Unknown && kind != ElasticNodePoolKind.Sniffing && kind != ElasticNodePoolKind.Static)
				throw new InvalidOperationException($"'{nameof(Sniffing)}' cannot be combined with the node pool kind '{kind}'");

			// a cloud id is the more specific setting: it wins over nodes that a base configuration may list
			if (kind == ElasticNodePoolKind.Unknown && !string.IsNullOrEmpty(CloudId))
				kind = ElasticNodePoolKind.Cloud;

			if (nodes.Length == 0 && kind != ElasticNodePoolKind.Cloud)
				return new SingleNodePool(new Uri("http://localhost:9200"));
			if (kind == ElasticNodePoolKind.SingleNode || kind == ElasticNodePoolKind.Unknown && nodes.Length == 1 && Sniffing != true)
				return new SingleNodePool(nodes[0]);

			switch (kind)
			{
				case ElasticNodePoolKind.Unknown:
					return Sniffing == false ? new StaticNodePool(nodes) : new SniffingNodePool(nodes);
				case ElasticNodePoolKind.Sniffing:
					if (Sniffing == false)
						throw new InvalidOperationException($"'{nameof(Sniffing)}' is false but the node pool kind is '{kind}'");
					return new SniffingNodePool(nodes);
				case ElasticNodePoolKind.Static:
					if (Sniffing == true)
						throw new InvalidOperationException($"'{nameof(Sniffing)}' is true but the node pool kind is '{kind}'");
					return new StaticNodePool(nodes);
				case ElasticNodePoolKind.Sticky:
					return new StickyNodePool(nodes);
				case ElasticNodePoolKind.Cloud:
					if (string.IsNullOrEmpty(CloudId))
						throw new InvalidOperationException($"Cloud {nameof(CloudNodePool)} requires '{nameof(CloudId)}' to be provided as well");
					if (!string.IsNullOrEmpty(ApiKey))
						return new CloudNodePool(CloudId!, new ApiKey(ApiKey!));
					if (!string.IsNullOrEmpty(Username) && !string.IsNullOrEmpty(Password))
						return new CloudNodePool(CloudId!, new BasicAuthentication(Username!, Password!));
					throw new InvalidOperationException(
						$"Cloud requires either '{nameof(ApiKey)}' or '{nameof(Username)}' and '{nameof(Password)}'");
				default:
					throw new InvalidOperationException($"Unrecognised node pool kind '{kind}' specified in the configuration.");
			}
		}

		/// <summary>
		/// Creates the configuration of a transport. The caller owns it: disposing it disposes the node pool and the request invoker
		/// </summary>
		public TransportConfigurationDescriptor CreateConfiguration()
		{
			var pool = CreateNodePool();
			var config = new TransportConfigurationDescriptor(pool, productRegistration: ElasticsearchProductRegistration.Default, invoker: RequestInvoker);

			// a cloud pool carries its own credentials
			if (pool is not CloudNodePool)
			{
				if (!string.IsNullOrEmpty(ApiKey))
					config.Authentication(new ApiKey(ApiKey!));
				else if (!string.IsNullOrEmpty(Username) && !string.IsNullOrEmpty(Password))
					config.Authentication(new BasicAuthentication(Username!, Password!));
			}

			if (OnNodeStateChanged != null)
				config.OnNodeStateChanged(OnNodeStateChanged);
			if (EnableDebugMode)
				config.EnableDebugMode();
			if (Proxy != null)
			{
				if (!string.IsNullOrEmpty(ProxyUsername) || !string.IsNullOrEmpty(ProxyPassword))
					config.Proxy(Proxy, ProxyUsername ?? string.Empty, ProxyPassword ?? string.Empty);
				else
					config.Proxy(Proxy);
			}
			if (!string.IsNullOrEmpty(CertificateFingerprint))
				config.CertificateFingerprint(CertificateFingerprint!);

			if (RequestTimeout.HasValue)
				config.RequestTimeout(RequestTimeout.Value);
			if (PingTimeout.HasValue)
				config.PingTimeout(PingTimeout.Value);
			if (DeadTimeout.HasValue)
				config.DeadTimeout(DeadTimeout.Value);
			if (MaxDeadTimeout.HasValue)
				config.MaxDeadTimeout(MaxDeadTimeout.Value);
			if (MaxRetryTimeout.HasValue)
				config.MaxRetryTimeout(MaxRetryTimeout.Value);
			if (DnsRefreshTimeout.HasValue)
				config.DnsRefreshTimeout(DnsRefreshTimeout.Value);
			if (SniffLifeSpan.HasValue)
				config.SniffLifeSpan(SniffLifeSpan.Value);
			if (MaximumRetries.HasValue)
				config.MaximumRetries(MaximumRetries.Value);
			if (ConnectionLimit.HasValue)
				config.ConnectionLimit(ConnectionLimit.Value);
			if (EnableHttpCompression.HasValue)
				config.EnableHttpCompression(EnableHttpCompression.Value);
			if (DisablePing.HasValue)
				config.DisablePing(DisablePing.Value);
			if (DisableAuditTrail.HasValue)
				config.DisableAuditTrail(DisableAuditTrail.Value);
			if (ThrowExceptions.HasValue)
				config.ThrowExceptions(ThrowExceptions.Value);
			if (DisableMetaHeader.HasValue)
				config.DisableMetaHeader(DisableMetaHeader.Value);
			if (SniffOnStartup.HasValue)
				config.SniffOnStartup(SniffOnStartup.Value);
			if (SniffOnConnectionFault.HasValue)
				config.SniffOnConnectionFault(SniffOnConnectionFault.Value);

			return config;
		}
	}
}
