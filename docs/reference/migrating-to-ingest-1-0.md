---
applies_to:
  stack: ga
  serverless: ga
---

# Migrating to Elastic.Ingest 1.0 and Elastic.Transport 2.0

The shippers and `Elastic.Ingest.Elasticsearch.CommonSchema` moved to `Elastic.Ingest.Elasticsearch` 1.0 and `Elastic.Transport` 2.0. This is a breaking release. Using a shipper through configuration needs no change; code that builds channels or configures them does. The current packages build on `Elastic.Ingest.Elasticsearch` 1.2.0 and `Elastic.Transport` 2.2.0; [what 1.1 and 1.2 add](#since-1-0) is at the end of this page and needs no migration.

## API changes

| Before | Now |
|---|---|
| `EcsDataStreamChannel<T>` / `EcsIndexChannel<T>` derive from `DataStreamChannel<T>` / `IndexChannel<T>` | They derive from `IngestChannel<T>` |
| `new DataStreamChannelOptions<T>(transport) { DataStream = ... }` | `new EcsDataStreamChannelOptions<T>(transport, dataStreamName) { IlmPolicy, BootstrapMethod, BufferOptions, ... }` |
| `new IndexChannelOptions<T>(transport) { IndexFormat, TimestampLookup, BulkOperationIdLookup, IndexOffset }` | `new EcsIndexChannelOptions<T>(transport, indexFormat) { IndexOffset, Id, Timestamp, IlmPolicy, BootstrapMethod, ... }` |
| `channel.BootstrapElasticsearch[Async](method, ilmPolicy)` | Removed. Set `BootstrapMethod` and `IlmPolicy` on the options. The channel bootstraps before its first export |
| `ElasticsearchChannelOptionsBase<T>` | `IngestChannelOptionsBase<T>` |
| Serilog `ElasticsearchSinkOptions.ConfigureChannel`: `Action<DataStreamChannelOptions<T>>` | `Action<IngestChannelOptions<T>>` |
| NLog `IndexOperation` (an enum) | Obsolete `string`, ignored, a warning is logged when set |
| BenchmarkDotNet `ChannelOptionsCallback` | Takes `IngestChannelOptions<T>` |
| `Elastic.Extensions.Logging.Options.NodePoolType` and `NLog.Targets.ElasticPoolType` | Removed. Both use `Elastic.Ingest.Elasticsearch.CommonSchema.ElasticNodePoolKind`, which has the same member names. The NLog `NodePoolType` property keeps its name, so appsettings values and NLog attributes bind as before |
| `ElasticsearchLoggerOptions.ShipTo` of type `ShipToOptions` | `ElasticTransportSettings`, the type the other shippers use. It has the same property names (`NodeUris`, `Nodes`, `Uri`, `NodePoolType`, ...), so the `Logging:Elasticsearch:ShipTo` section binds unchanged. `ToTransportSettings()` returns a copy with the top level `CertificateFingerprint` as the fallback |

The full public API diff is in `api/`.

## Behaviour changes

* **Bootstrap.** Constructing a shipper no longer waits for, or starts a background task for, the bootstrap. The channel bootstraps before its first export. A failed bootstrap is reported through the failure callback. `BootstrapMethod.None` (the default) writes nothing.
* **Template names.** The template is named `<name>-<ECS version>`. An existing versioned or unversioned template of the same name is respected, so upgrading never creates a second template over the same pattern.
* **ILM.** The `{name}-settings` component template sets `index.lifecycle.name`. On serverless it is written empty.
* **Operation mode.** `OperationMode` is gone. A document with an id is written with `index`, otherwise with `create`.
* **Index offset.** `null` uses the local offset, any other value converts the timestamp to that offset.
* **Retries.** `Elastic.Transport` retries and marks nodes dead inside one request. The channel retries a whole bulk request on 429 and 503, `ExportMaxRetries` times. An export that throws is not retried unless `BufferOptions.ExportRetryOnException` is set; its events are reported through the failure callback.
* **Dispose.** Disposing a shipper first waits for the buffered events to drain, bounded, then abandons what is left. Abandoned events are reported to `SelfLog` (Serilog) or `InternalLogger` (NLog).
* **Node health.** Transport node state changes (marked dead, recovered) are written to `SelfLog`, `InternalLogger` or `Debug.WriteLine`. `ElasticTransportSettings.OnNodeStateChanged` is available for your own handler; it runs on the request thread, so keep it short.
* **Transport defaults.** The connection limit is no longer capped at 80, and the transport settings are locked after the first request.
* **Test clusters.** Use Elasticsearch 9.6 or later with `Elastic.Clients.Elasticsearch` 9.6 or later; earlier client versions throw a `TypeLoadException` on Transport 2.0.
* **One rule for the transport settings.** Serilog, NLog, `Elastic.Extensions.Logging` and the BenchmarkDotNet exporter build their transport through `ElasticTransportSettings`, so they agree where they used to differ. A cloud id wins over nodes (set one of them). An API key wins over a username and password (leave the username and password out to be sure which is used). One node is a single-node pool, unless sniffing is on, which gives a sniffing pool even for one node. What changed for whom:
  * Serilog: one node is a single-node pool (it was a static pool); `ElasticCloud(endpoint, cloudId, ...)` with both no longer throws, the cloud id is used; a cloud id without credentials throws an `InvalidOperationException` (it was an `ArgumentException`).
  * NLog and `Elastic.Extensions.Logging`: with an API key and a username and password both set on a node pool, the API key is used (it was the username and password); with nodes and a cloud id both set, the cloud id is used (it was the nodes); `Sniffing: true` with one node is a sniffing pool.
  * BenchmarkDotNet exporter: `Username` and `Password` (or `ApiKey`) are applied to a node pool too, they were only used with a cloud id; a cloud id without credentials throws an `InvalidOperationException` (it was an `Exception`).

## What 1.1 and 1.2 add [since-1-0]

None of this changes existing code. A shipper behaves as before until you use it.

* **Disk spool** (Ingest 1.2, `Elastic.Channels.DiskSpooling`). The Serilog sink, the NLog target and the Microsoft.Extensions.Logging provider can write each batch to a directory before sending it, so a crash or an Elasticsearch outage that outlasts the retries does not lose it. It is off until a directory is set. See [disk spooling](disk-spooling.md).
* **Shutdown with a spool waits at most ten seconds** for the events in flight (`DrainWait`), because what is on disk is sent by the next start. Without a spool the shutdown behaves as described under Dispose above.
* **Transport 2.1 and 2.2** add to the transport only: a way for a wrapper package to extend the configuration keys (2.1) and `PostData.ReadOnlySequence` (2.2). The shippers need Transport 2.2 because Ingest 1.2 does.

Ingest 1.1 added a strict channel options reader and `AddIngestChannel(IConfiguration)`, and 1.2 added a channel for the Elastic Agent HTTP endpoint input. The shippers use neither: they are for code that builds its own channels with `Elastic.Ingest.Elasticsearch`.
