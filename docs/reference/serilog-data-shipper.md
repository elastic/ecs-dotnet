---
applies_to:
  stack: ga
  serverless: ga
mapped_pages:
  - https://www.elastic.co/guide/en/ecs-logging/dotnet/current/serilog-data-shipper.html
---

# Elastic.Serilog.Sinks [serilog-data-shipper]

A [Serilog](https://serilog.net/) sink that writes logs directly to [Elasticsearch](https://www.elastic.co/elasticsearch/) or [Elastic Cloud](https://www.elastic.co/cloud) as ECS documents.

Coming from the community package `Serilog.Sinks.Elasticsearch`? See [Migrating from Serilog.Sinks.Elasticsearch](migrating-from-serilog-sinks-elasticsearch.md).

## Installation [_installation_6]

Add a reference to the `Elastic.Serilog.Sinks` package:

```xml
<PackageReference Include="Elastic.Serilog.Sinks" Version="9.0.0" />
```

The sink writes through `Elastic.Ingest.Elasticsearch.CommonSchema`, so the types used on this page come from a few namespaces: `Elastic.Serilog.Sinks`, `Elastic.CommonSchema`, `Elastic.CommonSchema.Serilog`, `Elastic.Ingest.Elasticsearch` (`BootstrapMethod`), `Elastic.Ingest.Elasticsearch.DataStreams` (`DataStreamName`), `Elastic.Ingest.Elasticsearch.CommonSchema` (`SpoolSettings`), `Elastic.Channels` (`BufferOptions`), `Elastic.Channels.DiskSpooling` and `Elastic.Mapping` (`WiredStreamIngestEndpoint`).

## Elasticsearch versions

The sink is built and tested against Elasticsearch 9.x. The ECS templates that `BootstrapMethod` registers set `synthetic_source_keep`, which Elasticsearch 8.15 and later know, and 8.15 is the oldest version this repository states as supported. A cluster that answers the template with an error that names `synthetic_source_keep` gets the same template again without the parameter, which is its default. That fallback is covered by unit tests against a simulated cluster. It is not tested against a real cluster older than 8.15, so treat versions before 8.15 as unsupported. Wired streams need Elasticsearch 9.4 or serverless, see [Wired streams](#serilog-wired-streams).


## Usage [_usage_6]

There’s a few ways that you can extend a `Serilog` `LoggerConfiguration`:

```csharp
Log.Logger = new LoggerConfiguration()
	.MinimumLevel.Debug()
	.Enrich.FromLogContext()
```

**NOTE:** Don’t forget we also publish an [`Elastic.Apm.SerilogEnricher`](https://github.com/elastic/ecs-dotnet/tree/main/src/Elastic.Apm.SerilogEnricher) for the Elastic APM Agent!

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
}, transport =>
{
	// transport.Authentication(new BasicAuthentication(username, password)); // Basic Auth
	// transport.Authentication(new ApiKey(base64EncodedApiKey)); // ApiKey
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


## Configuration [_configuration_2]

| Option | Description |
| --- | --- |
| `Transport` | An instance of `Elastic.Transport` that dictates where the sink sends its data and how it connects, for instance the `Transport` of an Elasticsearch client. Defaults to `http://localhost:9200` |
| `DataStream` | Where to write data, defaults to the `logs-dotnet-default` data stream. |
| `DataStreamDecider` | A `Func<LogEvent, DataStreamName?>` that picks the data stream of each event. Return `null` for `DataStream`. See [Choosing the data stream per event](#serilog-data-stream-decider). |
| `IndexFormat` | Write to an index, or an alias, instead of a data stream. See [Writing to an index or an alias](#serilog-index). |
| `IndexOffset`, `IndexIsWriteAlias` | The offset the timestamp in `IndexFormat` is formatted in, and whether `IndexFormat` is the write alias of the indices. |
| `WiredStream` | Write to an Elasticsearch wired stream, a preview feature. See [Wired streams](#serilog-wired-streams). |
| `BootstrapMethod` | Whether the sink should attempt to install component and index templates to ensure the data stream has ECS mappings. Can be either `None` (the default), `Silent` (attempt but fail silently), `Failure` (attempt and report a failure to the logging failure listener). The templates are registered in the background: creating the sink does not wait for Elasticsearch, so the first events can be sent before the templates exist. |
| `IlmPolicy` | The ILM policy the bootstrap puts in the template. When it is not set, the bootstrap sets no policy. |
| `TextFormatting` | Allows explicit control of over the `EcsTextFormatterConfiguration` used to emit ECS json documents. See [`Elastic.CommonSchema.Serilog`](https://github.com/elastic/ecs-dotnet/tree/main/src/Elastic.CommonSchema.Serilog) for available options, and [Setting ECS fields from code](#serilog-ecs-fields) for `MapCustom`. |
| `ConfigureChannel` | A callback receiving the `DatastreamChannelOptions` which allows you to control sizing, backpressure etc. This is also where the ingest pipeline is set, `channelOpts.Pipeline = "my-pipeline"`. See [`Elastic.Ingest.Elasticsearch`](https://github.com/elastic/elastic-ingest-dotnet/blob/main/src/Elastic.Ingest.Elasticsearch/README.md#elasticingestelasticsearch) for more information. |
| `Spool` | A `SpoolSettings` that keeps batches on disk until Elasticsearch has them. Off until a directory is set. See [Disk spool](#serilog-disk-spool). |
| `MinimumLevel`, `LevelSwitch` | The minimum level for this sink only, and a switch that changes it at runtime. `LevelSwitch` wins when both are set. |
| `ChannelDiagnosticsCallback` | Called with the diagnostics listener of the channel when it is created. |

Note that you can also pass `ElasticsearchSinkOptions` directly

```csharp
.WriteTo.Elasticsearch(new ElasticsearchSinkOptions(client.Transport))
```

This allows you to reuse the `Transport` used by the Elasticsearch Client for instance. The sink does not dispose a transport it is given.


## Authentication [_authentication]

When {{es}} security features are enabled, requests without a valid authentication header will be rejected. You can enable authentication via one of the methods below:

**Basic Auth**

```csharp
.WriteTo.Elasticsearch(new [] { new Uri("http://localhost:9200" )}, opts =>
{
	...
}, transport =>
{
	transport.Authentication(new BasicAuthentication(username, password)); <1>
})
```

1. Basic authentication


**API Key**

```csharp
.WriteTo.Elasticsearch(new [] { new Uri("http://localhost:9200" )}, opts =>
{
	...
}, transport =>
{
	transport.Authentication(new ApiKey(base64EncodedApiKey)); <1>
})
```

1. API Key


To learn more about authentication with the {{stack}}, see [User Authentication](docs-content://deploy-manage/users-roles/cluster-or-deployment-auth/user-authentication.md).


## Where the events go

### Choosing the data stream per event [serilog-data-stream-decider]

`DataStreamDecider` picks the data stream of each event, for instance to send warnings and errors to a stream of their own:

```csharp
.WriteTo.Elasticsearch(new [] { new Uri("http://localhost:9200") }, opts =>
{
	opts.DataStream = new DataStreamName("logs", "myapp", "default");
	opts.DataStreamDecider = logEvent => logEvent.Level >= LogEventLevel.Warning
		? new DataStreamName("logs", "myapp-alerts", "default")
		: null;
})
```

Only `DataStream` is bootstrapped: the templates and the ILM policy are registered for that one. A data stream the decider names needs an index template that matches it; the built-in `logs-*-*` template of Elasticsearch does for `logs` data streams. The decider runs for each event on the thread that logs it, so keep it cheap. It does not apply with `WiredStream` or `IndexFormat`. Appsettings cannot set it.

### Writing to an index or an alias [serilog-index]

Data streams are the better choice for logs. When you need an index, set `IndexFormat`: the timestamp of the event is `{0}`. Without a placeholder it is one fixed index. `IndexOffset` is the offset the timestamp is converted to before it is formatted: `null` is the local offset, `TimeSpan.Zero` is UTC.

```csharp
.WriteTo.Elasticsearch(new [] { new Uri("http://localhost:9200") }, opts =>
{
	opts.IndexFormat = "myapp-logs-{0:yyyy.MM.dd}";
	opts.IndexOffset = TimeSpan.Zero;
})
```

For a write alias that Elasticsearch rolls over, name the alias and set `IndexIsWriteAlias`. The name is used as it is: it cannot have a placeholder, the alias and its first index (`myapp-logs-000001`, with the alias as `is_write_index`) have to exist, and the sink does not create them.

```csharp
.WriteTo.Elasticsearch(new [] { new Uri("http://localhost:9200") }, opts =>
{
	opts.IndexFormat = "myapp-logs";
	opts.IndexIsWriteAlias = true;
})
```

With `IndexFormat` set, `DataStream` and `DataStreamDecider` are not used. `BootstrapMethod` registers a template over the index pattern, and `IlmPolicy` puts the policy in it. A document is written with `create`, unless you give it an id: `ConfigureChannel` receives an `EcsIndexChannelOptions<LogEventEcsDocument>` here, and its `Id` is a `Func` that returns the id of a document, which is then written with `index`.

### Wired streams (preview) [serilog-wired-streams]

Wired streams are an Elasticsearch preview feature, and the sink supports them as an opt-in. `logs.ecs` stores the ECS field names as they are and needs Elasticsearch 9.4 or serverless. Classic data streams stay the default.

```csharp
.WriteTo.Elasticsearch(new [] { new Uri("http://localhost:9200") }, opts =>
{
	opts.WiredStream = WiredStreamIngestEndpoint.LogsEcs;
})
```

Elasticsearch manages a wired stream, so there is nothing to bootstrap: `BootstrapMethod`, `IlmPolicy`, `DataStream`, `DataStreamDecider` and `IndexFormat` do not apply, and `WiredStream` wins over `IndexFormat`. `WiredStreamIngestEndpoint.LogsOtel` is for OpenTelemetry field names. `WiredStreamIngestEndpoint.Logs` normalizes documents to OpenTelemetry on Elasticsearch 9.2 and 9.3, ECS documents included, so it is not what you want for ECS documents there.


## ECS aware message templates [_ecs_aware_message_templates_4]

This sink by proxy of its formatter allows you to set ECS fields directly from the message template using properties that adhere to the [https://messagetemplates.org/](https://messagetemplates.org/) format.

The available ECS message template properties are listed under `LogTemplateProperties.*` e.g `LogTemplateProperties.TraceId`

```csharp
Log.Information("The time is {TraceId}", "my-trace-id");
```

Will override `trace.id` on the resulting ECS json document.

A property that is not an ECS field is written to `labels` when it is a string or a boolean, and to `metadata` for other values, unless its name is in `TextFormatting.LogEventPropertiesToFilter`.

### Setting ECS fields from code [serilog-ecs-fields]

Two hooks set fields that a template property cannot:

* `ForEcsDocument(EcsDocument)` on a logger attaches a prepared document to the events of that logger. A top level field that is set on the document, `Service` or `Tags` for instance, is used as it is; the fields that are not set are filled in as for any other event. The comparison is per top level field: a prepared `Service` with only a `Name` replaces the whole discovered `service`, it is not merged. The labels and the metadata of the document are copied, and the properties of the event are added next to them.
* `TextFormatting.MapCustom` is a `Func<LogEventEcsDocument, LogEvent, LogEventEcsDocument>` that runs last, after the prepared document and the properties of the event, and returns the document to write.

```csharp
var checkout = Log.Logger.ForEcsDocument(new EcsDocument
{
	Service = new Service { Name = "checkout", Environment = "staging" },
	Tags = ["checkout"],
	Labels = new Labels { ["team"] = "payments" }
});
checkout.Warning("Payment {OrderId} failed", 42);
```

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

Set a field of `host`, `service`, `container` or `ecs` with `AssignField`, as above, and not through `doc.Service.Environment = ...`: documents share those objects until a field is assigned with `AssignField`, so writing to them directly changes the next documents too. Replacing the whole object, `doc.Service = new Service { ... }`, is safe.

The defaults of a document: `service.name` is the name of the entry assembly, unless `OTEL_SERVICE_NAME`, `OTEL_RESOURCE_ATTRIBUTES` (`service.name`) or `ELASTIC_APM_SERVICE_NAME` says otherwise. `service.environment` comes from `OTEL_RESOURCE_ATTRIBUTES` (`deployment.environment`), `ELASTIC_APM_ENVIRONMENT`, `ASPNETCORE_ENVIRONMENT` or `DOTNET_ENVIRONMENT`. On Linux `container.id` is read from the cgroup of the process. The sink sets `agent` to itself, unless the event carries its own agent: the formatter alone, for a file, leaves `agent` to the agent that collects the file.


## Application settings configuration [serilog-appsettings]

The sink can be configured through `appsettings.json` with [`Serilog.Settings.Configuration`](https://github.com/serilog/serilog-settings-configuration). There are two ways: one argument for each setting, and one section of settings.

### One argument for each setting

The arguments are the parameter names of the `Elasticsearch` and `ElasticCloud` methods of `ConfigSinkExtensions`. `bootstrapMethod` is required: `Serilog.Settings.Configuration` chooses the overload from the arguments it finds, and without `bootstrapMethod` it picks a simpler overload that takes the nodes only. That overload ignores every other argument, `dataStream` and the spool arguments included, without a warning.

```json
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
          "apiKey": "<apiKey>",
          "dataStream": "logs-myapp-default",
          "maxRetries": 3,
          "spoolDirectory": "/var/lib/myapp/log-spool",
          "spoolMaxBytes": 536870912,
          "spoolMaxAge": "06:00:00"
        }
      }
    ]
  }
}
```

| Argument | Description |
|-------|-------------|
| `bootstrapMethod` | `None`, `Silent` or `Failure`: whether the sink installs the component and index templates, and what it does when that fails. |
| `nodes` | `Elasticsearch` only: the URLs of the nodes. |
| `endpoint`, `cloudId` | `ElasticCloud` only: the URL of the deployment or its cloud id. Set one of them. With both, the cloud id is used and the endpoint is ignored. |
| `useSniffing` | `Elasticsearch` only: discover the other nodes of the cluster from the ones given. |
| `apiKey`, `username` + `password` | Authentication. When both are set, the API key is used. |
| `dataStream` | The data stream to write to, `type-dataset-namespace`, for instance `logs-dotnet-default`. |
| `indexFormat`, `indexOffsetHours`, `indexIsWriteAlias` | Write to an index or a write alias instead of a data stream. `indexOffsetHours` is a whole number of hours; it and `indexIsWriteAlias` only count with `indexFormat`. |
| `wiredStream` | `LogsEcs`, `LogsOtel` or `Logs`: write to a wired stream, a preview feature. It wins over `indexFormat`, which wins over `dataStream`. |
| `ilmPolicy` | The ILM policy the bootstrap puts in the template. |
| `includeHost`, `includeProcess`, `includeUser` | Whether the document has the `host`, `process` and `user` fields. All default to `true`. |
| `includeActivity` | Whether the document has `trace.id`, `transaction.id` and `span.id` from `System.Diagnostics.Activity.Current`. Defaults to `true`. |
| `filterProperties` | Names of log event properties that are not written to the document's `labels` or `metadata`. |
| `proxy`, `proxyUsername`, `proxyPassword` | An HTTP proxy to connect through. |
| `fingerprint` | The SHA-256 fingerprint of the certificate of the cluster, when it is self-signed. |
| `debugMode` | Keep the request and response of each call, to diagnose a problem. Do not leave it on. |
| `maxRetries`, `maxConcurrency`, `maxInflight`, `maxExportSize`, `maxLifeTime`, `fullMode` | The buffer: how often a failed export is retried, how many exports run at once, how many events wait to be exported, how many go into one request, how long a partly filled request waits, and what to do when the buffer is full (`Wait`, `DropNewest`, `DropOldest`, `DropWrite`). |
| `spoolDirectory` | The directory of the [disk spool](#serilog-disk-spool). The spool is off without it. |
| `spoolMaxBytes`, `spoolDurability`, `spoolFullMode`, `spoolMaxAge`, `spoolDrainWait` | The spool settings of the [disk spool](#serilog-disk-spool). The time spans are strings such as `00:00:10`. |
| `restrictedToMinimumLevel` | The minimum level of this sink. |

The arguments have no transport timeouts. Use the section of settings below, or code, for those: an argument that the method does not have is ignored.

### One section of settings

With `settings`, the whole section is one object that the sink reads key by key. It can set what the arguments cannot: the index, the write alias and a wired stream, the timeouts and the node pool kind of the transport. Unlike the arguments, a key that the sink does not know is an error, so a misspelled key is found when the logger is built. The keys are not case sensitive. `bootstrapMethod` next to `settings` is ignored: set `BootstrapMethod` inside it.

```json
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

The keys of the transport are those of `Elastic.Transport.Extensions.DependencyInjection`, so one section reads the same in both:

| Key | Description |
|-------|-------------|
| `CloudId`, `Uri`, `Nodes` | Where to write: set exactly one of them. `NodeUris` is another name for `Nodes`. A section with a cloud id and a `Uri` is an error, where the `endpoint` and `cloudId` arguments use the cloud id. |
| `NodePoolType` | `SingleNode`, `Sniffing`, `Static`, `Sticky`, `StickySniffing` or `Cloud`. Without it one node is a single node pool, several are a static pool, and a cloud id is a cloud pool. |
| `Sniffing` | `true` for a sniffing pool, `false` for a static one. Cannot be combined with another `NodePoolType`. |
| `ApiKey`, `Username` + `Password` | Authentication. Setting both is an error here. A cloud id needs one of them. |
| `RequestTimeout`, `PingTimeout`, `DeadTimeout`, `MaxDeadTimeout`, `MaxRetryTimeout`, `DnsRefreshTimeout`, `SniffLifeSpan` | Time spans, such as `00:00:30`. |
| `MaximumRetries`, `ConnectionLimit` | Numbers. |
| `EnableHttpCompression`, `DisableAuditTrail`, `DisablePing`, `DisableMetaHeader`, `ThrowExceptions`, `SniffOnStartup`, `SniffOnConnectionFault`, `EnableDebugMode` | Switches. |
| `CertificateFingerprint`, `Proxy`, `ProxyUsername`, `ProxyPassword` | Certificate and proxy, as the arguments of the same name. |
| `DisableLogging` | Accepted so that a section shared with `Elastic.Transport.Extensions.DependencyInjection` binds. It does nothing: a shipper never logs through `ILogger`. |

The keys of the sink:

| Key | Description |
|-------|-------------|
| `BootstrapMethod`, `DataStream`, `IlmPolicy` | As the arguments. Without `BootstrapMethod` it is `None`. |
| `IndexFormat`, `IndexOffsetHours`, `IndexIsWriteAlias` | Write to an index or an alias, see [Writing to an index or an alias](#serilog-index). `IndexOffsetHours` is a whole number of hours. `IndexOffsetHours` and `IndexIsWriteAlias` only count with `IndexFormat`. |
| `WiredStream` | `LogsEcs`, `LogsOtel` or `Logs`, see [Wired streams](#serilog-wired-streams). |
| `IncludeHost`, `IncludeActivity`, `IncludeProcess`, `IncludeUser`, `FilterProperties` | As the arguments. |
| `MaxRetries`, `MaxConcurrency`, `MaxInflight`, `MaxExportSize`, `MaxLifeTime`, `FullMode` | As the arguments. |
| `SpoolDirectory`, `SpoolMaxBytes`, `SpoolDurability`, `SpoolFullMode`, `SpoolMaxAge`, `SpoolDrainWait` | The [disk spool](#serilog-disk-spool). |

`restrictedToMinimumLevel` and `levelSwitch` stay arguments next to `settings`.

### Elastic Cloud

Use `ElasticCloud` with `endpoint` or `cloudId`. With both set the cloud id is used.

```json
{
  "Serilog": {
    "Using": [ "Elastic.Serilog.Sinks" ],
    "WriteTo": [
      {
        "Name": "ElasticCloud",
        "Args": {
          "bootstrapMethod": "Silent",
          "cloudId": "<cloudId>",
          "apiKey": "<apiKey>",
          "dataStream": "logs-myapp-default"
        }
      }
    ]
  }
}
```

You need `apiKey`, or `username` and `password`. The other arguments are those of the table above.


## When events cannot be delivered

The sink reports events that it could not export to Serilog's failure listener. With `FallbackChain` (in Serilog 4.3, which this repository builds against) the events go to a second sink, for instance a file that [Filebeat](https://www.elastic.co/beats/filebeat) or Elastic Agent ships later:

```csharp
.WriteTo.FallbackChain(
	wt => wt.Elasticsearch(new[] { new Uri("http://localhost:9200") }, opts => { /* ... */ }),
	wt => wt.File(new EcsTextFormatter(), "failed-logs.json")
)
```

A bulk request that Elasticsearch answers with `429` or `503` is sent again, up to `BufferOptions.ExportMaxRetries` times (`maxRetries` in `appsettings.json`). A request that throws, for instance because the node is down, is not sent again, as it may have reached the cluster and would be indexed twice: its events are handed to the failure listener, and `ConfigureChannel` with `ExportExceptionCallback` receives the exception.

To keep the events through a restart or a long outage instead, use the disk spool.

## Disk spool [serilog-disk-spool]

A shipper keeps events in memory, so a crash, or an Elasticsearch outage that outlasts the retries, loses them. With a spool, the sink writes each batch to a directory before it exports it, and sends it again after a restart. The spool is off until a directory is set. How it works, what it guarantees and what it costs is on the page [Disk spooling](disk-spooling.md); the spool itself is described in the [Elastic.Channels.DiskSpooling README](https://github.com/elastic/elastic-ingest-dotnet/blob/main/src/Elastic.Channels.DiskSpooling/README.md).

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

The same settings as arguments of the two long `Elasticsearch` and `ElasticCloud` overloads, and as keys of the settings section:

| `SpoolSettings` | Argument | Key | Default |
|-------|-------|-------|-------|
| `Directory` | `spoolDirectory` | `SpoolDirectory` | None: no spool |
| `MaxBytes` | `spoolMaxBytes` | `SpoolMaxBytes` | 2 GiB. At least twice the segment size (64 MiB) |
| `Durability` | `spoolDurability` | `SpoolDurability` | `FsyncInterval`. `OsBuffered` survives a crash of the process, `FsyncInterval` a crash of the machine except the last second, `FsyncPerBatch` a crash of the machine |
| `FullMode` | `spoolFullMode` | `SpoolFullMode` | `Wait`. `DropNewest` sends the batch from memory without keeping it, `DropOldest` removes the oldest segments that are not being sent |
| `MaxAge` | `spoolMaxAge` | `SpoolMaxAge` | None. A batch that waited longer is not sent |
| `DrainWait` | `spoolDrainWait` | `SpoolDrainWait` | 10 seconds. The longest a shutdown waits for what is in flight |

In `appsettings.json` the arguments need `bootstrapMethod` next to them, as every other argument does, or they are ignored. The keys of the settings section do not.

* The spool delivers at least once. After a crash some documents can be sent twice: write to an index with an `_id`, or accept the duplicates in a data stream.
* One directory belongs to one sink in one process. A second spool on the same directory does not open: that sink sends from memory, as without a spool, and reports the error to `SelfLog`. Give each sink its own directory.
* A batch that Elasticsearch did not take stays on disk, and a restart sends it without a new write.
* A shutdown waits `DrainWait` for what is in flight, and not for a cluster that is down: what is on disk is sent by the next start. Without that, the wait would be the request timeout times the number of exports, many minutes. Call `Log.CloseAndFlush()`.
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


## Troubleshooting [_troubleshooting]

In case of issues, you can enable the [Serilog Self-Log feature](https://github.com/serilog/serilog/wiki/Debugging-and-Diagnostics#selflog) to expose any error you might have encountered.

If an appsettings argument seems to have no effect, check that `bootstrapMethod` is given: without it the arguments after `nodes` are ignored.


## Comparison with [`Serilog.Sinks.Elasticsearch`](https://github.com/serilog-contrib/serilog-sinks-elasticsearch) [_comparison_with_serilog_sinks_elasticsearchhttpsgithub_comserilog_contribserilog_sinks_elasticsearch]

* `Serilog.Sinks.Elasticsearch` is an amazing community led sink that has a ton of options and works against older Elasticsearch versions `< 8.0`. It is archived: it gets no more updates.
* `Elastic.Serilog.Sinks` is **officially** supported by Elastic and was purposely built to adhere to newer best practices around logging, data streams and ILM.
* `Elastic.Serilog.Sinks` is purposely built to have fewer configuration options and be more prescriptive than `Serilog.Sinks.Elasticsearch`.
* That is not to say there aren’t plenty of configuration hooks in `Elastic.Serilog.Sinks`

[Migrating from Serilog.Sinks.Elasticsearch](migrating-from-serilog-sinks-elasticsearch.md) maps each option of the old package to the new one.

### Notable absent features: [_notable_absent_features]

* `Elastic.Serilog.Sinks` only works with Elasticsearch 8.15 and up, see [Elasticsearch versions](#elasticsearch-versions).
* The bootstrapping (`BootstrapMethod`) registers templates built for Elasticsearch 8 and up.
* `Elastic.Serilog.Sinks` has only one way it emits data to Elasticsearch confirming to the [ecs-logging specification](https://github.com/elastic/ecs-logging)
* That doesn’t mean you can not introduce your own additional properties though.
* The durable mode of `Serilog.Sinks.Elasticsearch` has no counterpart that reads its buffer files. The [disk spool](#serilog-disk-spool) is the durable mode of this sink.
* If you prefer to ship from a file, use [`Serilog.Sinks.File`](https://github.com/serilog/serilog-sinks-file) with our [ECS log formatter](https://www.nuget.org/packages/Elastic.CommonSchema.Serilog/) for Serilog and use [filebeat](https://www.elastic.co/beats/filebeat) to ship these logs.
* Check out [Elastic Agent and Fleet](docs-content://reference/fleet/index.md) to simplify collecting logs and metrics on the edge.

If you miss a particular feature from `Serilog.Sinks.Elasticsearch` in `Elastic.Serilog.Sinks` please open a [feature request](https://github.com/elastic/ecs-dotnet/issues/new?assignees=&labels=enhancement&template=feature_request.md&title=%5BFEATURE%5D)! We’d love to grow this sink organically moving forward.
