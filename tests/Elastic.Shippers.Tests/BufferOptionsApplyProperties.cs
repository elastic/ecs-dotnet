// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Threading.Channels;
using AwesomeAssertions;
using CsCheck;
using Elastic.Channels;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

public class BufferOptionsApplyProperties
{
	private static Gen<T?> Maybe<T>(Gen<T> gen) where T : struct => Gen.OneOf(gen.Select(x => (T?)x), Gen.Const((T?)null));

	[Test, Timeout(60_000)]
	public void ASettingThatIsGivenLandsAndOneThatIsNotKeepsItsDefault(CancellationToken cancellationToken) =>
		Gen.Select(Maybe(Gen.Int[0, 9]), Maybe(Gen.Int[1, 9]), Maybe(Gen.Int[1, 999]), Maybe(Gen.Int[1, 999]), Maybe(Gen.Int[1, 600]), Maybe(Gen.Enum<BoundedChannelFullMode>()),
				(retries, concurrency, inbound, outbound, lifetime, mode) => (retries, concurrency, inbound, outbound, lifetime, mode))
			.Sample(t =>
			{
				var given = new BufferOptions();
				var defaults = new BufferOptions();

				given.Apply(t.retries, t.concurrency, t.inbound, t.outbound, t.lifetime is { } s ? TimeSpan.FromSeconds(s) : null, t.mode);

				return given.ExportMaxRetries == (t.retries ?? defaults.ExportMaxRetries)
					&& given.ExportMaxConcurrency == (t.concurrency ?? defaults.ExportMaxConcurrency)
					&& given.InboundBufferMaxSize == (t.inbound ?? defaults.InboundBufferMaxSize)
					&& given.OutboundBufferMaxSize == (t.outbound ?? defaults.OutboundBufferMaxSize)
					&& given.OutboundBufferMaxLifetime == (t.lifetime is { } l ? TimeSpan.FromSeconds(l) : defaults.OutboundBufferMaxLifetime)
					&& given.BoundedChannelFullMode == (t.mode ?? defaults.BoundedChannelFullMode);
			});
}
