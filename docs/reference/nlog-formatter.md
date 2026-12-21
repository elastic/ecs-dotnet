---
applies_to:
  stack: ga
  serverless: ga
mapped_pages:
  - https://www.elastic.co/guide/en/ecs-logging/dotnet/current/nlog-formatter.html
---

# NLog layout [nlog-formatter]

This Layout implementation formats an NLog event into a JSON representation that adheres to the Elastic Common Schema specification.

To send the events straight to Elasticsearch instead of writing them to a file or the console, use the [`ElasticsearchTarget`](nlog-data-shipper.md).

## Installation [_installation_3]

Add a reference to the Elastic.CommonSchema.NLog package:

```xml
<PackageReference Include="Elastic.CommonSchema.NLog" Version="9.0.0" />
```


## Usage [_usage_3]

### Setup programatically [_setup_programatically]

```csharp
Layout.Register<EcsLayout>("EcsLayout"); // Register the ECS layout.
var config = new LoggingConfiguration();
var consoleTarget = new ConsoleTarget("console") { Layout = new EcsLayout() };  // Use the ECS layout.
config.AddRule(LogLevel.Debug, LogLevel.Fatal, consoleTarget);
LogManager.Configuration = config;
var logger = LogManager.GetCurrentClassLogger();
```

In the code snippet above `Layout.Register<EcsLayout>("EcsLayout")` registers the `EcsLayout` with NLog. The `Layout = new EcsLayout()` line then instructs NLog to use the registered layout. The sample above uses the console target, but you are free to use any target of your choice; perhaps consider using a filesystem target and [Elastic Filebeat](https://www.elastic.co/downloads/beats/filebeat) for durable and reliable ingestion.


### Setup using NLog.config [_setup_using_nlog_config]

```xml
<nlog>
  <extensions>
    <add assembly="Elastic.Apm.NLog"/>
    <add assembly="Elastic.CommonSchema.NLog"/>
  </extensions>
  <targets>
    <target name="console" type="console">
      <layout xsi:type="EcsLayout">
        <metadata name="MyProperty" layout="MyPropertyValue" /> <!-- repeated, optional -->
        <label name="MyLabel" layout="MyLabelValue" />          <!-- repeated, optional -->
        <tag layout="MyTagValue" />                             <!-- repeated, optional -->
      </layout>
    </target>
  </targets>
  <rules>
    <logger name="*" minLevel="Debug" writeTo="Console" />
  </rules>
</nlog>
```



## EcsLayout Parameter Options [_ecslayout_parameter_options]

Every option is an NLog layout unless it says otherwise, so it can use layout renderers. An option with no default is not set.

| Option | Default | Sets |
|---|---|---|
| `IncludeEventProperties` | `true` | Plain boolean. Event properties become `metadata` (and `labels` for strings and booleans) |
| `IncludeScopeProperties` | `false` | Plain boolean. Scope context properties become `metadata` |
| `ExcludeProperties` | | Comma separated names of properties to leave out |
| `IncludeAspNetProperties` | `true` | Plain boolean. The ASP.NET options below only apply when the NLog.Web layout renderers are registered |
| `IncludeDefaultAgent` | `false` | Plain boolean. Set `agent.type` and `agent.version` to this library. Leave it off for a file: the collector is the agent. `ElasticsearchTarget` turns it on |
| `MessageTemplate` | `${onhasproperties:${message:raw=true}}` | The top level `MessageTemplate` field |
| `EventAction` | `${event-properties:EventName}` | `event.action` |
| `EventCode` | `${event-properties:EventId}` | `event.code` |
| `EventCategory`, `EventId`, `EventKind`, `EventSeverity`, `EventDurationMs` | | `event.category`, `event.id`, `event.kind`, `event.severity`, `event.duration`. `EventDurationMs` defaults to `${aspnet-request-duration}` with NLog.Web 5 or later |
| `AgentId`, `AgentName`, `AgentType`, `AgentVersion` | | `agent.*` |
| `ProcessExecutable` | `${processname:FullName=true}` | `process.executable` |
| `ProcessId` | `${processid}` | `process.pid` |
| `ProcessName` | `${processname:FullName=false}` | `process.name` |
| `ProcessThreadId` | `${threadid}` | `process.thread.id` |
| `ProcessThreadName` | | `process.thread.name` |
| `ProcessTitle` | `${processinfo:MainWindowTitle:whenEmpty=${assembly-version:cached=true}}` | `process.title` |
| `ServerAddress`, `ServerDomain`, `ServerIp` | | `server.*` |
| `ServerUser` | `${environment-user}` | `server.user.name` |
| `HostId`, `HostIp` | | `host.id`, `host.ip` |
| `HostName` | `${hostname}` | `host.hostname` |
| `LogOriginCallSiteMethod` | `${exception:format=method}` | `log.origin.function` |
| `LogOriginCallSiteFile` | `${exception:format=source}` | `log.origin.file.name` |
| `LogOriginCallSiteLine` | | `log.origin.file.line` |
| `ApmTraceId`, `ApmSpanId` | The trace id and span id of `Activity.Current` | `trace.id`, `span.id`. With `Elastic.Apm.NLog` loaded the defaults are `${ElasticApmTraceId}` and `${ElasticApmSpanId}` |
| `ApmTransactionId` | `${ElasticApmTransactionId}` when `Elastic.Apm.NLog` is loaded, otherwise none | `transaction.id` |
| `ApmServiceName`, `ApmServiceNodeName`, `ApmServiceVersion` | `${ElasticApmServiceName}`, `${ElasticApmServiceNodeName}`, `${ElasticApmServiceVersion}` | `service.name`, `service.node.name`, `service.version`. Same condition as above |
| `ServiceEnvironment` | | `service.environment` |
| `HttpRequestId` | `${aspnet-TraceIdentifier}` | `http.request.id` |
| `HttpRequestMethod` | `${aspnet-request-method}` | `http.request.method` |
| `RequestBodyBytes` | `${aspnet-request-contentlength}` | `http.request.body.bytes` |
| `HttpRequestReferrer` | `${aspnet-request-referrer}` | `http.request.referrer` |
| `HttpResponseStatusCode` | `${aspnet-response-statuscode}` | `http.response.status_code` |
| `UrlScheme` | `${aspnet-request-url:IncludeScheme=true:IncludeHost=false:IncludePath=false}` | `url.scheme` |
| `UrlDomain` | `${aspnet-request-url:IncludeScheme=false:IncludeHost=true:IncludePath=false}` | `url.domain` |
| `UrlPath` | `${aspnet-request-url:IncludeScheme=false:IncludeHost=false:IncludePath=true}` | `url.path` |
| `UrlPort` | `${aspnet-request-url:IncludeScheme=false:IncludeHost=false:IncludePath=false:IncludePort=true}` | `url.port` |
| `UrlQuery` | `${aspnet-request-url:IncludeScheme=false:IncludeHost=false:IncludePath=false:IncludeQueryString=true}` | `url.query` |
| `UrlUserName` | `${aspnet-user-identity}` | `url.username` |

The `<metadata>`, `<label>` and `<tag>` elements add your own fields, as in the example above. In code, `EnrichAction` (an `Action<EcsDocument, LogEventInfo>`) changes the document last, before it is written.


## ECS Aware Message Templates [_ecs_aware_message_templates_3]

Additionally any valid ECS log template properties that is available under `LogTemplateProperties.*` e.g `LogTemplateProperties.TraceId` is supported and will directly set the appropriate ECS fields.

```csharp
logger.Info("The time is {TraceId}", "my-trace-id");
```

Will override `trace.id` on the resulting ECS json document.


## Example output from EcsLayout [_example_output_from_ecslayout]

An example of the output is given below (one line in the real output, formatted here for reading; the values depend on the machine):

```json
{
  "@timestamp": "2026-12-18T21:16:09.1504+01:00",
  "log.level": "Info",
  "message": "Info X 2.2",
  "ecs.version": "9.3.0",
  "log": {
    "logger": "MyApp.Program"
  },
  "labels": {
    "ValueX": "X"
  },
  "event": {
    "created": "2026-12-18T21:16:09.1504+01:00",
    "severity": 6,
    "timezone": "Central European Standard Time"
  },
  "host": {
    "os": {
      "full": "macOS 26.7.3",
      "platform": "Unix",
      "version": "26.7.3"
    },
    "architecture": "Arm64",
    "hostname": "LAPTOP"
  },
  "process": {
    "executable": "/usr/local/share/dotnet/dotnet",
    "name": "dotnet",
    "pid": 88343,
    "thread.id": 1,
    "title": "1.0.0.0"
  },
  "server": {
    "user": {
      "name": "me"
    }
  },
  "service": {
    "name": "MyApp",
    "type": "dotnet",
    "version": "1.0.0"
  },
  "metadata": {
    "SomeY": 2.2
  },
  "MessageTemplate": "Info {ValueX} {SomeY}"
}
```


