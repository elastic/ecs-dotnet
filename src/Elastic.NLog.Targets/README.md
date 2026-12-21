# Elastic.NLog.Targets

A [NLog](https://nlog-project.org/) target that writes logs directly to [Elasticsearch](https://www.elastic.co/elasticsearch/) or [Elastic Cloud](https://www.elastic.co/cloud/) using the Elastic Common Schema.

The target ships the events itself, so it sets `agent.type` and `agent.version` on each document.

**NOTE:** The target registers its templates with settings that older Elasticsearch versions do not know, and falls back to a template without them when a cluster refuses. That fallback is not tested against a cluster older than 8.15: treat Elasticsearch 8.15 and later as the supported range.

## Packages

The .NET assemblies are published to NuGet under the package name [Elastic.NLog.Targets](http://nuget.org/packages/Elastic.NLog.Targets)

## How to use from API

```csharp
var config = new LoggingConfiguration();
var elasticTarget = new ElasticsearchTarget("elastic") { Layout = new EcsLayout(), NodeUris = "http://localhost:9200" };
config.AddRule(LogLevel.Debug, LogLevel.Fatal, elasticTarget);
LogManager.Configuration = config;
var logger = LogManager.GetCurrentClassLogger();
```

## How to use from NLog.config

```xml
<nlog>
  <extensions>
    <add assembly="Elastic.CommonSchema.NLog"/>
    <add assembly="Elastic.NLog.Targets"/>
  </extensions>
  <targets>
    <target name="elastic" type="ElasticSearch" nodeUris="http://localhost:9200">
      <layout xsi:type="EcsLayout">
        <metadata name="MyProperty" layout="MyPropertyValue" /> <!-- repeated, optional -->
        <label name="MyLabel" layout="MyLabelValue" />          <!-- repeated, optional -->
        <tag layout="MyTagValue" />                             <!-- repeated, optional -->
      </layout>
    </target>
  </targets>
  <rules>
    <logger name="*" minLevel="Debug" writeTo="elastic" />
  </rules>
</nlog>
```

Without `NodeUris` the target writes to `http://localhost:9200`. Without an index, alias or wired stream it writes to the data stream `logs-dotnet-default`. By default it creates nothing in Elasticsearch: set `BootstrapMethod` to let it register the templates.

## Where the documents go

The target picks the destination from the first of these that is set:

| Set | Destination |
|---|---|
| `WiredStream` | A wired stream |
| `IndexFormat` | An index, or a write alias with `IndexIsWriteAlias` |
| Neither | The data stream `DataStreamType-DataStreamSet-DataStreamNamespace`, `logs-dotnet-default` by default |

`BootstrapMethod`, `IlmPolicy` and the `DataStream*` attributes apply to a data stream only.

## ElasticsearchTarget Parameter Options

Most attributes are NLog layouts, so they can use layout renderers (see [Reading a setting from the environment](#reading-a-setting-from-the-environment)). The exceptions are the enums (`NodePoolType`, `BootstrapMethod`, `SpoolDurability`, `SpoolFullMode`), the booleans and the numbers: they are plain values.

### Connection

The transport settings follow the rule all the shippers share: a cloud id wins over nodes, an API key wins over a username and password, and one node is a single-node pool unless sniffing is on. See [One rule for the transport settings](https://github.com/elastic/ecs-dotnet/blob/main/docs/reference/migrating-to-ingest-1-0.md) for what that changed.

| Attribute | Default | Description |
|---|---|---|
| `NodeUris` | `http://localhost:9200` | The nodes of the cluster, comma separated |
| `NodePoolType` | Not set | `SingleNode`, `Sniffing`, `Static`, `Sticky`, `StickySniffing` or `Cloud`. Not set: a cloud pool when `CloudId` is set, a single node for one node, a sniffing pool for several |
| `CloudId` | | An Elastic Cloud id. It selects `Cloud` when `NodePoolType` is not set, and it wins over `NodeUris` |
| `ApiKey` | | An API key. It wins over `Username` and `Password` |
| `Username`, `Password` | | Basic authentication |
| `CertificateFingerprint` | | The SHA-256 fingerprint of the certificate the server presents, as hex |
| `ProxyUrl`, `ProxyUsername`, `ProxyPassword` | | Send the requests through a proxy |
| `EnableDebugMode` | `false` | Keep the request and response bodies and ask for the full stack trace on errors, to inspect a failing request. Not for production |

### Data stream

| Attribute | Default | Description |
|---|---|---|
| `DataStreamType` | `logs` | The generic type of the data |
| `DataStreamSet` | `dotnet` | The data set: what the data is and how it is structured |
| `DataStreamNamespace` | `default` | A grouping of your choice, for example the environment |
| `BootstrapMethod` | `None` | `None`, `Silent` or `Failure`. Anything but `None` registers the ECS component and index templates before the first export, which needs the privilege to manage templates. `Silent` ignores a failure, `Failure` reports it and tries again with the next export. The bootstrap does not delay the start of the application |
| `IlmPolicy` | `logs` | The index lifecycle policy of the template, when the target registers it |

### Index or alias

| Attribute | Default | Description |
|---|---|---|
| `IndexFormat` | | The index name as a format string with the current time as `{0}`, for example `dotnet-{0:yyyy.MM.dd}`. Without `{0}` the name is fixed. Setting it turns the data stream off |
| `IndexOffsetHours` | System local offset | The offset to apply to the time in the name, `0` for UTC |
| `IndexIsWriteAlias` | `false` | `IndexFormat` is the name of a write alias: documents go to the alias and Elasticsearch rolls the index over. The alias and its first index (`<alias>-000001`, with `is_write_index`) have to exist, the target does not create them |
| `IndexEventId` | | The `_id` of each document, as a layout. The target writes a document that has an `_id` with `index`, and one without with `create`. It applies to an index or alias |
| `IndexOperation` | | Obsolete and ignored. A warning goes to the NLog internal log when it is set |

### Wired stream

Preview.

| Attribute | Default | Description |
|---|---|---|
| `WiredStream` | | Write to an Elasticsearch wired stream: `LogsEcs` (`logs.ecs`), `LogsOtel` or `Logs`. Elasticsearch manages the stream, so there is nothing to bootstrap, and the data stream and index attributes do not apply. `logs.ecs` needs Elasticsearch 9.4 or later, or serverless |

The data stream remains the default. Wired streams are opt-in.

### Buffering

The target queues events in memory and sends them in the background.

| Attribute | Default | Description |
|---|---|---|
| `InboundBufferMaxSize` | `100000` | The most events queued in memory. When the queue is full, new events are dropped |
| `OutboundBufferMaxSize` | `1000` | The most events in one bulk request |
| `OutboundBufferMaxLifetimeSeconds` | `5` | A buffer older than this is sent whatever its size |
| `ExportMaxConcurrency` | `1` | The number of consumers that send in parallel |
| `ExportMaxRetries` | `3` | How often a whole bulk request is sent again after a 429 or 503. `0` turns retries off |

For all of these except `ExportMaxRetries`, a number that is not positive means "not set": the default applies. For `ExportMaxRetries` a negative number means "not set".

## Disk spool

By default the events wait in memory, and a crash, or an Elasticsearch that is down for longer than the retries last, loses them. Set `SpoolDirectory` and the target writes each batch to disk before it sends it, and sends it again after a restart. The spool is off until a directory is set.

| Attribute | Default | Description |
|---|---|---|
| `SpoolDirectory` | None: no spool | The directory the spool keeps its files in. A layout, rendered once when the target starts: `${basedir}/spool`, `${environment:HOME}/spool` and `${specialfolder:folder=LocalApplicationData}/spool` work, and a plain path stays as it is |
| `SpoolMaxBytes` | 2 GiB | The most the directory holds, in bytes. At least twice the segment size of 64 MiB |
| `SpoolDurability` | `FsyncInterval` | `OsBuffered` (a batch survives a crash of the process), `FsyncInterval` (a crash of the machine, except the last second) or `FsyncPerBatch` |
| `SpoolFullMode` | `Wait` | What happens when the directory is full: `Wait` for room, `DropNewest` (the batch is sent from memory only) or `DropOldest` (the oldest batches that are not being sent are removed) |
| `SpoolMaxAgeSeconds` | None | A batch that waited longer than this in the spool is not sent |
| `SpoolDrainWaitSeconds` | `10` | The longest closing the target waits for the events in flight. What is still on disk goes out at the next start |

```xml
<nlog>
  <extensions>
    <add assembly="Elastic.CommonSchema.NLog"/>
    <add assembly="Elastic.NLog.Targets"/>
  </extensions>
  <targets>
    <target name="elastic" type="Elasticsearch" nodeUris="http://localhost:9200"
            spoolDirectory="/var/spool/my-app/logs"
            spoolMaxBytes="1073741824"
            spoolDurability="FsyncInterval"
            spoolFullMode="DropOldest"
            spoolMaxAgeSeconds="86400"
            spoolDrainWaitSeconds="10">
      <layout xsi:type="EcsLayout" />
    </target>
  </targets>
  <rules>
    <logger name="*" minLevel="Debug" writeTo="elastic" />
  </rules>
</nlog>
```

* The spool delivers at least once. A crash can send some documents twice. On an index, set `IndexEventId` to a stable id to make a repeat harmless. In a data stream, accept duplicates.
* One directory belongs to one target in one process. A second spool on the same directory does not open: that target sends from memory, as without a spool, and reports the error through the `InternalLogger`. Give each target its own directory.
* A batch that fails to send stays on disk. After a restart the spool sends it without writing it again.
* Dead letters, a disk budget shared between spools, and a different file system or clock are set in code only, through `ConfigureChannel` and `BufferOptions.Spool`. A spool set in `ConfigureChannel` wins over the attributes.

See [Disk spooling](https://github.com/elastic/ecs-dotnet/blob/main/docs/reference/disk-spooling.md) for how the spool works and what it guarantees, and the [Elastic.Channels.DiskSpooling README](https://github.com/elastic/elastic-ingest-dotnet/blob/main/src/Elastic.Channels.DiskSpooling/README.md) for the options in code.

## Reading a setting from the environment

An attribute that is a layout can take its value from the environment. This reads `NodeUris` from `appsettings.json`:

```xml
<target name="elastic" type="ElasticSearch" nodeUris="${configsetting:ConnectionStrings.ElasticSearch}">
```

```json
{
  "ConnectionStrings": {
    "ElasticSearch": "http://localhost:9200"
  }
}
```

On .NET Framework use `${appsetting:ConnectionStrings.ElasticSearch}` with a `connectionStrings` entry in `app.config`. For an environment variable use `nodeUris="${environment:ELASTIC_SERVER_URL}"`.

## Members for code only

| Member | Description |
|---|---|
| `ConfigureChannel` | An `Action<IngestChannelOptionsBase<NLogEcsDocument>>` that changes the channel options after the attributes are applied |
| `RequestInvoker` | An `IRequestInvoker` for the transport, for example to test without a cluster |
| `DiagnosticsListener` | The diagnostics of the channel. It is `null` until the target has started |

## Failures

The target reports on itself to the [NLog internal log](https://github.com/NLog/NLog/wiki/Internal-Logging), not through a logger: a full buffer, a failed export, and a node that leaves or rejoins the pool. When the buffer is full the write also fails in NLog's continuation with a `TaskCanceledException`. Closing the target waits for the buffered events, bounded, then abandons what is left. The spool keeps what it holds.

Check out [Elastic Agent & Fleet](https://www.elastic.co/guide/en/fleet/current/fleet-overview.html) to simplify collecting logs and metrics on the edge. Without a disk spool, the events wait in memory and a crash loses them; a file target with [Filebeat](https://www.elastic.co/beats/filebeat) is the other durable option.

The full documentation is at [Elastic.NLog.Targets](https://github.com/elastic/ecs-dotnet/blob/main/docs/reference/nlog-data-shipper.md).

## Copyright and License

This software is Copyright (c) 2014-2020 by Elasticsearch BV.

This is free software, licensed under: [The Apache License Version 2.0](https://github.com/elastic/ecs-dotnet/blob/main/license.txt).
