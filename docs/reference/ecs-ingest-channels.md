---
applies_to:
  stack: ga
  serverless: ga
mapped_pages:
  - https://www.elastic.co/guide/en/ecs-logging/dotnet/current/ecs-ingest-channels.html
---

# ECS ingest channels [ecs-ingest-channels]

A specialization of [`Elastic.Ingest.Elasticsearch`](https://www.nuget.org/packages/Elastic.Ingest.Elasticsearch#readme-body-tab) that offers channel implementations that make it easy to write ECS formatted data to data streams, indices and wired streams, and bootstrap the target data streams/indices with ECS mappings and settings.

::::{note}
Use Elasticsearch 8.15 or later. The ECS 9 templates this package registers use the `synthetic_source_keep` mapping parameter, which an older cluster can refuse (one on 8.13.2 did). Where a cluster refuses it, the bootstrap registers the templates again without the parameter. That fallback is tested against a simulated cluster, not against a real Elasticsearch older than 8.15.
::::

## Installation [_installation_5]

Add a reference to the `Elastic.Ingest.Elasticsearch.CommonSchema` package:

```xml
<PackageReference Include="Elastic.Ingest.Elasticsearch.CommonSchema" Version="8.6.0" />
```


## Usage [_usage_5]

### EcsDataStreamChannel<TEvent> [_ecsdatastreamchanneltevent]

A channel that specializes to writing data with a timestamp to Elasticsearch data streams.

A channel can be created to push data to the `logs-dotnet-default` data stream.

```csharp
var dataStream = new DataStreamName("logs", "dotnet");
var channel = new EcsDataStreamChannel<EcsDocument>(
    new EcsDataStreamChannelOptions<EcsDocument>(transport, dataStream));
```

::::{tip}
Learn more about Elastic’s data stream naming convention in [this blog post](https://www.elastic.co/blog/an-introduction-to-the-elastic-data-stream-naming-scheme).
::::


We can now push data to Elasticsearch using the `EcsDataStreamChannel`

```csharp
var doc = new EcsDocument
{
    Timestamp = DateTimeOffset.Now,
    Message = "Hello World!",
};
channel.TryWrite(doc);
```


### EcsIndexChannel<TEvent> [_ecsindexchanneltevent]

A channel that specializes in writing catalog data to Elastic indices.

We can create an `EcsIndexChannel<>` to push `EcsDocument` (or subclassed) instances.

```csharp
var options = new EcsIndexChannelOptions<CatalogDocument>(transport, "catalog-data-{0:yyyy.MM.dd}")
{
    // Id = c => c.Id,
    Timestamp = c => c.Timestamp
};
var channel = new EcsIndexChannel<CatalogDocument>(options);
```

Now we can push data using:

```csharp
var doc = new CatalogDocument
{
    Created = date,
    Title = "Hello World!",
    Id = "hello-world"
};
channel.TryWrite(doc);
```

This will push data to `catalog-data-2023.01.1` because the `Timestamp` function yields the document's `Timestamp` to the index format.

The index format can also simply be a fixed string to write to an Elasticsearch alias/index.

When an `Id` function is given the document is written with an `index` operation and that id, otherwise with `create`.

To write to a write alias that Elasticsearch rolls over, give the name as it is (no placeholder) and set `isWriteAlias`. The alias and its first index have to exist, the channel does not create them:

```csharp
var options = new EcsIndexChannelOptions<CatalogDocument>(transport, "catalog-data", isWriteAlias: true);
```


### EcsWiredStreamChannel<TEvent> [_ecswiredstreamchanneltevent]

A channel that writes ECS documents to the Elasticsearch wired streams. Wired streams are in preview. Elasticsearch manages a wired stream, so nothing is bootstrapped and the documents are written with `create`.

```csharp
var channel = new EcsWiredStreamChannel<EcsDocument>(
    new EcsWiredStreamChannelOptions<EcsDocument>(transport, WiredStreamIngestEndpoint.LogsEcs));
```

`logs.ecs` (the default) keeps the ECS field names as they are and needs Elasticsearch 9.4 or later, or serverless. `logs.otel` is for OpenTelemetry field names. `logs` normalises documents to OpenTelemetry on 9.2 and 9.3, ECS documents included. A classic data stream with `EcsDataStreamChannel` is the better choice where you do not need a wired stream.


## Bootstrapping target datastream or index [_bootstrapping_target_datastream_or_index]

Optionally the target data stream or index can be bootstrapped using the following.

```csharp
var options = new EcsDataStreamChannelOptions<EcsDocument>(transport, dataStream)
{
    IlmPolicy = "7-days-default",
    BootstrapMethod = BootstrapMethod.Failure
};
var channel = new EcsDataStreamChannel<EcsDocument>(options);
```

The channel bootstraps itself before its first export. The default is `BootstrapMethod.None`, which writes nothing.

This will bootstrap:

* Set up component templates for all ECS fieldsets
* reference: {{ecs-ref}}/ecs-field-reference.html
* templates: [https://github.com/elastic/ecs/tree/main/generated/elasticsearch/composable/component](https://github.com/elastic/ecs/tree/main/generated/elasticsearch/composable/component)
* Create a special `*-settings` component template for the datastream/indices that sets up ILM.
* Set up an [index template](docs-content://manage-data/data-store/templates.md) for the target data streams or indices.

If the index template already exists no further bootstrapping will occur.

Just like `Elastic.Ingest.Elasticsearch` the channel is aware that `logs` and `metrics` have default component templates and ensures the new index tempate references them.


## Disk spool [_disk_spool]

A channel keeps its events in memory, so a crash or a long Elasticsearch outage loses them. `SpoolSettings` gives the buffer of a channel a durable disk spool: a batch is written to a directory before it is sent, and a batch that failed is sent after the next start. It is off until a directory is set and delivers at least once.

```csharp
var options = new EcsDataStreamChannelOptions<EcsDocument>(transport, dataStream);
new SpoolSettings { Directory = "/var/lib/myapp/spool/logs" }.Apply(options.BufferOptions);
var channel = new EcsDataStreamChannel<EcsDocument>(options);
```

See [disk spooling](disk-spooling.md) for the options and what the spool guarantees.


## Shutting down [_shutting_down]

Disposing a channel is not a flush. `ChannelShutdown.DrainAndDispose` waits, bounded, for what the channel accepted to be exported, disposes the channel and then the configuration of the transport you give it (`null` for a transport that is yours). With a spool the wait is ten seconds (`SpoolSettings.DefaultDrainWait`) unless you pass `drainMaxWait`: what is still on disk is sent by the next start, so there is no reason to wait for a cluster that is down.

```csharp
ChannelShutdown.DrainAndDispose(channel, null, e => Console.Error.WriteLine(e), drainMaxWait: TimeSpan.FromSeconds(5));
```
