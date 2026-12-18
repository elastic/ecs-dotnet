---
applies_to:
  stack: ga
  serverless: ga
mapped_pages:
  - https://www.elastic.co/guide/en/ecs-logging/dotnet/current/extensions-logging-data-shipper.html
---

# Elastic.Extensions.Logging [extensions-logging-data-shipper]

Elastic logger provider for Microsoft.Extensions.Logging.

Writes direct to Elasticsearch using the [Elastic Common Schema (ECS)](ecs://reference/index.md), with semantic logging of structured data from message and scope values. The results can be viewed and queried in the Kibana console.

The provider ships through `Elastic.Ingest.Elasticsearch` and `Elastic.Transport`, which manage the buffering, the bulk requests and the connection to Elasticsearch.

The provider registers no index templates unless you set `BootstrapMethod` (the default is `None`). When it does, the ECS templates it registers fall back to a form that older clusters accept if a cluster refuses the `synthetic_source_keep` mapping parameter. That fallback is covered by unit tests; it has not been tested against a real cluster older than 8.15.

## Installation [_installation_7]

Add a reference to the `Elastic.Extensions.Logging` package:

```xml
<PackageReference Include="Elastic.Extensions.Logging" Version="8.6.0" />
```


## Usage [_usage_7]

Then, add the provider to the loggingBuilder during host construction, using the provided extension method.

```csharp
using Elastic.Extensions.Logging;

// ...

    .ConfigureLogging((hostContext, loggingBuilder) =>
    {
        loggingBuilder.AddElasticsearch();
    })
```

The default configuration will write to a local Elasticsearch running at [http://localhost:9200/](http://localhost:9200/).

The default target is the data stream `logs-dotnet-default`. Once you have sent some log events, open Kibana (e.g. [http://localhost:5601/](http://localhost:5601/)) and create a data view for `logs-dotnet-default` with the time field `@timestamp`. See [Where the events go](#_where_the_events_go) to write to another data stream or to an index.

You can then discover the log events for the index. Some useful columns to add are `log.level`, `log.logger`, `event.code`, `message`, `tags`, and `process.thread.id`.

If you are running multiple applications or on multiple servers, you might want to include `service.name`, `service.version`, and `host.hostname`.

Additional fields are defined below, and all individual message and scope values are logged as `labels.*` custom key/value pairs, e.g. `labels.CustomerId`, or as numbers in `metadata.*`.


## Basic configuration [_basic_configuration]

For deployment you will usually want to override the configuration with your actual server location(s). The other useful value to configure is a tag for the environment, e.g. Development/Staging/Production.

```json
{
  "Logging": {
    "Elasticsearch": {
      "ShipTo": {
        "NodeUris": [ "https://elastic-staging.example.com:9200" ]
      },
      "Tags": [ "Staging" ]
    }
  }
}
```

**NOTE:** You don’t need any configuration to just use a local Elasticsearch instance, as it defaults to [http://localhost:9200/](http://localhost:9200/).

The log level is not a setting of the provider: it follows the `Logging:LogLevel` settings of Microsoft.Extensions.Logging, and `Logging:Elasticsearch:LogLevel` for this provider alone (the alias is `Elasticsearch`).


## Configuration settings [_configuration_settings]

The logger provider will be automatically configured with any logging settings under the alias `Elasticsearch`.

The following default settings are used. `ShipTo` has no default: without it the provider connects to a single node at `http://localhost:9200`.

```json
{
  "Logging": {
    "Elasticsearch": {
      "BootstrapMethod": "None",
      "DataStream": {
        "Type": "logs",
        "DataSet": "dotnet",
        "Namespace": "default"
      },
      "IncludeActivityData": true,
      "IncludeHost": true,
      "IncludeProcess": true,
      "IncludeScopes": true,
      "IncludeUser": true,
      "IsEnabled": true,
      "ListSeparator": ", ",
      "Tags": []
    }
  }
}
```

| Setting | Type | Description |
| --- | --- | --- |
| IncludeHost | boolean | Default `true`; set to `false` to disable logging host values. |
| IncludeProcess | boolean | Default `true`; set to `false` to disable logging process values. |
| IncludeScopes | boolean | Default `true`; set to `false` to disable logging scope values. |
| IncludeUser | boolean | Default `true`; set to `false` to disable logging user details. |
| BootstrapMethod | enum | `None` (default): the provider registers nothing and assumes the templates of the target exist. `Silent` or `Failure` register the ECS index templates before the first export, and `Failure` fails the export when that does not work; both need the permission to manage templates. Does not apply to a wired stream. |
| CertificateFingerprint | string | The SHA-256 fingerprint of the certificate the server has to present. `ShipTo.CertificateFingerprint` takes precedence. |
| DataStream | object | The data stream to write to, `Type`, `DataSet` and `Namespace`, which default to `logs`, `dotnet` and `default`: `logs-dotnet-default`. Used when `Index` and `WiredStream` are not set. |
| IlmPolicy | string | The ILM policy the registered templates use, when `BootstrapMethod` registers them. |
| IncludeActivityData | boolean | Default `true`; set to `false` to leave out `trace.id` and `transaction.id` taken from `Activity.Current`. |
| Index | object | Write to an index instead of a data stream, see [Where the events go](#_where_the_events_go). It is an object, with `Format`, `IndexOffset` and `IsWriteAlias`. |
| IsEnabled | boolean | Default `true`; set to `false` to disable the logger. |
| ListSeparator | string | Separator to use for `IEnumerable` in `labels.*` values. Default is `", "`. |
| Spool | object | A durable disk spool, off until `Spool:Directory` is set. See [Disk spool](#_disk_spool). |
| Tags | array | Additional tags to include in the message. Useful to specify the environment or other details, e.g. `[ "Staging", "Priority"]` |
| WiredStream | enum | Write to an Elasticsearch wired stream (`Logs`, `LogsEcs` or `LogsOtel`; use `LogsEcs` for these ECS documents) instead of a data stream or an index. In preview: `logs.ecs` needs Elasticsearch 9.4 or later, or serverless. |

The ShipTo settings can have the following properties, depending on the type of connection pool.

| Setting | Type | Description |
| --- | --- | --- |
| ApiKey | string | API key. It takes precedence over `Username` and `Password` when both are set. |
| CloudId | string | Cloud ID, where connection pool type is Cloud. It takes precedence over `Uri`, `Nodes` and `NodeUris`. |
| NodePoolType | enum | `SingleNode`, `Sniffing`, `Static`, `Sticky`, `StickySniffing` or `Cloud`. Not set by default: `Cloud` if `CloudId` is provided, otherwise `SingleNode` for one node (`http://localhost:9200` when there is none) and `Sniffing` for several. |
| NodeUris | array | URI(s) of the Elasticsearch nodes to connect to. Default is a single node `[ "http://localhost:9200" ]` |
| Password | string | Password, to authenticate with `Username`. |
| Username | string | Username, to authenticate with `Password`. |
| Uri | string | A single node. Cannot be combined with `Nodes` or `NodeUris`. |
| Nodes | array | The nodes of the cluster. An alias of `NodeUris`: set one of the two. |
| Sniffing | boolean | With several nodes and no `NodePoolType`: `true` for a sniffing pool (the default), `false` for a static one. |
| RequestTimeout, PingTimeout | timespan | The timeout of a request and of a ping, for example `"00:00:05"`. |
| DeadTimeout, MaxDeadTimeout | timespan | How long a failed node stays out of rotation, and the longest it can. |
| MaxRetryTimeout, DnsRefreshTimeout, SniffLifeSpan | timespan | The longest a request keeps retrying, how often DNS is refreshed, and how long sniffed cluster information is trusted. |
| MaximumRetries, ConnectionLimit | integer | The number of retries on other nodes, and of connections to a node. |
| EnableHttpCompression, DisablePing, DisableMetaHeader, SniffOnStartup, SniffOnConnectionFault | boolean | Transport flags, off unless set. |
| CertificateFingerprint | string | The SHA-256 fingerprint of the certificate the server has to present. Takes precedence over the top-level `CertificateFingerprint`. |
| Proxy, ProxyUsername, ProxyPassword | string | A proxy to connect through, and its credentials. |
| DisableLogging | boolean | Accepted and ignored, so a section written for `Elastic.Transport.Extensions.DependencyInjection` binds. This logger never writes the log of its own transport to `ILogger`: a failing request would log into the logger that ships it. |

The keys are the ones of `Elastic.Transport.Extensions.DependencyInjection`, so the same section reads the same in both. Contradicting keys (`Nodes` together with `Uri` or `NodeUris`, `Sniffing` against an explicit `NodePoolType`, a cloud id without credentials) fail with a message that names them.

The `ShipTo` section binds leniently, as it always did: a key that is not known is ignored. To read the same section strictly, where a misspelled key or a contradicting pair is an error and nothing uses reflection (trimmed and native AOT applications), call `ElasticTransportSettingsReader.Read(section)` and pass the result as `ShipTo`. It accepts the keys of `Elastic.Transport.Extensions.DependencyInjection` with the same rules and errors, plus `NodePoolType`, `NodeUris`, `ProxyUsername`, `ProxyPassword` and `EnableDebugMode`.

If you want to configure from a different section, it can be configured manually:

```csharp
    .ConfigureLogging((hostContext, loggingBuilder) =>
    {
        loggingBuilder.AddElasticsearch(options =>
            hostContext.Configuration.Bind("Logging:CustomElasticsearch", options));
    })
```

Configuration can, of course, also be done in code, e.g. to add the environment as a tag.


## Elastic Cloud configuration [_elastic_cloud_configuration]

If `CloudId` is provided, the `NodePoolType` defaults to `Cloud`:

```json
{
  "Logging": {
    "Elasticsearch": {
      "ShipTo": {
        "CloudId": "12345",
        "ApiKey": "abcdef"
      }
    }
  }
}
```


## Share the transport of the application [_share_the_transport]

An application that already talks to Elasticsearch through `Elastic.Transport.Extensions.DependencyInjection` can ship its logs through the same transport. This package takes no dependency on that one: it takes whatever `ITransport` is registered.

```csharp
builder.Services.AddElasticTransport(builder.Configuration.GetSection("Elasticsearch"));   // DisableLogging: true, see below

builder.Logging.AddElasticsearchWithRegisteredTransport();            // the registered ITransport
builder.Logging.AddElasticsearchWithRegisteredTransport("logs");      // or the one registered under a key
```

The transport belongs to the application: the logger never disposes it. A transport the logger builds from `ShipTo` is disposed with the logger, and when the options change.

Set `DisableLogging` on the shared transport. With logging on, a failing request is written to `ILogger`, which this provider ships through the same transport, which fails again. The same goes for Serilog, where the transport is passed to the sink:

```csharp
.WriteTo.Elasticsearch(new ElasticsearchSinkOptions(serviceProvider.GetRequiredService<ITransport>()))
```

`Elastic.Transport.Extensions.Http` (`AddElasticTransportHttpClient`) is a fit for an application's own Elasticsearch client, and not for the logging pipeline: its handlers log, and a resilience handler retries on top of the retries and node failover of the transport, so an outage multiplies the requests and the log lines.

## Where the events go [_where_the_events_go]

The provider writes to one of three targets. When more than one is set, the first of these wins:

| Setting | Target |
| --- | --- |
| `WiredStream` | The wired stream, for example `logs.ecs`. Preview. Elasticsearch manages the stream, so `BootstrapMethod`, `IlmPolicy`, `DataStream` and `Index` do not apply. |
| `Index` | An index, named by `Index:Format`. |
| `DataStream` (or nothing set) | The data stream `<Type>-<DataSet>-<Namespace>`, `logs-dotnet-default` by default. |

So `Index` wins over `DataStream`, and the default is a data stream, not an index.

`Index` is an object, not a string. `Format` is a .NET format string that gets the current `DateTimeOffset` as parameter 0, `IndexOffset` is the offset used to format it (`"00:00"` for UTC; the default is the system local offset) and `IsWriteAlias` says that `Format` is the name of a write alias, used as it is, that already exists:

```json
{
  "Logging": {
    "Elasticsearch": {
      "Index": {
        "Format": "dotnet-{0:yyyy.MM.dd}",
        "IndexOffset": "00:00"
      }
    }
  }
}
```

A plain string, `"Index": "dotnet-{0:yyyy.MM.dd}"`, does not bind: it is ignored without an error and the events go to the data stream `logs-dotnet-default`. A top-level `IndexOffset` is not a setting either.

To write to a data stream of your own, for example `logs-myapp-production`:

```json
{
  "Logging": {
    "Elasticsearch": {
      "DataStream": { "DataSet": "myapp", "Namespace": "production" }
    }
  }
}
```

## Disk spool [_disk_spool]

By default the provider keeps events in memory: a crash, or an Elasticsearch outage that outlasts the retries, loses what it holds. With a disk spool a batch is written to a directory before it is sent, and a batch that could not be sent stays there until it is. The spool is off until `Directory` is set.

```json
{
  "Logging": {
    "Elasticsearch": {
      "Spool": {
        "Directory": "/var/spool/myapp/logs",
        "MaxBytes": 1073741824,
        "Durability": "FsyncInterval",
        "FullMode": "Wait",
        "MaxAge": "06:00:00",
        "DrainWait": "00:00:10"
      }
    }
  }
}
```

| Setting | Description |
| --- | --- |
| Directory | The directory the spool keeps its files in. Empty or not set: no spool. |
| MaxBytes | The most the directory holds, in bytes. Default 2 GiB, and at least twice the segment size (64 MiB). |
| Durability | `OsBuffered` survives a crash of the process, `FsyncInterval` (default) survives a crash of the machine except for the last second, `FsyncPerBatch` syncs every batch. |
| FullMode | What happens when the directory is full: `Wait` (default), `DropNewest` or `DropOldest`. |
| MaxAge | A batch that waited longer than this is not sent. Default: no limit. |
| DrainWait | The longest a shutdown waits for the events in flight. Default 10 seconds. What is on disk is sent by the next start, so a shutdown has no reason to wait for a cluster that is down. |

What to know:

- Delivery is at least once. A crash can send some documents twice, so accept duplicates in a data stream.
- One directory belongs to one provider in one process. A second spool on the same directory throws when the channel is created.
- With a spool the provider does not set its own event writer: the channel serializes the documents with its own serializer, and they are the same documents. A channel with a custom `EventWriter`, set by an `IChannelSetup`, does not take a spool.
- Changing the options at run time (a reload of the configuration) replaces the provider's shipper. The new one cannot open a directory the old one still holds, so when the new options have a spool the old shipper is shut down first, and events logged until the new one is ready are not written. A reload that leaves the spool off does not do this.
- A `BufferOptions.Spool` set by an `IChannelSetup` wins over the `Spool` settings.
- Dead letters, a disk budget shared between spools, the file system and the clock can only be set in code, on the channel options:

```csharp
using Elastic.Channels.DiskSpooling;
using Elastic.Ingest.Elasticsearch.CommonSchema;

loggingBuilder.AddElasticsearch(
    // the settings turn the provider's own event writer off, which a spool needs
    options => options.Spool = new SpoolSettings { Directory = "/var/spool/myapp/logs" },
    // and the spool from the channel setup wins over the settings
    channelOptions => channelOptions.BufferOptions.Spool =
        new DiskSpool(new DiskSpoolOptions { Directory = "/var/spool/myapp/logs" }));
```

Set `Spool:Directory` in the settings even when the spool itself is built in code: a spool that only the channel setup sets does not turn off the provider's own event writer, and the channel then throws that it does not support records.

See [Disk spooling](disk-spooling.md) for the behaviour in full and the [Elastic.Channels.DiskSpooling README](https://github.com/elastic/elastic-ingest-dotnet/blob/main/src/Elastic.Channels.DiskSpooling/README.md) for the spool itself.

## High performance logging [_high_performance_logging]

Microsoft describes [high performance logging](https://learn.microsoft.com/en-us/dotnet/core/extensions/logging/high-performance-logging): `LoggerMessage.Define`, the `[LoggerMessage]` source generator, `BeginScope` with a template and `LoggerMessage.DefineScope`, as against the `LogInformation(...)` extension methods. All of them work with this provider and give the same fields. Use whichever fits; nothing is lost by using the source generator.

```csharp
public static partial class Log
{
    [LoggerMessage(EventId = 77, EventName = "OrderShipped", Level = LogLevel.Information,
        Message = "Shipped order {OrderId} for {Customer}")]
    public static partial void OrderShipped(this ILogger logger, int orderId, string customer);
}

// logger.OrderShipped(42, "contoso");
```

The document has `event.code` `77`, `event.action` `OrderShipped`, `MessageTemplate`, `message`, `labels.Customer` (a string) and `metadata.OrderId` (a number).

### What reaches the provider

A call through any of these styles reaches the provider as a struct that is an `IReadOnlyList<KeyValuePair<string, object>>`, with the template as the `{OriginalFormat}` entry. The provider reads that list by index, so it gets the template, the values, the event id and name, the exception and the scopes whichever way the call was written:

| What | Where it ends up |
| --- | --- |
| Template | `MessageTemplate`, and the formatted text is `message` |
| Event id and name | `event.code` and `event.action` (no `event.action` when the event has no name) |
| A string or other value of the template | `labels.<name>` |
| A number of the template (`int`, `long`, `double`, `decimal`, and so on, but not `NaN` or an infinity) | `metadata.<name>`, as a number |
| The exception (also the `Exception` parameter of a `[LoggerMessage]` method) | `error.*`, not a label |
| A scope from a template or from `LoggerMessage.DefineScope` | The formatted text in `Scopes`, and its values as labels or metadata |
| A scope that is a dictionary | `key="value"` pairs in `Scopes`, and each value as a label |

These are pinned by tests that go through a `LoggerFactory`, the real provider and a recorded bulk request: `tests/Elastic.Shippers.Tests/HighPerformanceLoggingTests.cs`.

### What they save, and what they do not

What these styles save is in the framework, before the provider: no `object[]` and no boxing for the arguments, the template parsed once, and nothing at all for a level that is switched off. The provider's own work per call is the same for every style, because it reads the same list. A call that is enabled allocates about 2.5 KB in the provider, which is mostly the document and its defaults.

| Measured | Result |
| --- | --- |
| A call below the minimum level, extension method | 11 ns, 64 B (the arguments) |
| A call below the minimum level, generated method | 0 B |
| An enabled call, any style | about 2.5 KB in the provider |

These are the numbers of one machine, BenchmarkDotNet `ShortRun`, taken when the benchmark was added (elastic/ecs-dotnet pull request 693). Read them as a shape, not as a promise, and run `benchmarks/Elastic.CommonSchema.Benchmarks/HighPerformanceLoggingBenchmarks.cs` on your hardware.

### Level filtering

`ElasticsearchLogger.IsEnabled` answers `IsEnabled` of the options whatever the level it is asked about. The level and category filtering is that of Microsoft.Extensions.Logging: `Logging:LogLevel`, and `Logging:Elasticsearch:LogLevel` for the `Elasticsearch` alias. A call below the minimum level is stopped before it reaches the provider, and `logger.IsEnabled(LogLevel.Debug)` on a logger from the factory is `false`. A logger created straight from `provider.CreateLogger(...)`, without a `LoggerFactory`, is not filtered: everything is written.

### Limits

- A value of the template that is an object is its `ToString()`, as a label. It does not become fields. In particular a `[LoggerMessage]` parameter that is an ECS `Event` does not set `event.*`; the Serilog sink does that with `{@event}`.
- Numbers are numbers in `metadata`, and strings are labels. A `byte` is hex text and a `NaN` or an infinity is text, in a label.


## Output - Elastic Common Schema (ECS) [_output_elastic_common_schema_ecs]

Log messages sent to Elasticsearch follow the [Elastic Common Schema (ECS)](ecs://reference/index.md).


## Example document [_example_document]

The `_source` field is the message sent from the LoggerProvider, along with the `_index` and `_id` (a GUID).

```json
{
  "_index": "dotnet-2020.04.12",
  "_type": "_doc",
  "_id": "563503a8-9d10-46ff-a09f-c6ccbf124db9",
  "_version": 1,
  "_score": null,
  "_source": {
    "MessageTemplate": "Unexpected error processing customer {CustomerId}.",
    "Scopes": [
      "IP address 2001:db8:85a3::8a2e:370:7334",
      "PlainScope"
    ],
    "agent": {
      "version": "1.0.0+bd3ad6",
      "type": "Elastic.Extensions.Logging"
    },
    "ecs": {
      "version": "9.3.0"
    },
    "error": {
      "message": "Calculation error",
      "type": "System.Exception",
      "stack_trace": "System.Exception: Calculation error\n ---> System.DivideByZeroException: Attempted to divide by zero.\n   at HelloElasticsearch.Worker.ExecuteAsync(CancellationToken stoppingToken) in /home/sly/Code/essential-logging/examples/HelloElasticsearch/Worker.cs:line 80\n   --- End of inner exception stack trace ---\n   at HelloElasticsearch.Worker.ExecuteAsync(CancellationToken stoppingToken) in /home/sly/Code/essential-logging/examples/HelloElasticsearch/Worker.cs:line 84"
    },
    "event": {
      "code": "5000",
      "action": "ErrorProcessingCustomer",
      "severity": 3
    },
    "host": {
      "os": {
        "platform": "Unix",
        "full": "Linux 4.15.0-91-generic #92-Ubuntu SMP Fri Feb 28 11:09:48 UTC 2020",
        "version": "4.15.0.91"
      },
      "hostname": "VUB1804",
      "architecture": "X64"
    },
    "log": {
      "level": "Error",
      "logger": "HelloElasticsearch.Worker"
    },
    "process": {
      "thread": {
        "id": 10
      },
      "pid": 25982,
      "name": "HelloElasticsearch"
    },
    "service": {
      "name": "HelloElasticsearch",
      "type": "dotnet",
      "version": "1.0.0",
      "environment": "Development"
    },
    "user": {
      "id": "sgryphon+es@live.com",
      "name": "sly",
      "domain": "VUB1804"
    },
    "@timestamp": "2020-04-13T21:25:22.3352989+10:00",
    "tags": [
      "Development"
    ],
    "labels": {
      "ip": "2001:db8:85a3::8a2e:370:7334",
      "CustomerId": "12345"
    },
    "message": "Unexpected error processing customer 12345.",
    "trace": {
      "id": "c20bde1071f7cf4e9a6f368c824e05f7"
    },
    "transaction": {
      "id": "92ba5ee64d963746"
    }
  },
  "fields": {
    "@timestamp": [
      "2020-04-13T11:25:22.335Z"
    ]
  },
  "sort": [
    1586777122335
  ]
}
```


## Standard fields [_standard_fields]

| Field | Type | Description |
| --- | --- | --- |
| @timestamp | date | `DateTimeOffset` when the message was logged, including local offset. |
| message | string | The formatted log message and arguments. |
| tags | array | Custom tags from configuration, e.g. `[ "Staging", "Priority" ]`. Can have multiple values. |
| event.action | string | The name of the logged EventId, e.g. `ErrorProcessingCustomer`. |
| event.code | string | The numeric value (as a string) of the EventId, e.g. `5000`. |
| event.severity | long | The syslog severity corresponding to the log level, 2 = critical, 3 = error, 4 = warning, 6 = information, 7 = debug and trace. (Also used in the Systemd format of ConsoleLoggerProvider) |
| log.level | string | The log level: `Critical`, `Error`, `Warning`, `Information`, `Debug`, or `Trace`. |
| log.logger | string | The category name (namespace and class) of the logger, e.g. `HelloElasticsearch.Worker`. |

The `event.severity` field is numeric and can be used to order events by level, e.g. Kibana query `event.severity &lt;= 4` will get all messages that have log level `Warning` or worse.


## Error fields [_error_fields]

If the log message includes an exception, the details are reported in the error fields.

| Field | Type | Description |
| --- | --- | --- |
| error.message | string | The `Message` property of any exception. |
| error.stack_trace | string | Full details of the exception, `Exception.ToString()`, including the stack trace and the stack trace of any inner exceptions. |
| error.type | string | The type of the error message, e.g. `System.DivideByZeroException` |


## Custom fields [_custom_fields]

Following the ECS conventions, these use alternative Title casing, to identify them as non-standard fields.

| Field | Type | Description |
| --- | --- | --- |
| MessageTemplate | string | The original message template, e.g. "Unexpected error processing customer `{{CustomerId}}`." |
| Scopes | array | Array of string formatted scope values, in the order added. |


## Label values [_label_values]

| Field | Type | Description |
| --- | --- | --- |
| labels.* | string | Custom key/value pairs of the named parameter values and named scope values that are not numbers. All values are strings (no nested objects). |
| metadata.* | number | The named parameter values and named scope values that are numbers, as numbers, so that they can be filtered and aggregated. |

Label values can be accessed by their key, for example if the message, or scope, includes a string parameter CustomerId, then the value will be logged as `labels.CustomerId` and can be searched in Kibana using "labels.CustomerId: 12345". A number, such as an `int` CustomerId, is a number in `metadata.CustomerId` instead: "metadata.CustomerId: 12345".

**Example:**

The following will generate two values, `labels.EndTime` from the message and `labels.CustomerId` from the scope (as `metadata.CustomerId` if `customerId` is a number):

```csharp
using (_logger.BeginScope("{CustomerId}", customerId))
{
  _logger.LogWarning("End of processing reached at {EndTime}.", end);
}
```

Labels are taken from the message (state) and any scope values (may be disabled via the configuration options). In Microsoft.Extensions.Logging an internal FormattedLogValues is used in the ILogger overloads for log levels and scopes; it implements the `IEnumerable&lt;KeyValuePair&lt;string,object&gt;&gt;` interface that is used to extract the individual parameter values.

The `labels` property in ECS should not contain nested objects, so values are converted to keyword strings. For most objects this is just calling ToString(), with specific formats for some types, e.g. calling string on a list is usually not very useful, so the contents of the list is logged instead.

**Labels value formatting**

| Type | Formatting |
| --- | --- |
| byte | Hex, e.g. "9A" |
| byte[] | Prefixed hex, e.g. "0x12789AF0" |
| DateTimeOffset | ISO format, e.g. "2020-01-02T03:04:05.000000+06:00" |
| DateTime | In most cases `DateTimeOffset` should be used instead (1). Where `DateTime` is used for date only (with no time component), it is formatted as a date, e.g. "2020-01-02". If it has a time component, the roundtrip ("o") format is used. |
| IEnumerable | Values separated by ", " (configurable) |
| IDictionary<string, object> | A string containing key value pairs, e.g. `token="0x12789AF0" count="5"` |
| number (`int`, `long`, `double`, `decimal` and so on) | Not a label: a number in `metadata`, e.g. `5.3` is the number `5.3`. A `NaN` or an infinity is formatted as text, in a label. |
| *other values* | The result of `ToString()`, e.g. an object is its `ToString()`, as a label. |

**(1) See [https://docs.microsoft.com/en-us/dotnet/standard/datetime/choosing-between-datetime**](https://docs.microsoft.com/en-us/dotnet/standard/datetime/choosing-between-datetime**)


## Agent fields [_agent_fields]

These identify the version of the logger provider being used. Only a provider that ships the events itself sets them: the console formatter of `Elastic.Extensions.Logging.Console` writes no `agent` fields.

| Field | Type | Description |
| --- | --- | --- |
| agent.type | string | Name of the logger provider assembly, `Elastic.Extensions.Logging`. |
| agent.version | string | Informational version number of the logger assembly, e.g. `1.1.1+bd3ad63`. |
| ecs.version | string | Version of the ECS standard used, currently `9.3.0`. |

## Service fields [_service_fields]

This identifies the application/service that is running and generating the logs.

| Field | Type | Description |
| --- | --- | --- |
| service.name | string | The name of the application. In order of precedence: the `OTEL_SERVICE_NAME` environment variable, `service.name` of `OTEL_RESOURCE_ATTRIBUTES`, the `ELASTIC_APM_SERVICE_NAME` environment variable, `IHostEnvironment.ApplicationName`, and the name of the entry assembly. |
| service.type | string | Always `dotnet`. |
| service.version | string | In order of precedence: `service.version` of `OTEL_RESOURCE_ATTRIBUTES`, the `ELASTIC_APM_SERVICE_VERSION` environment variable, and the informational version of the entry assembly, e.g. `1.2.0-beta.1+79d095a` (the assembly `Version` if there is no informational version). |
| service.environment | string | In order of precedence: `deployment.environment` of `OTEL_RESOURCE_ATTRIBUTES`, the `ELASTIC_APM_ENVIRONMENT` environment variable, `IHostEnvironment.EnvironmentName`, then the `ASPNETCORE_ENVIRONMENT` and `DOTNET_ENVIRONMENT` environment variables. Not set when none of them is. |
| service.node.name | string | `service.instance.id` of `OTEL_RESOURCE_ATTRIBUTES`, or the `ELASTIC_APM_SERVICE_NODE_NAME` environment variable. |

The provider gets the `IHostEnvironment` from the service provider when there is one, so in a generic host or an ASP.NET Core application the application name and the environment name of the host are used without configuration. Without a host (for example a `ServiceCollection` that you build yourself) the provider uses the entry assembly and the environment variables. The environment variables are read once, when the first document is created, and a change to them after that is not seen. The entry assembly is the one of `Assembly.GetEntryAssembly()`, or the first assembly on the stack that is not a Microsoft or Elastic one when that is not usable.

**Note:** You should be using a build process that sets the assembly informational version correctly. e.g. If you have a dotnet project using git you can install the local tool `GitVersion.Tool`, and use it to automatically generate semantic version numbers from the git branch information.

To install the tool:

```powershell
dotnet new tool-manifest
dotnet tool install GitVersion.Tool
```

Then use the tool to create a semantic version number that can be used in your build process:

```powershell
dotnet tool restore
dotnet gitversion
```


## Tracing fields [_tracing_fields]

| Field | Type | Description |
| --- | --- | --- |
| trace.id | string | Cross-service trace correlation identifier. From `Activity.Current.RootId` from `System.Diagnostics`, with a fallback to `CorrelationManager.ActivityId`. Can be overridden by a message or scope value `trace.id`. |
| transaction.id | string | Transaction for this service, e.g. individual request identifier. If in W3C format, parse out the SpanId from `Activity.Current.Id` from `System.Diagnostics`, otherwise just use the full `Activity.Current.Id` (e.g. if hierarchical). Can be overridden by message or scope value `transaction.id`. |

ASP.NET will automatically pass correlation identifiers between tiers; from 3.0 it also supports the W3C Trace Context standard ([https://www.w3.org/TR/trace-context/](https://www.w3.org/TR/trace-context/)).

The value of `Activity.Current.RootId` is used as the cross-service identifier (in W3C format this is the Trace ID), if in W3C format the Span ID portion of `Activity.Current.Id` is used for the transaction, otherwise the full value is used (this is consistent with the way ASP.NET works).

It is recommended to turn on W3C format, for compatibility with other systems:

```csharp
Activity.DefaultIdFormat = ActivityIdFormat.W3C;
```


## Host fields [_host_fields]

::::{note}
Can be disabled via configuration.
::::


| Field | Type | Description |
| --- | --- | --- |
| host.architecture | string | The processor architecture, e.g. X64. Value of `RuntimeInformation.OSArchitecture`. |
| host.hostname | string | The computer name. Value of `Environment.MachineName`. |
| host.os.full | string | Full description of the operation system. Value of `RuntimeInformation.OSDescription`. |
| host.os.platform | string | Operating system platform. Value of `Environment.OSVersion.Platform`. |
| host.os.version | string | Operating system version. Value of `Environment.OSVersion.Version`. |
| container.id | string | The id of the container the process runs in. Found once, on Linux, from `/proc/self/cgroup` (cgroup v1 and v2) and, with cgroup v2, the mounts in `/proc/self/mountinfo`, the way the Elastic APM agents do. Left out when the process is not in a container, or the name found is not a container id. `container.id` of `OTEL_RESOURCE_ATTRIBUTES` wins. Left out with `IncludeHost` set to `false`. |


## Process fields [_process_fields]

::::{note}
Can be disabled via configuration.
::::


| Field | Type | Description |
| --- | --- | --- |
| process.name | string | The current process name. From `Process.GetCurrentProcess()`. |
| process.pid | long | The current process ID. From `Process.GetCurrentProcess()`. |
| process.thread.id | long | Current thread ID. Value of `Thread.CurrentThread.ManagedThreadId`. |
| process.thread.name | string | Name of the thread. From `Thread.CurrentThread.Name`. |


## User fields [_user_fields]

::::{note}
Can be disabled via configuration.
::::


| Field | Type | Description |
| --- | --- | --- |
| user.domain | string | The current domain, either the machine name or a Windows domain. Value of `Environment.UserDomainName`. |
| user.id | string | Current user principal name, if set. Value of `Thread.CurrentPrincipal.Identity.Name`. |
| user.name | string | The current user. Value of `Environment.UserName`. |


