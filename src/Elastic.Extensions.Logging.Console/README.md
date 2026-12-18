# Elastic.Extensions.Logging.Console

This package includes formatters and extension methods for `Microsoft.Extensions.Logging.Console` to make it easy to write ECS formatted logs to console output.

May be used with `Elastic.Extensions.Logging` to write ECS documents directly to Elasticsearch / Elastic Cloud.


## Usage

The console logging provider and formatter can be set up using a simple extension method.

```csharp
.ConfigureLogging((_, loggingBuilder) => loggingBuilder.AddEcsConsole())
```

Or indirectly using the types provided in this package:

```csharp
.ConfigureLogging((_, loggingBuilder) =>
{
	loggingBuilder.AddConsole(c=> c.FormatterName = "ecs");
	loggingBuilder.AddConsoleFormatter<EcsConsoleFormatter, EcsConsoleFormatterOptions>();
})
```

`AddEcsConsole` writes events of level `Warning` and above to standard error and the rest to standard output; pass a different `stdErrorThreshold` to change that.

## What the output has

Each event is one line of JSON, an ECS document, with the same fields as the documents of `Elastic.Extensions.Logging`
(see its [README](https://github.com/elastic/ecs-dotnet/blob/main/src/Elastic.Extensions.Logging/README.md#output---elastic-common-schema-ecs) for the field list), with these differences:

- No `agent` fields: those are for a provider that ships the events itself.
- `service.name` and `service.environment` come from `IHostEnvironment` (`ApplicationName` and `EnvironmentName`) when the application has a host, unless the OpenTelemetry or Elastic APM settings give them. Without a host the entry assembly name and the `ASPNETCORE_ENVIRONMENT` or `DOTNET_ENVIRONMENT` environment variable are used.
- Named values of a message template or a scope are `labels.*` when they are strings and `metadata.*` when they are numbers, so a number can be filtered and aggregated.
- `container.id` is added when the process runs in a Linux container (`IncludeHost` controls it).
- The options of `EcsConsoleFormatterOptions` are `IncludeHost`, `IncludeProcess`, `IncludeUser`, `IncludeActivityData`, `Tags`, `ListSeparator` and `MapCustom`, and `IncludeScopes` of the console formatter.

All the ways of logging that Microsoft calls [high performance logging](https://learn.microsoft.com/en-us/dotnet/core/extensions/logging/high-performance-logging)
(`LoggerMessage.Define`, `[LoggerMessage]` and scopes from a template) work with this formatter: they reach it as the same list of values as the extension methods.
