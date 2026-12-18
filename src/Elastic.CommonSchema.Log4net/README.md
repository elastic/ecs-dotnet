# Elastic Common Schema log4net Layout

This Layout implementation formats a log4net event into a JSON representation that adheres to the Elastic Common Schema specification.

## Packages

The .NET assemblies are published to NuGet under the package name [Elastic.CommonSchema.Log4net](http://nuget.org/packages/Elastic.CommonSchema.Log4net)

## How to use from configuration

Specify layout type in appender's configuration:

```xml
<log4net>
    <root>
        <level value="INFO" />
        <appender-ref ref="ConsoleAppender" />
    </root>
    <appender name="ConsoleAppender" type="log4net.Appender.ConsoleAppender">
        <layout type="Elastic.CommonSchema.Log4net.EcsLayout, Elastic.CommonSchema.Log4net" />
    </appender>
</log4net>
```

## How to use from API

```csharp
var hierarchy = (Hierarchy)LogManager.CreateRepository(Guid.NewGuid().ToString());
var appender = new ConsoleAppender { Layout = new EcsLayout() }; // Use the ECS layout.
hierarchy.Root.AddAppender(appender);
hierarchy.Root.Level = Level.All;
hierarchy.Configured = true;
```

The `Layout = new EcsLayout()` line then instructs log4net to use ECS layout.
The sample above uses the console appender, but you are free to use any appender of your choice, perhaps consider using a
filesystem target and [Elastic Filebeat](https://www.elastic.co/downloads/beats/filebeat) for durable and reliable ingestion.

### ECS Aware Properties

Any valid ECS log template properties that is available under `LogTemplateProperties.*` e.g `LogTemplateProperties.TraceId`
is supported and will directly set the appropriate ECS field.

## Output

Apart from [mandatory fields](https://www.elastic.co/guide/en/ecs/current/ecs-guidelines.html#_general_guidelines), the output contains additional data:

- `labels` is taken from the string and boolean properties, and the message template (`MessageTemplate`) and arguments of a formatted message
- `log.origin.file.name` is taken from `LocationInformation`
- `log.origin.file.line` is taken from `LocationInformation`
- `log.origin.function` is taken from `LocationInformation`
- `event.created` is taken from timestamp
- `event.timezone` is equal to local timezone
- `host.name` is taken from the `log4net:HostName` property (log4net sets it to the machine name, and you can set it in `GlobalContext`). It is set on each event: it does not change the host of other events
- `host.hostname` is the machine name, or `host.name` in `OTEL_RESOURCE_ATTRIBUTES`, or `ELASTIC_APM_HOST_NAME`, when one of those is set
- `process.thread.id` is taken from `ThreadName` if it has numeric value
- `process.thread.name` is taken from `ThreadName` if it doesn't have numeric value
- `service.name` is taken from entry or calling assembly
- `service.version` is taken from entry or calling assembly
- `error.message` is taken from `ExceptionObject`
- `error.type` is taken from `ExceptionObject`
- `error.stacktrace` is taken from `ExceptionObject`
- `metadata` is taken from the other properties, such as numbers

ECS fields set from a property, such as `host.os.family` or `service.version` (see ECS aware properties), apply to the event that carries them only.

The layout writes the JSON straight to the appender's writer, without building a string first. The output and the new line after each event are the same as before.

Sample log event output (formatted for readability):

```json
{
  "@timestamp": "2026-12-18T21:13:41.566437+01:00",
  "log.level": "INFO",
  "message": "Hi! Welcome",
  "ecs.version": "9.3.0",
  "log": {
    "logger": "MyApp.Program",
    "origin.file.line": 17,
    "origin.file.name": "C:\\Development\\MyApp\\Program.cs",
    "origin.function": "Main"
  },
  "labels": {
    "MessageTemplate": "{0}! Welcome",
    "0": "Hi"
  },
  "event": {
    "created": "2026-12-18T21:13:41.566437+01:00",
    "timezone": "Central European Standard Time"
  },
  "host": {
    "os": {
      "full": "macOS 26.7.3",
      "platform": "Unix",
      "version": "26.7.3"
    },
    "architecture": "Arm64",
    "hostname": "LAPTOP",
    "name": "LAPTOP"
  },
  "process": {
    "name": "MyApp",
    "pid": 85751,
    "thread.id": 1,
    "title": ""
  },
  "service": {
    "name": "MyApp",
    "type": "dotnet",
    "version": "1.0.0"
  },
  "user": {
    "domain": "company",
    "name": "me"
  },
  "metadata": {
    "Order": 7
  }
}
```

## Copyright and License

This software is Copyright (c) 2014-2020 by Elasticsearch BV.

This is free software, licensed under: [The Apache License Version 2.0](https://github.com/elastic/ecs-dotnet/blob/main/license.txt).
