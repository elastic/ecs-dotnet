// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using CsCheck;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Transport;
using AwesomeAssertions;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary> The node pool rules of <see cref="ElasticTransportSettings"/>, over every combination of the settings that pick a pool </summary>
public class ElasticTransportSettingsProperties
{
	private const string CloudId = "name:ZXUtY2VudHJhbC0xLmF3cy5jbG91ZC5lcy5pbzo0NDMkYWJjJGRlZg==";

	private static Gen<T?> Maybe<T>(Gen<T> gen) where T : struct => Gen.OneOf(gen.Select(x => (T?)x), Gen.Const((T?)null));

	private sealed record Input(
		bool HasUri, int NodeCount, ElasticNodePoolKind Kind, bool? Sniffing, bool HasCloudId, bool HasApiKey, bool HasUser, bool HasPassword);

	private static readonly Gen<Input> Inputs = Gen.Select(
		Gen.Bool, Gen.Int[0, 3], Gen.Enum<ElasticNodePoolKind>(), Maybe(Gen.Bool), Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool,
		(uri, nodes, kind, sniffing, cloudId, apiKey, user, password) => new Input(uri, nodes, kind, sniffing, cloudId, apiKey, user, password));

	private static Uri[] NodesOf(int count) => Enumerable.Range(1, count).Select(i => new Uri($"http://node{i}:9200")).ToArray();

	private static ElasticTransportSettings ToSettings(Input i) => new()
	{
		Uri = i.HasUri ? new Uri("http://single:9200") : null,
		Nodes = i.NodeCount == 0 ? null : NodesOf(i.NodeCount),
		NodePoolType = i.Kind,
		Sniffing = i.Sniffing,
		CloudId = i.HasCloudId ? CloudId : null,
		ApiKey = i.HasApiKey ? "key" : null,
		Username = i.HasUser ? "user" : null,
		Password = i.HasPassword ? "pass" : null
	};

	/// <summary> What the rules say, written out on their own: a pool type, or null for an error </summary>
	private static Type? Expected(Input i)
	{
		var nodes = i.HasUri ? 1 : i.NodeCount;
		if (i.HasUri && i.NodeCount > 0)
			return null;
		if (i.Sniffing.HasValue && i.Kind is not (ElasticNodePoolKind.Unknown or ElasticNodePoolKind.Sniffing or ElasticNodePoolKind.Static))
			return null;

		var kind = i.Kind == ElasticNodePoolKind.Unknown && i.HasCloudId ? ElasticNodePoolKind.Cloud : i.Kind;
		if (nodes == 0 && kind != ElasticNodePoolKind.Cloud)
			return typeof(SingleNodePool);
		if (kind == ElasticNodePoolKind.SingleNode || kind == ElasticNodePoolKind.Unknown && nodes == 1 && i.Sniffing != true)
			return typeof(SingleNodePool);

		return kind switch
		{
			ElasticNodePoolKind.Unknown => i.Sniffing == false ? typeof(StaticNodePool) : typeof(SniffingNodePool),
			ElasticNodePoolKind.Sniffing => i.Sniffing == false ? null : typeof(SniffingNodePool),
			ElasticNodePoolKind.Static => i.Sniffing == true ? null : typeof(StaticNodePool),
			ElasticNodePoolKind.Sticky => typeof(StickyNodePool),
			ElasticNodePoolKind.Cloud => i.HasCloudId && (i.HasApiKey || i is { HasUser: true, HasPassword: true }) ? typeof(CloudNodePool) : null,
			_ => null // StickySniffing has no pool here
		};
	}

	[Test]
	public void TheNodePoolIsWhatTheRulesSay() =>
		Inputs.Sample(i =>
		{
			var expected = Expected(i);
			var settings = ToSettings(i);
			if (expected is null)
				return FluentActions.Invoking(() => settings.CreateNodePool()).Should().Throw<InvalidOperationException>().Which is not null;

			return settings.CreateNodePool().GetType() == expected;
		});

	[Test]
	public void NothingButAnInvalidOperationEscapes() =>
		Inputs.Sample(i =>
		{
			try
			{
				return ToSettings(i).CreateNodePool() is not null;
			}
			catch (InvalidOperationException)
			{
				return true;
			}
		});

	/// <summary> The node pool code the logger provider carried before the settings class, as the reference for "no behaviour change" </summary>
	private static Type? Before(ElasticNodePoolKind type, int nodeCount, bool cloudId, bool apiKey, bool user, bool password)
	{
		var nodeUris = NodesOf(nodeCount);
		if (nodeUris.Length == 0 && type != ElasticNodePoolKind.Cloud)
			return typeof(SingleNodePool);
		if (type == ElasticNodePoolKind.SingleNode || type == ElasticNodePoolKind.Unknown && nodeUris.Length == 1)
			return typeof(SingleNodePool);

		switch (type)
		{
			case ElasticNodePoolKind.Unknown:
			case ElasticNodePoolKind.Sniffing:
				return typeof(SniffingNodePool);
			case ElasticNodePoolKind.Static:
				return typeof(StaticNodePool);
			case ElasticNodePoolKind.Sticky:
				return typeof(StickyNodePool);
			case ElasticNodePoolKind.Cloud:
				if (!cloudId)
					return null;
				if (apiKey || user && password)
					return typeof(CloudNodePool);
				return null;
			default:
				return null;
		}
	}

	[Test]
	public void ShipToPicksTheSamePoolAsTheCodeBeforeTheSettingsClass() =>
		Gen.Select(Gen.Enum<ElasticNodePoolKind>(), Gen.Int[0, 3], Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool, (type, nodes, cloudId, apiKey, user, password) => (type, nodes, cloudId, apiKey, user, password))
			// the documented changes: a cloud id with no pool type selects the cloud pool, whatever nodes are listed
			.Where(t => !(t.type == ElasticNodePoolKind.Unknown && t.cloudId))
			.Sample(t =>
			{
				var options = new ElasticsearchLoggerOptions
				{
					ShipTo = new ElasticTransportSettings
					{
						NodePoolType = t.type,
						NodeUris = t.nodes == 0 ? null : NodesOf(t.nodes),
						CloudId = t.cloudId ? CloudId : null,
						ApiKey = t.apiKey ? "key" : null,
						Username = t.user ? "user" : null,
						Password = t.password ? "pass" : null
					}
				};
				var expected = Before(t.type, t.nodes, t.cloudId, t.apiKey, t.user, t.password);
				if (expected is null)
					return FluentActions.Invoking(() => options.ToTransportSettings().CreateNodePool()).Should().Throw<InvalidOperationException>().Which is not null;

				return options.ToTransportSettings().CreateNodePool().GetType() == expected;
			});

	[Test]
	public void EverySettingTheCallerGivesReachesTheConfiguration() =>
		Gen.Select(
			Maybe(Gen.Int[1, 600]), Maybe(Gen.Int[1, 600]), Maybe(Gen.Int[1, 600]), Maybe(Gen.Int[0, 9]), Maybe(Gen.Int[1, 99]),
			Maybe(Gen.Bool), Maybe(Gen.Bool), Maybe(Gen.Bool),
			(request, ping, dead, retries, limit, compression, disablePing, metaHeader) => (request, ping, dead, retries, limit, compression, disablePing, metaHeader))
			.Sample(t =>
			{
				var settings = new ElasticTransportSettings
				{
					RequestTimeout = t.request is { } r ? TimeSpan.FromSeconds(r) : null,
					PingTimeout = t.ping is { } p ? TimeSpan.FromSeconds(p) : null,
					DeadTimeout = t.dead is { } d ? TimeSpan.FromSeconds(d) : null,
					MaximumRetries = t.retries,
					ConnectionLimit = t.limit,
					EnableHttpCompression = t.compression,
					DisablePing = t.disablePing,
					DisableMetaHeader = t.metaHeader
				};
				var defaults = new ElasticTransportSettings();
				using var config = settings.CreateConfiguration();
				using var baseline = defaults.CreateConfiguration();
				ITransportConfiguration c = config, b = baseline;

				// a setting that is given wins, one that is not given leaves the default of the transport
				return c.RequestTimeout == (settings.RequestTimeout ?? b.RequestTimeout)
					&& c.PingTimeout == (settings.PingTimeout ?? b.PingTimeout)
					&& c.DeadTimeout == (settings.DeadTimeout ?? b.DeadTimeout)
					&& c.MaxRetries == (settings.MaximumRetries ?? b.MaxRetries)
					&& c.ConnectionLimit == (settings.ConnectionLimit ?? b.ConnectionLimit)
					&& c.EnableHttpCompression == (settings.EnableHttpCompression ?? b.EnableHttpCompression)
					&& c.DisablePings == (settings.DisablePing ?? b.DisablePings)
					&& c.DisableMetaHeader == (settings.DisableMetaHeader ?? b.DisableMetaHeader);
			});
}
