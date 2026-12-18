---
applies_to:
  stack: ga
  serverless: ga
---

# Migrating from Serilog.Sinks.Elasticsearch [migrating-from-serilog-sinks-elasticsearch]

[`Serilog.Sinks.Elasticsearch`](https://github.com/serilog-contrib/serilog-sinks-elasticsearch) is the community sink for Serilog. It is archived and gets no more updates, and `Elastic.Serilog.Sinks` is its successor. This page maps each option of the old package to the new sink, and says plainly what has no equivalent. The new sink is described on [Elastic.Serilog.Sinks](serilog-data-shipper.md).

The old options are those of its `ElasticsearchSinkOptions` and of its README and wiki. The new ones are checked against the code of this repository.

## What changes

* **The documents are ECS.** The old sink wrote Serilog-shaped JSON (`level`, `messageTemplate`, `fields`, `exceptions`). The new sink writes [Elastic Common Schema](https://www.elastic.co/docs/reference/ecs) documents. Queries, dashboards and alerts on the old fields need to change, see [The document](#migrating-serilog-document).
* **The target is a data stream.** The old sink wrote to the daily index `logstash-{0:yyyy.MM.dd}`. The new sink writes to the data stream `logs-dotnet-default`. An index, or a write alias, is still possible with `IndexFormat`.
* **Elasticsearch 8.15 and later.** The old sink works with Elasticsearch versions before 8.0, and the new one does not, see [Elasticsearch versions](serilog-data-shipper.md#elasticsearch-versions).
* **A different client.** The old sink used `Elasticsearch.Net`. The new one uses `Elastic.Transport`, so the connection options are those of the transport and not of `ConnectionConfiguration`.
* **Fewer options on purpose.** The sink is prescriptive about the shape of the data. Options that exist to work around old Elasticsearch versions, mapping types and templates are gone.
* **Durable mode is the disk spool.** Its files are not the files of the old buffer, see [Durable mode](#migrating-serilog-durable).

The old indices and their data stay where they are. Nothing in the new sink reads or deletes them. Point a data view at both patterns while you have both.

## A configuration, before and after

Before, with `Serilog.Sinks.Elasticsearch` (as in its README):

```csharp
.WriteTo.Elasticsearch(new ElasticsearchSinkOptions(new[] { new Uri("http://server1:9200"), new Uri("http://server2:9200") })
{
	IndexFormat = "custom-index-{0:yyyy.MM}",
	AutoRegisterTemplate = true,
	BatchPostingLimit = 50,
	Period = TimeSpan.FromSeconds(2),
	QueueSizeLimit = 100000,
	PipelineName = "myCustomPipelineName",
	MinimumLogEventLevel = LogEventLevel.Warning,
	ConnectionTimeout = TimeSpan.FromSeconds(5),
	BufferBaseFilename = "./logs/buffer"
})
```

After, with `Elastic.Serilog.Sinks`:

```csharp
.WriteTo.Elasticsearch(new[] { new Uri("http://server1:9200"), new Uri("http://server2:9200") }, opts =>
{
	opts.IndexFormat = "custom-index-{0:yyyy.MM}";
	opts.BootstrapMethod = BootstrapMethod.Silent;
	opts.MinimumLevel = LogEventLevel.Warning;
	opts.ConfigureChannel = channel =>
	{
		channel.Pipeline = "myCustomPipelineName";
		channel.BufferOptions.OutboundBufferMaxSize = 50;
		channel.BufferOptions.OutboundBufferMaxLifetime = TimeSpan.FromSeconds(2);
		channel.BufferOptions.InboundBufferMaxSize = 100_000;
	};
	opts.Spool = new SpoolSettings { Directory = "./logs/spool" };
}, transport => transport.RequestTimeout(TimeSpan.FromSeconds(5)))
```

Leave out `IndexFormat` to write to the data stream `logs-dotnet-default`, or set `opts.DataStream = new DataStreamName("logs", "myapp", "default")`.

The same in `appsettings.json`. The old sink took `nodeUris` as one string, the new one takes the nodes as an array. The settings section is used here because the arguments of `Elasticsearch` have no `indexFormat` and no timeouts, see [Application settings configuration](serilog-data-shipper.md#serilog-appsettings):

```json
{
  "Serilog": {
    "Using": [ "Elastic.Serilog.Sinks" ],
    "WriteTo": [
      {
        "Name": "Elasticsearch",
        "Args": {
          "restrictedToMinimumLevel": "Warning",
          "settings": {
            "Nodes": [ "http://server1:9200", "http://server2:9200" ],
            "IndexFormat": "custom-index-{0:yyyy.MM}",
            "BootstrapMethod": "Silent",
            "MaxExportSize": 50,
            "MaxLifeTime": "00:00:02",
            "MaxInflight": 100000,
            "RequestTimeout": "00:00:05",
            "SpoolDirectory": "./logs/spool"
          }
        }
      }
    ]
  }
}
```

The pipeline has no key: set `channel.Pipeline` in code.

## Option by option

Most of the options of the new sink are properties of `ElasticsearchSinkOptions`, set in the `opts` callback. Where an option also has an `appsettings.json` argument or key, the table says so; see [Application settings configuration](serilog-data-shipper.md#serilog-appsettings) for how the two kinds differ.

### Connection

| Old | New | Notes |
|---|---|---|
| `new ElasticsearchSinkOptions(Uri)` or `(IEnumerable<Uri>)`, `nodeUris` | `WriteTo.Elasticsearch(nodes, ...)`. Argument `nodes`, key `Nodes` or `Uri` | `nodeUris` was one string with `;` or `,` between the nodes. Here it is an array. |
| `ConnectionPool` | The node pool of the transport. Key `NodePoolType` (`SingleNode`, `Sniffing`, `Static`, `Sticky`, `StickySniffing`, `Cloud`); argument `useSniffing` | One node is a single node pool, several are a static pool. With your own pool, pass your own transport: `new ElasticsearchSinkOptions(transport)`. |
| Elastic Cloud with a cloud id, through `ConnectionPool` or `ModifyConnectionSettings` | `WriteTo.ElasticCloud(cloudId, apiKey, ...)`, `ElasticCloud(cloudId, user, password, ...)`. Arguments `cloudId`, `endpoint` | With a cloud id and an endpoint, the cloud id is used. |
| `ModifyConnectionSettings` | The last argument of `Elasticsearch` and `ElasticCloud` in code: `transport => transport.RequestTimeout(...)`, an `Action<TransportConfigurationDescriptor>` | Not available through `appsettings.json` arguments. The keys of the settings section cover the common ones. |
| `ConnectionTimeout` | `transport.RequestTimeout(...)`, key `RequestTimeout` | A time span in the old option and in the key. |
| `connectionGlobalHeaders` | `transport.GlobalHeaders(...)` in code | No key. |
| `ApiKey`, or basic authentication through `ModifyConnectionSettings` | Arguments `apiKey`, `username` + `password`. In code `transport.Authentication(new ApiKey(...))` | With both given, the API key is used. |
| `Connection` | The `IRequestInvoker` of the transport | Build your own `ITransport` and pass it with `new ElasticsearchSinkOptions(transport)`. |
| `Serializer` | None | The documents are serialized with a source generated `System.Text.Json` context. |
| Reusing a client | `new ElasticsearchSinkOptions(client.Transport)` | The sink does not dispose a transport it is given. |

### Where the events go

| Old | New | Notes |
|---|---|---|
| `IndexFormat`, default `logstash-{0:yyyy.MM.dd}` | `DataStream`, default `logs-dotnet-default`. Argument `dataStream`, key `DataStream` | A data stream, named `type-dataset-namespace`. |
| `IndexFormat` to keep writing indices | `IndexFormat`, `IndexOffset`, `IndexIsWriteAlias`. Key `IndexFormat`, `IndexOffsetHours`, `IndexIsWriteAlias` (no argument) | `{0}` is the timestamp of the event. `IndexOffset` null is the local offset, `TimeSpan.Zero` is UTC. |
| `IndexDecider` | `DataStreamDecider`, a `Func<LogEvent, DataStreamName?>` | Data streams only, code only. There is no decider for an index. |
| `TypeName` | None | Mapping types are gone from Elasticsearch. |
| `BatchAction` (`Index` by default, or `Create`) | None | A data stream takes `create`. With `IndexFormat` a document is written with `create`, or with `index` when `EcsIndexChannelOptions.Id` gives it an id: see [Writing to an index or an alias](serilog-data-shipper.md#serilog-index). |
| `PipelineName` | `ConfigureChannel`: `channel.Pipeline = "name"` | One pipeline for every document. |
| `PipelineNameDecider` | None | |
| `DeadLetterIndexName` | None | |

### Templates

| Old | New | Notes |
|---|---|---|
| `AutoRegisterTemplate` (default `false`) | `BootstrapMethod` (default `None`). Argument `bootstrapMethod`, key `BootstrapMethod` | The new sink registers the ECS component templates and an index template. `Silent` ignores a failed bootstrap and exports anyway. `Failure` rejects the events of the export that asked for the bootstrap and tries again with the next one. |
| `RegisterTemplateFailure` (`IndexAnyway`, `IndexToDeadletterIndex`, `FailSink`) | `Silent` is like `IndexAnyway`: the events are sent anyway. `Failure` rejects the events of the export that asked for the bootstrap, and tries again with the next export | There is no dead letter index. |
| `OverwriteTemplate` | None | A template of that name that exists is respected and not changed. |
| `TemplateName` | None | The name is derived from that of the data stream or index, with the ECS version. |
| `GetTemplateContent`, `TemplateCustomSettings`, `NumberOfShards`, `NumberOfReplicas`, `IndexAliases`, `AutoRegisterTemplateVersion` | None | The mappings are ECS. For other settings, register your own template and set `BootstrapMethod.None`. |
| `DetectElasticsearchVersion` | None | There is no version detection. The one adjustment is the fallback for `synthetic_source_keep`, see [Elasticsearch versions](serilog-data-shipper.md#elasticsearch-versions). |
| A lifecycle policy, through `TemplateCustomSettings` | `IlmPolicy`. Argument `ilmPolicy`, key `IlmPolicy` | |

### Buffer and batches

| Old | New | Notes |
|---|---|---|
| `BatchPostingLimit` (50) | `BufferOptions.OutboundBufferMaxSize`, argument `maxExportSize`, key `MaxExportSize` | Default 1000. |
| `Period` (2 seconds) | `BufferOptions.OutboundBufferMaxLifetime`, argument `maxLifeTime`, key `MaxLifeTime` | Default 5 seconds, at least 1 second. |
| `QueueSizeLimit` | `BufferOptions.InboundBufferMaxSize`, argument `maxInflight`, key `MaxInflight` | Default 100000. |
| `SingleEventSizePostingLimit` | `BufferOptions.OutboundBufferMaxBytes`, in code | It limits the bytes of one bulk request, not of one event. An event larger than that is dropped and reported to `SelfLog`. |
| None | `BufferOptions.ExportMaxRetries`, argument `maxRetries`, key `MaxRetries`; `maxConcurrency`; `fullMode` | See [When events cannot be delivered](serilog-data-shipper.md#when-events-cannot-be-delivered). |
| `MinimumLogEventLevel`, `restrictedToMinimumLevel` | `MinimumLevel`. Argument `restrictedToMinimumLevel` | |
| `LevelSwitch` | `LevelSwitch`, argument `levelSwitch` | |

### The document

| Old | New | Notes |
|---|---|---|
| `FormatProvider` | `TextFormatting.MessageFormatProvider` | Code only. |
| `InlineFields` | None | Properties go to `labels` and `metadata`. A property named like an ECS field, or one of the `LogTemplateProperties`, sets that field. |
| `CustomFormatter`, `CustomDurableFormatter` | None | The document is ECS. To change it: `TextFormatting.MapCustom`, `ForEcsDocument`, or your own document class with `ElasticsearchSinkOptions<TEcsDocument>`. See [Setting ECS fields from code](serilog-data-shipper.md#serilog-ecs-fields). |
| `FormatStackTraceAsArray` | None | `error.stack_trace` is one string. |
| `Serilog.Formatting.Elasticsearch` (`ElasticsearchJsonFormatter`, `ExceptionAsObjectJsonFormatter`) | `EcsTextFormatter` from [`Elastic.CommonSchema.Serilog`](serilog-formatter.md) | For a file or the console. |
| Filtering properties | `TextFormatting.LogEventPropertiesToFilter`, argument `filterProperties` | |

### Failures

| Old | New | Notes |
|---|---|---|
| `EmitEventFailure` `WriteToSelfLog` (default) | The default: events that could not be exported go to the failure listener of Serilog, which writes to `SelfLog` | |
| `FailureSink`, `WriteToFailureSink` | `WriteTo.FallbackChain(...)`, see [When events cannot be delivered](serilog-data-shipper.md#when-events-cannot-be-delivered) | |
| `FailureCallback`, `RaiseCallback` | `ConfigureChannel`: the callbacks of the channel, `ExportExceptionCallback` for instance | Per request, not per event. |
| `ThrowException` | None | |

### Durable mode [migrating-serilog-durable]

| Old | New | Notes |
|---|---|---|
| `BufferBaseFilename` | `Spool.Directory`, argument `spoolDirectory`, key `SpoolDirectory` | A directory that one sink owns. See [Disk spooling](disk-spooling.md). |
| `BufferFileSizeLimitBytes`, `BufferFileCountLimit` | `Spool.MaxBytes`, argument `spoolMaxBytes`, key `SpoolMaxBytes` | One limit on the whole directory, 2 GiB by default. |
| `BufferLogShippingInterval` | None | |
| `BufferRetainedInvalidPayloadsLimitBytes`, `BufferCleanPayload` | Dead letters: `DiskSpoolOptions.DeadLetterMaxBytes` and `DeadLetterOn`, in code | Set on `channel.BufferOptions.Spool` in `ConfigureChannel`. |
| `BufferIndexDecider`, `BufferFileRollingInterval` | None | |
| (none) | `Spool.Durability`, `FullMode`, `MaxAge`, `DrainWait` | |

The spool does not read the files of the old buffer. Let the old sink send what is in its buffer before you switch, or ship the files some other way. The spool delivers at least once: after a crash some documents can be sent twice.

## What has no equivalent

* Elasticsearch before 8.15, and mapping types (`TypeName`).
* Template options: the template name and content, shards and replicas, overwrite, aliases and version detection. Register your own template and use `BootstrapMethod.None`.
* `IndexDecider` for an index, `PipelineNameDecider`, `BatchAction`, `DeadLetterIndexName`.
* A custom formatter, `InlineFields`, `FormatStackTraceAsArray`, a custom serializer.
* `EmitEventFailure` with `ThrowException`, and a callback for each event.
* Reading the buffer files of the old durable mode.

If you need one of these, open a [feature request](https://github.com/elastic/ecs-dotnet/issues/new?assignees=&labels=enhancement&template=feature_request.md&title=%5BFEATURE%5D).

## The document [migrating-serilog-document]

The new fields, for what the old formatter wrote:

| Old | New |
|---|---|
| `@timestamp` | `@timestamp` |
| `level` | `log.level` |
| `message` | `message` |
| `messageTemplate` | `labels.MessageTemplate` |
| `fields.<name>` | `labels.<name>` for a string or a boolean, `metadata.<name>` for other values. A property that is an ECS field name sets that field |
| `exceptions` (an array) | `error.message`, `error.type` and `error.stack_trace`. The stack trace is `Exception.ToString()`, with the inner exceptions in it |
| (not written) | `ecs.version`, `host`, `process`, `user`, `service`, `event`, `log.logger`, `agent` and, when there is an `Activity` or the APM agent, `trace.id`, `transaction.id` and `span.id` |

A property that is a string in one event and a number in the next goes to `labels` in one and to `metadata` in the other, so the two do not meet in one field. The fields the sink fills in can be switched off with `includeHost`, `includeProcess`, `includeUser` and `includeActivity`.

## Checklist

1. Check that the cluster is Elasticsearch 8.15 or later.
2. Replace the package, the `using` and the `"Using"` of `appsettings.json` with `Elastic.Serilog.Sinks`.
3. Move the options with the tables above. Start with the nodes, the authentication and `BootstrapMethod`.
4. Decide between the data stream and `IndexFormat`.
5. Update queries, dashboards and alerts to the ECS field names.
6. Let the old sink drain its buffer, then enable the spool.
7. Turn on the [Serilog Self-Log](https://github.com/serilog/serilog/wiki/Debugging-and-Diagnostics#selflog) while you test: a setting the sink ignores is not reported.
