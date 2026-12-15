// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Extensions.Configuration;

namespace Elastic.Ingest.Elasticsearch.CommonSchema
{
	/// <summary>
	/// Reads <see cref="ElasticTransportSettings"/> from an <see cref="IConfiguration"/> section by hand, key by key, with the keys and
	/// the errors of <c>Elastic.Transport.Extensions.DependencyInjection</c>, so one section reads the same in both. The binder of
	/// <c>Microsoft.Extensions.Configuration</c> uses reflection, which a trimmed or native AOT application cannot rely on, and it ignores a
	/// key it does not know, so a misspelled <c>RequestTimout</c> passes without a word. Here an unknown key is an error.
	/// <para>
	/// The binder of <c>ShipTo</c> in Elastic.Extensions.Logging stays lenient: configurations written for earlier versions bind as before.
	/// </para>
	/// </summary>
	public static class TransportSettingsConfiguration
	{
		private static readonly string[] TransportKeys =
		[
			"Uri", "Nodes", "CloudId", "ApiKey", "Username", "Password", "Sniffing", "RequestTimeout", "PingTimeout", "DeadTimeout", "MaxDeadTimeout",
			"MaxRetryTimeout", "DnsRefreshTimeout", "SniffLifeSpan", "MaximumRetries", "ConnectionLimit", "EnableHttpCompression", "DisableAuditTrail",
			"DisablePing", "DisableMetaHeader", "ThrowExceptions", "SniffOnStartup", "SniffOnConnectionFault", "CertificateFingerprint", "Proxy", "DisableLogging"
		];

		/// <summary> The keys of the shippers that the transport does not have: they are accepted too </summary>
		private static readonly string[] ShipperKeys = ["NodePoolType", "NodeUris", "ProxyUsername", "ProxyPassword", "EnableDebugMode"];

		/// <summary>
		/// Reads the settings of <paramref name="section"/>. Throws an <see cref="InvalidOperationException"/> for a key that is not known,
		/// a value that does not parse, <c>ApiKey</c> together with <c>Username</c> or <c>Password</c>, only one of <c>Username</c> and
		/// <c>Password</c>, and anything but exactly one of <c>CloudId</c>, <c>Uri</c> and <c>Nodes</c>.
		/// </summary>
		public static ElasticTransportSettings Read(IConfiguration section) => Read(section, null);

		/// <summary>
		/// As <see cref="Read(IConfiguration)"/>, for a section that holds more than the transport: <paramref name="additionalKeys"/> are keys of the shipper that are no
		/// transport settings, and are not errors.
		/// </summary>
		public static ElasticTransportSettings Read(IConfiguration section, IEnumerable<string>? additionalKeys)
		{
			var known = TransportKeys.Concat(ShipperKeys).Concat(additionalKeys ?? []).ToArray();
			var unknown = section.GetChildren().Select(c => c.Key).Where(k => !known.Contains(k, StringComparer.OrdinalIgnoreCase)).ToArray();
			if (unknown.Length > 0)
				throw new InvalidOperationException(
					$"The transport configuration at '{Path(section)}' has keys that the transport does not know: {string.Join(", ", unknown)}. The keys are: {string.Join(", ", known)}.");

			var apiKey = Text(section, "ApiKey");
			var username = Text(section, "Username");
			var password = Text(section, "Password");
			if (apiKey is not null && (username is not null || password is not null))
				throw new InvalidOperationException($"The transport configuration at '{Path(section)}' sets both ApiKey and Username/Password. Set one.");
			if ((username is null) != (password is null))
				throw new InvalidOperationException($"The transport configuration at '{Path(section)}' sets only one of Username and Password. Set both.");

			var cloudId = Text(section, "CloudId");
			var uri = Text(section, "Uri");
			var nodes = Uris(section, "Nodes");
			var nodeUris = Uris(section, "NodeUris");
			var chosen = (cloudId is not null ? 1 : 0) + (uri is not null ? 1 : 0) + (nodes.Length > 0 || nodeUris.Length > 0 ? 1 : 0);
			if (chosen != 1)
				throw new InvalidOperationException($"The transport configuration at '{Path(section)}' must set exactly one of CloudId, Uri and Nodes.");
			if (cloudId is not null && apiKey is null && username is null)
				throw new InvalidOperationException($"The transport configuration at '{Path(section)}' sets a CloudId, which needs an ApiKey or a Username and Password.");

			var kind = Enum(section, "NodePoolType") ?? ElasticNodePoolKind.Unknown;
			var settings = new ElasticTransportSettings
			{
				Uri = uri is null ? null : ParseUri(section, "Uri", uri),
				Nodes = nodes.Length > 0 ? nodes : null,
				NodeUris = nodeUris.Length > 0 ? nodeUris : null,
				CloudId = cloudId,
				ApiKey = apiKey,
				Username = username,
				Password = password,
				NodePoolType = kind,
				// as in the transport: several nodes are a static pool unless sniffing is asked for, and a cloud id does not read the key
				Sniffing = cloudId is not null ? null : Bool(section, "Sniffing") ?? (kind == ElasticNodePoolKind.Unknown ? false : null),
				RequestTimeout = Time(section, "RequestTimeout"),
				PingTimeout = Time(section, "PingTimeout"),
				DeadTimeout = Time(section, "DeadTimeout"),
				MaxDeadTimeout = Time(section, "MaxDeadTimeout"),
				MaxRetryTimeout = Time(section, "MaxRetryTimeout"),
				DnsRefreshTimeout = Time(section, "DnsRefreshTimeout"),
				SniffLifeSpan = Time(section, "SniffLifeSpan"),
				MaximumRetries = Int(section, "MaximumRetries"),
				ConnectionLimit = Int(section, "ConnectionLimit"),
				EnableHttpCompression = Bool(section, "EnableHttpCompression"),
				DisableAuditTrail = Bool(section, "DisableAuditTrail"),
				DisablePing = Bool(section, "DisablePing"),
				DisableMetaHeader = Bool(section, "DisableMetaHeader"),
				ThrowExceptions = Bool(section, "ThrowExceptions"),
				SniffOnStartup = Bool(section, "SniffOnStartup"),
				SniffOnConnectionFault = Bool(section, "SniffOnConnectionFault"),
				CertificateFingerprint = section["CertificateFingerprint"] is { Length: > 0 } fingerprint ? fingerprint : null,
				Proxy = section["Proxy"] is { Length: > 0 } proxy ? ParseUri(section, "Proxy", proxy) : null,
				ProxyUsername = section["ProxyUsername"],
				ProxyPassword = section["ProxyPassword"],
				EnableDebugMode = Bool(section, "EnableDebugMode") ?? false,
				DisableLogging = Bool(section, "DisableLogging")
			};
			return settings;
		}

		/// <summary> An empty value, as an environment variable that is set to nothing gives, is no value </summary>
		private static string? Text(IConfiguration section, string key) => section[key] is { Length: > 0 } value ? value : null;

		private static string Path(IConfiguration section) => section is IConfigurationSection s ? s.Path : "(root)";

		private static Uri[] Uris(IConfiguration section, string key) =>
			section.GetSection(key).GetChildren().Select(c => c.Value).Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => ParseUri(section, key, v!)).ToArray();

		private static Uri ParseUri(IConfiguration section, string key, string value) =>
			Uri.TryCreate(value, UriKind.Absolute, out var uri)
				? uri
				: throw new InvalidOperationException($"The transport configuration at '{Path(section)}' has '{value}' for {key}, which is not an absolute URI.");

		private static TimeSpan? Time(IConfiguration section, string key) =>
			section[key] is { Length: > 0 } value
				? TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out var time)
					? time
					: throw new InvalidOperationException($"The transport configuration at '{Path(section)}' has '{value}' for {key}, which is not a time span such as 00:00:30.")
				: null;

		private static int? Int(IConfiguration section, string key) =>
			section[key] is { Length: > 0 } value
				? int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
					? number
					: throw new InvalidOperationException($"The transport configuration at '{Path(section)}' has '{value}' for {key}, which is not a whole number.")
				: null;

		private static bool? Bool(IConfiguration section, string key) =>
			section[key] is { Length: > 0 } value
				? bool.TryParse(value, out var flag)
					? flag
					: throw new InvalidOperationException($"The transport configuration at '{Path(section)}' has '{value}' for {key}, which is not true or false.")
				: null;

		private static readonly (string Name, ElasticNodePoolKind Kind)[] Kinds =
		[
			("Unknown", ElasticNodePoolKind.Unknown), ("SingleNode", ElasticNodePoolKind.SingleNode), ("Sniffing", ElasticNodePoolKind.Sniffing),
			("Static", ElasticNodePoolKind.Static), ("Sticky", ElasticNodePoolKind.Sticky), ("StickySniffing", ElasticNodePoolKind.StickySniffing),
			("Cloud", ElasticNodePoolKind.Cloud)
		];

		private static ElasticNodePoolKind? Enum(IConfiguration section, string key)
		{
			if (section[key] is not { Length: > 0 } value)
				return null;
			foreach (var (name, kind) in Kinds)
				if (string.Equals(name, value, StringComparison.OrdinalIgnoreCase))
					return kind;
			throw new InvalidOperationException($"The transport configuration at '{Path(section)}' has '{value}' for {key}, which is not a node pool type.");
		}
	}
}
