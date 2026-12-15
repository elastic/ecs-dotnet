// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Collections;
using System.Reflection;
using Elastic.Transport;

namespace Elastic.Shippers.Tests;

/// <summary>
/// What a shipper built, read back from the object graph by type and not by member name, so that the tests survive a refactor of how a
/// shipper holds its transport. The shippers have no public way to get at the configuration they create.
/// </summary>
public sealed record TransportSnapshot(
	string Pool, string[] Nodes, string? Authentication, string? Proxy, string? ProxyUser, string? Fingerprint, bool DebugMode)
{
	public static TransportSnapshot Of(ITransportConfiguration c)
	{
		var pool = c.NodePool;
		var auth = c.Authentication ?? (pool as CloudNodePool)?.AuthenticationHeader;
		return new TransportSnapshot(
			pool.GetType().Name,
			pool.Nodes.Select(n => n.Uri.ToString()).ToArray(),
			auth is null ? null : auth.TryGetAuthorizationParameters(out var parameters) ? $"{auth.AuthScheme} {parameters}" : auth.AuthScheme,
			c.ProxyAddress,
			c.ProxyUsername,
			c.CertificateFingerprint,
			c.DisableDirectStreaming == true);
	}

	public static TransportSnapshot Of(object shipper) => Of(Find(shipper));

	/// <summary> The first <see cref="ITransportConfiguration"/> reachable from <paramref name="root"/> through the shipper's own types </summary>
	public static ITransportConfiguration Find(object root)
	{
		var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
		var queue = new Queue<(object Value, int Depth)>();
		queue.Enqueue((root, 0));
		while (queue.Count > 0)
		{
			var (value, depth) = queue.Dequeue();
			if (value is ITransportConfiguration found)
				return found;
			if (depth >= 12 || !seen.Add(value))
				continue;

			if (value is IEnumerable items && value is not string)
			{
				foreach (var item in items)
					if (item is not null)
						queue.Enqueue((item, depth + 1));
				continue;
			}

			var ns = value.GetType().Namespace ?? "";
			if (!(ns.StartsWith("Serilog", StringComparison.Ordinal) || ns.StartsWith("Elastic", StringComparison.Ordinal) || ns.StartsWith("NLog", StringComparison.Ordinal)))
				continue;

			for (var type = value.GetType(); type != null; type = type.BaseType)
				foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
					if (!field.FieldType.IsPrimitive && field.GetValue(value) is { } next)
						queue.Enqueue((next, depth + 1));
		}
		throw new InvalidOperationException($"No ITransportConfiguration is reachable from {root.GetType()}: a shipper moved its transport out of its own types");
	}
}
