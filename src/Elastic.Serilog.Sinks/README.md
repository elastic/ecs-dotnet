# Elastic.Serilog.Sinks

A [Serilog](https://serilog.net/) sink that writes logs directly to [Elasticsearch](https://www.elastic.co/elasticsearch/) or [Elastic Cloud](https://www.elastic.co/cloud/) using the Elastic Common Schema.

**NOTE:** The sink is built and tested against Elasticsearch 9.x, and states 8.15 as the oldest supported version: the ECS templates that `BootstrapMethod` registers set `synthetic_source_keep`, which Elasticsearch 8.15 and later know. A cluster that answers the template with an error that names `synthetic_source_keep` gets the same template again without the parameter, which is its default. That fallback is covered by unit tests against a simulated cluster, and not tested against a real cluster older than 8.15. Wired streams (a preview) need Elasticsearch 9.4 or serverless.

Coming from `Serilog.Sinks.Elasticsearch`? See [Migrating from Serilog.Sinks.Elasticsearch](https://github.com/elastic/ecs-dotnet/blob/main/docs/reference/migrating-from-serilog-sinks-elasticsearch.md).

## Example

There's a few ways that you can extend a `Serilog` `LoggerConfiguration`:

```csharp
Log.Logger = new LoggerConfiguration()
	.MinimumLevel.Debug()
	.Enrich.FromLogContext()
	// ... and one of the sinks below
	.CreateLogger();
```

**NOTE:** Don't forget we also publish an [`Elastic.Apm.SerilogEnricher`](https://github.com/elastic/ecs-dotnet/blob/main/src/Elastic.Apm.SerilogEnricher/README.md) for the Elastic APM Agent!

Writing to `Elasticsearch`

```csharp
.WriteTo.Elasticsearch(new [] { new Uri("http://localhost:9200" )}, opts =>
{
	opts.DataStream = new DataStreamName("logs", "console-example", "demo");
	opts.BootstrapMethod = BootstrapMethod.Failure;
	opts.ConfigureChannel = channelOpts =>
	{
		channelOpts.BufferOptions = new BufferOptions 
		{ 
			ExportMaxConcurrency = 10
		};
	};
})
```
Writing to `Elastic Cloud`:
```csharp
.WriteTo.ElasticCloud("cloudId", "apiKey", opts =>
{
	opts.DataStream = new DataStreamName("logs", "console-example", "demo");
})
```

With a user name and password instead of an API key: `.WriteTo.ElasticCloud("cloudId", "cloudUser", "cloudPass", opts => ...)`.

Call `Log.CloseAndFlush()` (or dispose the logger) when the application ends: it waits, bounded, for the buffered events to reach Elasticsearch.

`opts` is an instance of `ElasticsearchSinkOptions` with the following options


| Option | Description |
|-------|-------------|
| `Transport` | An instance of `Elastic.Transport` that dictates where the sink sends its data and how it connects, for instance the `Transport` of an Elasticsearch client. Defaults to `http://localhost:9200` |
| `DataStream` | Where to write data, defaults to the `logs-dotnet-default` data stream. |
| `DataStreamDecider` | A `Func<LogEvent, DataStreamName?>` that picks the data stream of each event. Return `null` for `DataStream`. Only `DataStream` is bootstrapped: a data stream the decider names needs an index template that matches it. Does not apply with `WiredStream` or `IndexFormat`. |
| `IndexFormat`, `IndexOffset`, `IndexIsWriteAlias` | Write to an index, or a write alias, instead of a data stream. The timestamp of the event is `{0}` in `IndexFormat`; `IndexOffset` `null` is the local offset, `TimeSpan.Zero` is UTC. With `IndexIsWriteAlias` the name is the alias as it is, and the alias and its first index have to exist: the sink does not create them. |
| `WiredStream` | `WiredStreamIngestEndpoint.LogsEcs` writes to the Elasticsearch wired stream `logs.ecs`: a preview feature that needs Elasticsearch 9.4 or serverless. Elasticsearch manages the stream, so `BootstrapMethod`, `IlmPolicy`, `DataStream` and `IndexFormat` do not apply. Classic data streams stay the default. |
| `BootstrapMethod` | Whether the sink should attempt to install component and index templates to ensure the data stream has ECS mappings. Can be either `None` (the default), `Silent` (attempt but fail silently), `Failure` (attempt and report a failure to the logging failure listener). The templates are registered in the background: creating the sink does not wait for Elasticsearch, so the first events can be sent before the templates exist. |
| `IlmPolicy` | The ILM policy the bootstrap puts in the template. When it is not set, the bootstrap sets no policy. |
| `TextFormatting`| Allows explicit control over the `EcsTextFormatterConfiguration` used to emit ECS json documents. See [`Elastic.CommonSchema.Serilog`](https://github.com/elastic/ecs-dotnet/tree/main/src/Elastic.CommonSchema.Serilog) for available options. |
| `ConfigureChannel` | A callback receiving the `DatastreamChannelOptions` which allows you to control sizing, backpressure etc. This is also where the ingest pipeline is set, `channelOpts.Pipeline = "my-pipeline"`. See [`Elastic.Ingest.Elasticsearch`](https://github.com/elastic/elastic-ingest-dotnet/blob/main/src/Elastic.Ingest.Elasticsearch/README.md#elasticingestelasticsearch) for more information. |
| `Spool` | A `SpoolSettings` that keeps batches on disk until Elasticsearch has them. Off until a directory is set, see [Disk spool](#disk-spool). |
| `MinimumLevel`, `LevelSwitch` | The minimum level for this sink only, and a switch that changes it at runtime. `LevelSwitch` wins when both are set. |

Note that you can also pass `ElasticsearchSinkOptions` directly

```csharp
.WriteTo.Elasticsearch(new ElasticsearchSinkOptions(client.Transport))
```

This allows you to reuse the `Transport` used by the Elasticsearch Client for instance. The sink does not dispose a transport it is given.

### ECS Aware Message Templates

This sink by proxy of its formatter allows you to set ECS fields directly from the message template using properties that adhere to the
https://messagetemplates.org/ format.

The available ECS message template properties are listed under `LogTemplateProperties.*` e.g `LogTemplateProperties.TraceId`

```csharp
Log.Information("The time is {TraceId}", "my-trace-id");
```

Will override `trace.id` on the resulting ECS json document.

A property that is not an ECS field is written to `labels` when it is a string or a boolean, and to `metadata` for other values, unless its name is in `TextFormatting.LogEventPropertiesToFilter`.

### Setting ECS fields from code

`ForEcsDocument(EcsDocument)` on a logger attaches a prepared document to the events of that logger. A top level field that is set on the document is used as it is; the fields that are not set are filled in as for any other event. The comparison is per top level field: a prepared `Service` with only a `Name` replaces the whole discovered `service`. The labels and the metadata of the document are copied, and the properties of the event are added next to them.

```csharp
var checkout = Log.Logger.ForEcsDocument(new EcsDocument
{
	Service = new Service { Name = "checkout", Environment = "staging" },
	Tags = ["checkout"],
	Labels = new Labels { ["team"] = "payments" }
});
checkout.Warning("Payment {OrderId} failed", 42);
```

`TextFormatting.MapCustom` is a `Func<LogEventEcsDocument, LogEvent, LogEventEcsDocument>` that runs last, after the prepared document and the properties of the event:

```csharp
.WriteTo.Elasticsearch(new [] { new Uri("http://localhost:9200") }, opts =>
{
	opts.TextFormatting.MapCustom = (doc, logEvent) =>
	{
		doc.Tags = ["payments"];
		doc.AssignField("service.environment", "staging");
		return doc;
	};
})
```

Set a field of `host`, `service`, `container` or `ecs` with `AssignField`, and not through `doc.Service.Environment = ...`: documents share those objects until a field is assigned with `AssignField`, so writing to them directly changes the next documents too. Replacing the whole object is safe.

### Choosing the data stream per event

```csharp
.WriteTo.Elasticsearch(new [] { new Uri("http://localhost:9200") }, opts =>
{
	opts.DataStream = new DataStreamName("logs", "myapp", "default");
	opts.DataStreamDecider = logEvent => logEvent.Level >= LogEventLevel.Warning
		? new DataStreamName("logs", "myapp-alerts", "default")
		: null;
})
```

The decider runs for each event on the thread that logs it: keep it cheap. Appsettings cannot set it.

### Application Settings Configuration

This sink can be configured through `appsettings.json` when used in combination with [`Serilog.Settings.Configuration`](https://github.com/serilog/serilog-settings-configuration).

#### Elasticsearch appsettings configuration

When configuring through `appsettings` with one argument for each setting, only the `bootstrapMethod` configuration is **required**. `Serilog.Settings.Configuration` chooses the overload from the arguments it finds: without `bootstrapMethod` it picks a simpler overload that takes the nodes only, and that overload ignores every other argument, `dataStream` and the spool arguments included, without a warning.

```json5
{
  "Serilog": {
    "Using": [ "Elastic.Serilog.Sinks" ],
    "MinimumLevel": { "Default": "Information" },
    "WriteTo": [
      {
        "Name": "Elasticsearch",
        "Args": {
          "bootstrapMethod": "Silent",
          "nodes": [ "http://elastichost:9200" ],
          "useSniffing": true,
          "apiKey": "<apiKey>",
          "username": "<username>",
          "password": "<password>",

          "ilmPolicy" : "my-policy",
          "dataStream" : "logs-dotnet-default",
          "includeHost" : true,
          "includeUser" : true,
          "includeProcess" : true,
          "includeActivity" : true,
          "filterProperties" : [ "prop1", "prop2" ],
          "proxy": "http://localhost:8200",
          "proxyUsername": "x",
          "proxyPassword": "y",
          "debugMode": false,

          //EXPERT settings, do not set unless you need to 
          "maxRetries": 3,
          "maxConcurrency": 20,
          "maxInflight": 100000,
          "maxExportSize": 1000,
          "maxLifeTime": "00:00:05",
          "fullMode": "Wait",

          // disk spool, see below
          "spoolDirectory": "/var/lib/myapp/log-spool",
          "spoolMaxBytes": 536870912
        }
      }
    ]
  }
}
```

The arguments are the parameter names of the `Elasticsearch` and `ElasticCloud` extension methods in `ConfigSinkExtensions`:

| Argument | Description |
|-------|-------------|
| `bootstrapMethod` | `None`, `Silent` or `Failure`: whether the sink installs the component and index templates, and what it does when that fails. |
| `nodes` / `endpoint` / `cloudId` | Where to write: the URLs of the nodes (`Elasticsearch`), the URL of the deployment or its cloud id (`ElasticCloud`, set one of them: with both, the cloud id is used). |
| `useSniffing` | Discover the other nodes of the cluster from the one given. |
| `apiKey`, `username` + `password` | Authentication. When both are set, the API key is used. |
| `dataStream` | The data stream to write to, `type-dataset-namespace`, for instance `logs-dotnet-default`. |
| `indexFormat`, `indexOffsetHours`, `indexIsWriteAlias` | Write to an index or a write alias instead of a data stream. `indexOffsetHours` is a whole number of hours; it and `indexIsWriteAlias` only count with `indexFormat`. |
| `wiredStream` | `LogsEcs`, `LogsOtel` or `Logs`: write to a wired stream, a preview feature. It wins over `indexFormat`, which wins over `dataStream`. |
| `ilmPolicy` | The ILM policy for the data stream, when you do not want the default. |
| `includeHost`, `includeProcess`, `includeUser` | Whether the document has the `host`, `process` and `user` fields. All default to `true`. |
| `includeActivity` | Whether the document has `trace.id`, `transaction.id` and `span.id` from `System.Diagnostics.Activity.Current`. Defaults to `true`. |
| `filterProperties` | Names of log event properties that are not written to the document's `labels` or `metadata`. |
| `proxy`, `proxyUsername`, `proxyPassword` | An HTTP proxy to connect through. |
| `fingerprint` | The SHA-256 fingerprint of the certificate of the cluster, when it is self-signed. |
| `debugMode` | Keep the request and response of each call, to diagnose a problem. Do not leave it on. |
| `maxRetries`, `maxConcurrency`, `maxInflight`, `maxExportSize`, `maxLifeTime`, `fullMode` | The buffer: how often a failed export is retried, how many exports run at once, how many events wait to be exported, how many go into one request, how long a partly filled request waits, and what to do when the buffer is full (`Wait`, `DropNewest`, `DropOldest`, `DropWrite`). |
| `spoolDirectory`, `spoolMaxBytes`, `spoolDurability`, `spoolFullMode`, `spoolMaxAge`, `spoolDrainWait` | The [disk spool](#disk-spool). The time spans are strings such as `00:00:10`. |
| `restrictedToMinimumLevel` | The minimum level of this sink. |

The arguments have no transport timeouts: an argument that the method does not have is ignored. Use the section of settings below, or code, for those.

#### One section of settings

With the `settings` argument the whole section is one object that the sink reads key by key. It can set what the arguments cannot: the index, the write alias and a wired stream, the timeouts and the node pool kind of the transport. Unlike the arguments, a key that the sink does not know is an error, so a misspelled key is found when the logger is built. The keys are not case sensitive. Set `BootstrapMethod` inside the section: a `bootstrapMethod` argument next to `settings` is ignored.

```json5
{
  "Serilog": {
    "Using": [ "Elastic.Serilog.Sinks" ],
    "WriteTo": [
      {
        "Name": "Elasticsearch",
        "Args": {
          "settings": {
            "Nodes": [ "http://elastichost:9200" ],
            "ApiKey": "<apiKey>",
            "RequestTimeout": "00:00:10",
            "BootstrapMethod": "Silent",
            "IndexFormat": "myapp-logs-{0:yyyy.MM.dd}",
            "IndexOffsetHours": 0,
            "MaxRetries": 3,
            "SpoolDirectory": "/var/lib/myapp/log-spool",
            "SpoolMaxBytes": 536870912
          }
        }
      }
    ]
  }
}
```

| Key | Description |
|-------|-------------|
| `CloudId`, `Uri`, `Nodes` | Where to write: set exactly one of them (`NodeUris` is another name for `Nodes`). A section with a cloud id and a `Uri` is an error, where the `endpoint` and `cloudId` arguments use the cloud id. |
| `NodePoolType`, `Sniffing` | `SingleNode`, `Sniffing`, `Static`, `Sticky`, `StickySniffing` or `Cloud`. Without it one node is a single node pool, several are a static pool, and a cloud id is a cloud pool; `Sniffing` is `true` for a sniffing pool. |
| `ApiKey`, `Username` + `Password` | Authentication. Setting both is an error here. |
| `RequestTimeout`, `PingTimeout`, `DeadTimeout`, `MaxDeadTimeout`, `MaxRetryTimeout`, `DnsRefreshTimeout`, `SniffLifeSpan` | Time spans, such as `00:00:30`. |
| `MaximumRetries`, `ConnectionLimit` | Numbers. |
| `EnableHttpCompression`, `DisableAuditTrail`, `DisablePing`, `DisableMetaHeader`, `ThrowExceptions`, `SniffOnStartup`, `SniffOnConnectionFault`, `EnableDebugMode` | Switches. |
| `CertificateFingerprint`, `Proxy`, `ProxyUsername`, `ProxyPassword` | Certificate and proxy, as the arguments of the same name. |
| `DisableLogging` | Accepted so that a section shared with `Elastic.Transport.Extensions.DependencyInjection` binds. It does nothing. |
| `BootstrapMethod`, `DataStream`, `IlmPolicy` | As the arguments. Without `BootstrapMethod` it is `None`. |
| `IndexFormat`, `IndexOffsetHours`, `IndexIsWriteAlias` | Write to an index or a write alias. `IndexOffsetHours` is a whole number of hours; it and `IndexIsWriteAlias` only count with `IndexFormat`. |
| `WiredStream` | `LogsEcs`, `LogsOtel` or `Logs`. A preview feature, see `WiredStream` above. |
| `IncludeHost`, `IncludeActivity`, `IncludeProcess`, `IncludeUser`, `FilterProperties`, `MaxRetries`, `MaxConcurrency`, `MaxInflight`, `MaxExportSize`, `MaxLifeTime`, `FullMode` | As the arguments. |
| `SpoolDirectory`, `SpoolMaxBytes`, `SpoolDurability`, `SpoolFullMode`, `SpoolMaxAge`, `SpoolDrainWait` | The [disk spool](#disk-spool). |

#### Elastic Cloud appsettings configuration

When configuring through `appsettings` only the `bootstrapMethod` configuration is **required**

Specify either `endpoint` or `cloudId`; with both set, `cloudId` is used and `endpoint` is ignored.

You'll need to specify either `apiKey` or `username` and `password`.

```json5
{
  "Serilog": {
    "Using": [ "Elastic.Serilog.Sinks" ],
    "MinimumLevel": { "Default": "Information" },
    "WriteTo": [
      {
        "Name": "ElasticCloud",
        "Args": {
          "bootstrapMethod": "Silent",
          "cloudId": "<cloudId>",
          // or: "endpoint": "https://<redacted>.es.us-central1.gcp.cloud.es.io",
          "apiKey": "<apiKey>",
          // or: "username": "<username>", "password": "<password>",
          
          "ilmPolicy" : "my-policy",
          "dataStream" : "logs-dotnet-default",
          "includeHost" : true,
          "includeUser" : true,
          "includeProcess" : true,
          "includeActivity" : true,
          "filterProperties" : [ "prop1", "prop2" ],
          "proxy": "http://localhost:8200",
          "proxyUsername": "x",
          "proxyPassword": "y",
          "debugMode": false,

          //EXPERT settings, do not set unless you need to 
          "maxRetries": 3,
          "maxConcurrency": 20,
          "maxInflight": 100000,
          "maxExportSize": 1000,
          "maxLifeTime": "00:00:05",
          "fullMode": "Wait"
        }
      }
    ]
  }
}
```


### When events cannot be delivered

The sink reports events that it could not export to Serilog's failure listener. With `FallbackChain` (in Serilog 4.3, which this repository builds against) the events go to a second sink, for instance a file that [Filebeat](https://www.elastic.co/beats/filebeat) or Elastic Agent ships later:

```csharp
.WriteTo.FallbackChain(
	wt => wt.Elasticsearch(new[] { new Uri("http://localhost:9200") }, opts => { /* ... */ }),
	wt => wt.File(new EcsTextFormatter(), "failed-logs.json")
)
```

A bulk request that Elasticsearch answers with `429` or `503` is sent again, up to `BufferOptions.ExportMaxRetries` times (`maxRetries` in `appsettings.json`). A request that throws, for instance because the node is down, is not sent again, as it may have reached the cluster and would be indexed twice: its events are handed to the failure listener, and `ConfigureChannel` with `ExportExceptionCallback` receives the exception.

To keep the events through a restart or a long outage instead, use the disk spool.

### Disk spool

With a spool, the sink writes each batch to a directory before it exports it, and sends it again after a restart. It is off until a directory is set. See [Disk spooling](https://github.com/elastic/ecs-dotnet/blob/main/docs/reference/disk-spooling.md) for how it works and what it guarantees, and the [Elastic.Channels.DiskSpooling README](https://github.com/elastic/elastic-ingest-dotnet/blob/main/src/Elastic.Channels.DiskSpooling/README.md) for the spool itself.

```csharp
.WriteTo.Elasticsearch(new [] { new Uri("http://localhost:9200") }, opts =>
{
	opts.Spool = new SpoolSettings
	{
		Directory = "/var/lib/myapp/log-spool",
		MaxBytes = 512L * 1024 * 1024,
		Durability = SpoolDurability.FsyncInterval,
		FullMode = SpoolFullMode.Wait,
		MaxAge = TimeSpan.FromHours(6),
		DrainWait = TimeSpan.FromSeconds(10)
	};
})
```

| `SpoolSettings` | Argument | Key | Default |
|-------|-------|-------|-------|
| `Directory` | `spoolDirectory` | `SpoolDirectory` | None: no spool |
| `MaxBytes` | `spoolMaxBytes` | `SpoolMaxBytes` | 2 GiB. At least twice the segment size (64 MiB) |
| `Durability` | `spoolDurability` | `SpoolDurability` | `FsyncInterval`. `OsBuffered` survives a crash of the process, `FsyncInterval` a crash of the machine except the last second, `FsyncPerBatch` a crash of the machine |
| `FullMode` | `spoolFullMode` | `SpoolFullMode` | `Wait`. `DropNewest` sends the batch from memory without keeping it, `DropOldest` removes the oldest segments that are not being sent |
| `MaxAge` | `spoolMaxAge` | `SpoolMaxAge` | None. A batch that waited longer is not sent |
| `DrainWait` | `spoolDrainWait` | `SpoolDrainWait` | 10 seconds. The longest a shutdown waits for what is in flight |

The arguments are on the two long `Elasticsearch` and `ElasticCloud` overloads, so in `appsettings.json` they need `bootstrapMethod` next to them, or they are ignored. The keys of the settings section do not.

* The spool delivers at least once. After a crash some documents can be sent twice: write to an index with an `_id`, or accept the duplicates in a data stream.
* One directory belongs to one sink in one process. A second spool on the same directory does not open: that sink sends from memory, as without a spool, and reports the error to `SelfLog`. Give each sink its own directory.
* A batch that Elasticsearch did not take stays on disk, and a restart sends it without a new write.
* A shutdown waits `DrainWait` for what is in flight, and not for a cluster that is down: what is on disk is sent by the next start. Call `Log.CloseAndFlush()`.
* A `BufferOptions.Spool` that `ConfigureChannel` sets wins over `Spool`. That is where the options that have no setting live: dead letters, a disk budget shared between spools, the file system and the clock.

```csharp
.WriteTo.Elasticsearch(new [] { new Uri("http://localhost:9200") }, opts =>
{
	opts.ConfigureChannel = channel => channel.BufferOptions.Spool = new DiskSpool(new DiskSpoolOptions
	{
		Directory = "/var/lib/myapp/log-spool",
		DeadLetterMaxBytes = 64L * 1024 * 1024
	});
})
```

### Comparison with [`Serilog.Sinks.Elasticsearch`](https://github.com/serilog-contrib/serilog-sinks-elasticsearch)

* `Serilog.Sinks.Elasticsearch` is an amazing community led sink that has a ton of options and works against older Elasticsearch versions `< 8.0`.
* `Serilog.Sinks.Elasticsearch` is archived: it gets no more updates.
* `Elastic.Serilog.Sinks` is **officially** supported by Elastic and was purposely built to adhere to newer best practices around logging, data streams and ILM.
* `Elastic.Serilog.Sinks` is purposely built to have fewer configuration options and be more prescriptive than `Serilog.Sinks.Elasticsearch`.
  * That is not to say there aren't plenty of configuration hooks in `Elastic.Serilog.Sinks` 

#### Notable absent features:
* `Elastic.Serilog.Sinks` only works with Elasticsearch 8.15 and up, see the note at the top.
  * The bootstrapping (`BootstrapMethod`) registers templates built for Elasticsearch 8 and up.
* `Elastic.Serilog.Sinks` has only one way it emits data to Elasticsearch conforming to the [ecs-logging specification](https://github.com/elastic/ecs-logging)
  * That doesn't mean you can not introduce your own additional properties though.
* The durable mode of `Serilog.Sinks.Elasticsearch` has no counterpart that reads its buffer files. The [disk spool](#disk-spool) is the durable mode of this sink.
  * If you prefer to ship from a file, use [`Serilog.Sinks.File`](https://github.com/serilog/serilog-sinks-file) with our [ECS log formatter](https://www.nuget.org/packages/Elastic.CommonSchema.Serilog/) for Serilog and use [filebeat](https://www.elastic.co/beats/filebeat) to ship these logs.
  * Check out [Elastic Agent & Fleet](https://www.elastic.co/guide/en/fleet/current/fleet-overview.html) to simplify collecting logs and metrics on the edge.

If you miss a particular feature from `Serilog.Sinks.Elasticsearch` in `Elastic.Serilog.Sinks` please open a [feature request](https://github.com/elastic/ecs-dotnet/issues/new?assignees=&labels=enhancement&template=feature_request.md&title=%5BFEATURE%5D)! We'd love to grow this sink organically moving forward.

