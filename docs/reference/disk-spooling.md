---
applies_to:
  stack: ga
  serverless: ga
---

# Disk spooling [disk-spooling]

A data shipper keeps the events it has not sent yet in memory. A crash of the process, or an Elasticsearch outage that lasts longer than the retries, loses them. With a disk spool the shipper writes each batch to a directory before it sends it, and removes it once Elasticsearch has accepted it. A batch that could not be sent stays on disk, and the next start of the application sends it.

The spool comes from [`Elastic.Channels.DiskSpooling`](https://github.com/elastic/elastic-ingest-dotnet/blob/main/src/Elastic.Channels.DiskSpooling/README.md), part of `Elastic.Ingest.Elasticsearch`. This page covers how to switch it on in the shippers and what it means for them. The upstream page describes the spool itself: the file format, recovery, the dead letter queue, the metrics.

## When to use it

Use a spool when losing the logs of a crash, or of an outage, is worse than the cost of writing every batch to disk. Skip it when the logs can be written to a file instead: a file written with one of the [formatters](_formatters.md) and shipped by {{agent}} or {{filebeat}} is durable without any of the points on this page (see [Get started](setup.md)).

The spool is off until a directory is set. It is available in:

* the Serilog sink, [`Elastic.Serilog.Sinks`](serilog-data-shipper.md)
* the NLog target, `Elastic.NLog.Targets`
* the Microsoft.Extensions.Logging provider, [`Elastic.Extensions.Logging`](extensions-logging-data-shipper.md)
* your own [ECS ingest channel](ecs-ingest-channels.md)

The BenchmarkDotNet exporter has no spool. It sends one batch when the benchmarks end, and can [write a file](benchmark-dotnet-data-shipper.md) instead.

## Switch it on

Setting a directory is enough. Every other option has a default.

::::{tab-set}

:::{tab-item} Serilog, code
```csharp
Log.Logger = new LoggerConfiguration()
	.WriteTo.Elasticsearch(new[] { new Uri("http://localhost:9200") }, opts =>
	{
		opts.Spool = new SpoolSettings
		{
			Directory = "/var/lib/myapp/spool/logs",
			MaxBytes = 512L * 1024 * 1024,
			FullMode = SpoolFullMode.DropOldest
		};
	})
	.CreateLogger();
```

`SpoolSettings` is in `Elastic.Ingest.Elasticsearch.CommonSchema`, `SpoolFullMode` and `SpoolDurability` in `Elastic.Channels.DiskSpooling`.
:::

:::{tab-item} Serilog, appsettings
With the section form of the sink, the keys are those of `SpoolSettings`, prefixed with `Spool`:

```json
{
  "Serilog": {
    "Using": [ "Elastic.Serilog.Sinks" ],
    "WriteTo": [
      {
        "Name": "Elasticsearch",
        "Args": {
          "settings": {
            "Nodes": [ "http://localhost:9200" ],
            "SpoolDirectory": "/var/lib/myapp/spool/logs",
            "SpoolMaxBytes": 536870912,
            "SpoolFullMode": "DropOldest",
            "SpoolMaxAge": "06:00:00"
          }
        }
      }
    ]
  }
}
```

The two long overloads, `WriteTo.Elasticsearch(BootstrapMethod, nodes, ...)` and `WriteTo.ElasticCloud(BootstrapMethod, ...)`, take the same settings as the arguments `spoolDirectory`, `spoolMaxBytes`, `spoolDurability`, `spoolFullMode`, `spoolMaxAge` and `spoolDrainWait`. In `Args` always give `bootstrapMethod` next to them: without it Serilog picks the overload that takes only `nodes`, which ignores the arguments it does not know, and the spool is silently off.
:::

:::{tab-item} NLog
```xml
<target xsi:type="Elasticsearch" name="elastic" nodeUris="http://localhost:9200"
        SpoolDirectory="/var/lib/myapp/spool/logs"
        SpoolMaxBytes="536870912"
        SpoolFullMode="DropOldest"
        SpoolMaxAgeSeconds="21600"
        SpoolDrainWaitSeconds="5" />
```
:::

:::{tab-item} Microsoft.Extensions.Logging
```json
{
  "Logging": {
    "Elasticsearch": {
      "ShipTo": { "NodeUris": [ "http://localhost:9200" ] },
      "Spool": {
        "Directory": "/var/lib/myapp/spool/logs",
        "MaxBytes": 536870912,
        "FullMode": "DropOldest",
        "MaxAge": "06:00:00",
        "DrainWait": "00:00:05"
      }
    }
  }
}
```

In code it is `ElasticsearchLoggerOptions.Spool`, a `SpoolSettings`.
:::

::::

## Options

| Setting | Default | `SpoolSettings` property, and the key under `Logging:Elasticsearch:Spool` | Serilog section key and argument | NLog attribute |
|---|---|---|---|---|
| Directory the spool keeps its files in. Empty: no spool | none | `Directory` | `SpoolDirectory`, `spoolDirectory` | `SpoolDirectory` |
| The most the directory holds, in bytes. At least twice the segment size (64 MiB) | 2 GiB | `MaxBytes` | `SpoolMaxBytes`, `spoolMaxBytes` | `SpoolMaxBytes` |
| What a batch survives: `OsBuffered`, `FsyncInterval`, `FsyncPerBatch` | `FsyncInterval` | `Durability` | `SpoolDurability`, `spoolDurability` | `SpoolDurability` |
| What happens when the directory is full: `Wait`, `DropNewest`, `DropOldest` | `Wait` | `FullMode` | `SpoolFullMode`, `spoolFullMode` | `SpoolFullMode` |
| A batch that waited longer than this is not sent | none | `MaxAge` (a time span such as `06:00:00`) | `SpoolMaxAge`, `spoolMaxAge` (a time span) | `SpoolMaxAgeSeconds` (seconds) |
| The longest a shutdown waits for the events in flight | 10 seconds | `DrainWait` (a time span) | `SpoolDrainWait`, `spoolDrainWait` (a time span) | `SpoolDrainWaitSeconds` (seconds) |

In an NLog attribute a number that is zero or negative means the default. The NLog `SpoolDirectory` is a layout, rendered once when the target starts, so `${basedir}/spool` and `${environment:HOME}/spool` work.

## What it guarantees

* **At least once.** A batch is on disk before it is sent and leaves the disk when every document in it has reached an end: accepted, rejected, out of retries or expired. After a crash the spool sends again what it cannot prove was accepted, so some documents can arrive twice. Give the documents an `_id` and write with `create` (an [index channel](ecs-ingest-channels.md) with an `Id` function), or accept the duplicates in a data stream, where they are separate documents.
* **One directory belongs to one shipper in one process.** A second spool on the same directory, in this process or another, does not open: that shipper sends from memory, as without a spool, and the error goes to the diagnostics of the shipper (`SelfLog` for Serilog, the `InternalLogger` for NLog; the Microsoft.Extensions.Logging provider reports nothing). Give each shipper its own directory.
* **Bounded.** `MaxBytes` is a hard limit for the directory. When it is full, `FullMode` decides: `Wait` pushes back on the shipper, `DropNewest` sends the batch from memory only, so it is not durable, and `DropOldest` evicts the oldest segments that nobody is sending.
* **A restart needs nothing.** The shipper reads the directory when it is created, and sends what an earlier run left, in the order it was written, without writing it again. A batch is sent to the data stream or index it was written for, even when you have changed the configuration since.
* **A failed batch stays.** A request that fails does not end its events: the batch stays on disk and is sent again. After two failed requests in a row (the default) the spool stops sending and lets one batch through now and then, until the cluster answers.
* **Not guaranteed:** events that were still in memory at the time of a crash: what the buffers held, up to one `OutboundBufferMaxLifetime` of events plus the inbound buffer. A document that Elasticsearch rejects, for a mapping conflict for instance, is not retried.

`MaxAge` drops batches that have waited too long, which keeps a restart after a long outage from sending a day old backlog. It is off by default.

### What `Durability` costs

The spool package reports these costs for appending one batch of 1000 records (200 KB) on the real file system of an Apple silicon laptop. They are the package's own figures from its README, not measured for the shippers, and they move with the disk:

| `Durability` | A batch survives | Cost of an append |
|---|---|---|
| `OsBuffered` | a crash of the process | 35 µs |
| `FsyncInterval` (default) | a crash of the machine, except the last second | 137 µs |
| `FsyncPerBatch` | a crash of the machine | 3.5 ms |

The same README measured a channel against a local server that answers at once: throughput with a spool was about two thirds lower than without (about 2.3 million events per second against 0.66 to 0.79 million, one run each). Against a real cluster the exports are the limit, not the disk. Measure on your own disk.

### Shutdown and `DrainWait`

Disposing a shipper waits for the events in flight. Without a spool, a failed request ends its events, so the wait is short. With a spool a failed request ends nothing, the batch stays on disk, and the wait would last the request timeout times the number of exports: many minutes while the cluster is down. So a shipper with a spool waits at most `DrainWait`, 10 seconds by default, and leaves the rest on disk for the next start. Raise it when a shutdown should try harder to deliver, lower it when a quick exit matters more.

## Options that are only in code

The dead letter queue (what the server rejected, and what ran out of retries), a disk budget shared between spools, the file system and the clock are options of `DiskSpoolOptions` and have no setting in the configuration. Set them on the buffer of the channel, in `ConfigureChannel` (Serilog, NLog) or an `IChannelSetup` (Microsoft.Extensions.Logging):

```csharp
.WriteTo.Elasticsearch(new[] { new Uri("http://localhost:9200") }, opts =>
{
	opts.ConfigureChannel = channel => channel.BufferOptions.Spool = new DiskSpool(new DiskSpoolOptions
	{
		Directory = "/var/lib/myapp/spool/logs",
		DeadLetterOn = DeadLetterReason.Rejected | DeadLetterReason.Exhausted | DeadLetterReason.Expired
	});
})
```

A spool set this way wins over the settings in the configuration. See the [upstream page](https://github.com/elastic/elastic-ingest-dotnet/blob/main/src/Elastic.Channels.DiskSpooling/README.md) for the dead letter queue and the shared budget.

## Use it with an ECS channel

When you create an [ECS ingest channel](ecs-ingest-channels.md) yourself, give its buffer a spool with the same settings the shippers use, and shut it down with `ChannelShutdown`, which waits for `DrainWait` by default when there is a spool:

```csharp
var options = new EcsDataStreamChannelOptions<EcsDocument>(transport, new DataStreamName("logs", "dotnet"));
new SpoolSettings { Directory = "/var/lib/myapp/spool/logs" }.Apply(options.BufferOptions);
var channel = new EcsDataStreamChannel<EcsDocument>(options);

// ... channel.TryWrite(document) ...

ChannelShutdown.DrainAndDispose(channel, null, e => Console.Error.WriteLine(e));
```

`Apply` leaves a spool that the buffer already has alone. For every option of the spool, set `options.BufferOptions.Spool = new DiskSpool(new DiskSpoolOptions { ... })` instead. The channel owns the spool and closes it when it is disposed.

## Things to know

* **Microsoft.Extensions.Logging uses the channel's serializer with a spool.** The provider's own event writer frames events its own way, and a spool writes each event as the bulk operation that goes on the wire. The documents are the same.
* **A reload of the options shuts the old shipper down first.** The provider replaces its shipper when the configuration changes. The new shipper cannot open a directory the old one still holds, so when the new options have a spool the old shipper goes first, and events logged until the new one is ready are not written.
* **Set a directory that the application can write to and keep.** A container needs a volume for it: a directory inside the container's file system goes away with the container.
* **The spool syncs files, not directories.** After a power loss a segment created just before may be missing. The cost is a batch that was never acknowledged.
