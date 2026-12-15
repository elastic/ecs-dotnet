---
applies_to:
  stack: ga
  serverless: ga
mapped_pages:
  - https://www.elastic.co/guide/en/ecs-logging/dotnet/current/extensions-logging-data-shipper.html
---

# Elastic.Extensions.Logging [extensions-logging-data-shipper]

Elastic logger provider for Microsoft.Extensions.Logging.

Writes direct to Elasticsearch using the [Elastic Common Schema (ECS)][Elastic Common Schema (ECS)](ecs://reference/index.md)), with semantic logging of structured data from message and scope values. The results can be viewed and queried in the Kibana console.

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

Once you have sent some log event, open Kibana (e.g. [http://localhost:5601/](http://localhost:5601/)) and define an index pattern for "dotnet-*" with the time filter "@timestamp".

You can then discover the log events for the index. Some useful columns to add are `log.level`, `log.logger`, `event.code`, `message`, `tags`, and `process.thread.id`.

If you are running multiple applications or on multiple servers, you might want to include `service.type`, `service.version`, and `host.hostname`.

Additional fields are defined below, and all individual message and scope values are logged as `labels.*` custom key/value pairs, e.g. `labels.CustomerId`.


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


## Configuration settings [_configuration_settings]

The logger provider will be automatically configured with any logging settings under the alias `Elasticsearch`.

The following default settings are used.

```json
{
  "Logging": {
    "Elasticsearch": {
      "IncludeHost": true,
      "IncludeProcess": true,
      "IncludeScopes": true,
      "IncludeUser": true,
      "Index": "dotnet-{0:yyyy.MM.dd}",
      "IndexOffset": null,
      "IsEnabled": true,
      "ListSeparator": ", ",
      "MapCorrelationValues": true,
      "Tags": [],
      "ShipTo": {
        "NodePoolType": "SingleNode",
        "NodeUris": [ "http://localhost:9200" ]
      }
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
| Index | format | Format string used to generate the Elasticsearch `index`, using the current timestamp. Default is `dotnet-{0:yyyy.MM.dd}`. |
| IndexOffset | timespan | Override to set the offset used to generate the `index`. Default value is `null`, which uses the system local offset; use `"00:00&"` for UTC. |
| IsEnabled | boolean | Default `true`; set to `false` to disable the logger. |
| ListSeparator | string | Separator to use for `IEnumerable` in `labels.*` values. Default is `", "`. |
| Tags | array | Additional tags to include in the message. Useful to specify the environment or other details, e.g. `[ "Staging", "Priority"]` |

The ShipTo settings can have the following properties, depending on the type of connection pool.

| Setting | Type | Description |
| --- | --- | --- |
| ApiKey | string | API Key, where connection pool type is Cloud, and authenticating via API Key. |
| CloudId | string | Cloud ID, where connection pool type is Cloud. |
| NodePoolType | enum | Default is `SingleNode`, or `Sniffing` for multiple nodes, or `Cloud` if `CloudId` is provided. Other supported values are `Static` or `Sticky`. |
| NodeUris | array | URI(s) of the Elasticsearch nodes to connect to. Default is a single node `[ "http://localhost:9200" ]` |
| Password | string | Password, where connection pool type is Cloud, and authenticating via username/password. |
| Username | string | Username, where connection pool type is Cloud, and authenticating via username/password. |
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

## Output - Elastic Common Schema (ECS) [_output_elastic_common_schema_ecs]

Log messages sent to Elasticsearch follow the [Elastic Common Schema (ECS)][Elastic Common Schema (ECS)](ecs://reference/index.md)).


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
      "type": "Elastic.Extensions.Logging.LoggerProvider"
    },
    "ecs": {
      "version": "1.5.0"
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
      "type": "HelloElasticsearch",
      "version": "1.0.0"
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
| labels.* | string | Custom key/value pairs of all named parameter values and named scope values. All values are strings (no nested objects). |

Label values can be accessed by their key, for example if the message, or scope, includes a parameter CustomerId, then the value will be logged as `labels.CustomerId` can be searched in Kibana using "labels.CustomerId: 12345".

**Example:**

The following will generate two labels, `labels.EndTime` from the message and `labels.CustomerId` from the scope:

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
| *other values* | The result of `ToString()`, including scalar values, e.g. the number `5.3` is logged as the string "5.3" |

**(1) See [https://docs.microsoft.com/en-us/dotnet/standard/datetime/choosing-between-datetime**](https://docs.microsoft.com/en-us/dotnet/standard/datetime/choosing-between-datetime**)


## Agent fields [_agent_fields]

These identify the version of the logger provider being used.

| Field | Type | Description |
| --- | --- | --- |
| agent.type | string | Name of the logger provider assembly, `Elastic.Extensions.Logging.LoggerProvider`. |
| agent.version | string | Informational version number of the logger assembly, e.g. `1.1.1+bd3ad63`. |
| ecs.version | string | Version of ECS standard used, currently `1.5`. |


## Service fields [_service_fields]

This identifies the application/service that is running and generating the logs.

The values are pulled from the entry assemb, `Assembly.GetEntryAssembly()`, using the `Name` and `AssemblyInformationalVersionAttribute` values (if informational version is not set it falls back to assembly `Version`).

| Field | Type | Description |
| --- | --- | --- |
| service.type | string | Name of the entry assembly, `HelloElasticsearch`. |
| service.version | string | Informational version number of the entry assembly, e.g. `1.2.0-beta.1+79d095a`. |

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


