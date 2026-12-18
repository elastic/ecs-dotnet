---
applies_to:
  stack: ga
  serverless: ga
mapped_pages:
  - https://www.elastic.co/guide/en/ecs-logging/dotnet/current/serilog-formatter.html
---

# Serilog formatter [serilog-formatter]

This `ITextFormatter` implementation formats a Serilog event into a JSON representation that adheres to the Elastic Common Schema specification.

## Installation [_installation_2]

Add a reference to the [Elastic.CommonSchema.Serilog](http://nuget.org/packages/Elastic.CommonSchema.Serilog) package:

```xml
<PackageReference Include="Elastic.CommonSchema.Serilog" Version="8.6.0" />
```


## Usage [_usage_2]

```csharp
var logger = new LoggerConfiguration()
    .WriteTo.Console(new EcsTextFormatter())
    .CreateLogger();
```

In the code snippet above `new EcsTextFormatter()` enables the text formatter and instructs Serilog to format the event as JSON. The sample above uses the Console sink, but you are free to use any sink of your choice, perhaps consider using a filesystem sink and [Elastic Filebeat](https://www.elastic.co/downloads/beats/filebeat) for durable and reliable ingestion.

In ASP.NET (core) applications

```csharp
.UseSerilog((ctx, services, config) =>
{
	config
		.ReadFrom.Configuration(ctx.Configuration)
		.Enrich.WithEcsHttpContext(services.GetRequiredService<IHttpContextAccessor>())
		.WriteTo.Async(a => a.Console(new EcsTextFormatter()));
})
```

The `WithEcsHttpContext` ensures logs will be enriched with `HttpContext` data.

Register the accessor with `services.AddHttpContextAccessor()` (`builder.Services.AddHttpContextAccessor()` in a minimal API) and resolve it from the services that `UseSerilog` passes in (`GetRequiredService` is in `Microsoft.Extensions.DependencyInjection`).

An example of the output is given below (the values are examples; `ecs.version` is that of the ECS version of the package):

```json
{
  "@timestamp": "2026-12-18T21:21:46.5474510+01:00",
  "log.level": "Information",
  "message": "Info \"X\" 2.2",
  "ecs.version": "9.3.0",
  "log": {
    "logger": "Elastic.CommonSchema.Serilog"
  },
  "labels": {
    "MessageTemplate": "Info {ValueX} {SomeY}",
    "ValueX": "X"
  },
  "event": {
    "created": "2026-12-18T21:21:46.5474510+01:00",
    "severity": 2,
    "timezone": "Central European Standard Time"
  },
  "host": {
    "os": {
      "full": "Microsoft Windows 10.0.19045",
      "platform": "Win32NT",
      "version": "10.0.19045.0"
    },
    "architecture": "X64",
    "hostname": "LOCALHOST"
  },
  "process": {
    "name": "MyApp",
    "pid": 1440,
    "thread.id": 1,
    "title": ""
  },
  "service": {
    "name": "MyApp",
    "type": "dotnet",
    "version": "1.0.0"
  },
  "user": {
    "domain": "MyDomain",
    "name": "MyUserName"
  },
  "metadata": {
    "SomeY": 2.2
  }
}
```


## Configuration [_configuration]

| Option | Description |
| --- | --- |
| `IncludeHost`, `IncludeProcess`, `IncludeUser`, `IncludeActivityData` | Whether the document has the `host` (and `container`), `process` and `user` fields, and the trace fields from `System.Diagnostics.Activity.Current`. All default to `true`. |
| `MapHttpAdapter` | `null`. Expert option: a way to map an `HttpContextAccessor` to ECS fields. Use `Elastic.Serilog.Enrichers.Web` instead, see above. |
| `LogEventPropertiesToFilter` | A `Set<string>` of properties that should not be emitted as `labels.*` or `metadata.*` |
| `MessageFormatProvider` | An `IFormatProvider` that renders the values in `message`. |
| `MapCustom` | A `Func<EcsDocument, LogEvent, EcsDocument>` that runs last, after the properties of the event are on the document, and returns the document to write. See [Setting ECS fields from code](#serilog-formatter-ecs-fields). |


## Configuring the formatter in `appsettings.json`

With [Serilog.Settings.Configuration](https://github.com/serilog/serilog-settings-configuration) a sink that takes a formatter, such as Console or File, can build the `EcsTextFormatter` from the section. To set its options, give the formatter as an object with its `type` and its `configuration`:

```json
{
  "Serilog": {
    "WriteTo": [
      {
        "Name": "Console",
        "Args": {
          "formatter": {
            "type": "Elastic.CommonSchema.Serilog.EcsTextFormatter, Elastic.CommonSchema.Serilog",
            "configuration": {
              "IncludeHost": false,
              "IncludeProcess": false,
              "IncludeUser": false,
              "IncludeActivityData": false
            }
          }
        }
      }
    ]
  }
}
```

`"formatter": "Elastic.CommonSchema.Serilog.EcsTextFormatter, Elastic.CommonSchema.Serilog"` builds the formatter with its defaults. Keys next to `formatter` in `Args`, such as `includeHost`, are arguments of the sink and not of the formatter, so they do not change it. The names under `configuration` are the properties of `EcsTextFormatterConfiguration`.

## Setting ECS fields from code [serilog-formatter-ecs-fields]

Two hooks set fields that a template property cannot:

* `ForEcsDocument(EcsDocument)` on a logger attaches a prepared document to the events of that logger. A top level field that is set on the document, `Service` or `Tags` for instance, is used as it is; the fields that are not set are filled in as for any other event. The comparison is per top level field: a prepared `Service` with only a `Name` replaces the whole discovered `service`, it is not merged with it. The labels and the metadata of the document are copied, and the properties of the event are added next to them. A scalar log event property named `SpecialKeys.EcsDocument` does the same, for `Destructure.AsScalar<EcsDocument>()` for instance.
* `MapCustom` runs last, after the prepared document and the properties of the event.

```csharp
var checkout = logger.ForEcsDocument(new EcsDocument
{
	Service = new Service { Name = "checkout", Environment = "staging" },
	Tags = ["checkout"],
	Labels = new Labels { ["team"] = "payments" }
});
checkout.Warning("Payment {OrderId} failed", 42);
```

```csharp
var formatter = new EcsTextFormatter(new EcsTextFormatterConfiguration
{
	MapCustom = (doc, logEvent) =>
	{
		doc.AssignField("service.node.name", Environment.MachineName);
		return doc;
	}
});
```

Set a field of `host`, `service`, `container` or `ecs` with `AssignField`, as above, and not through `doc.Service.NodeName = ...`: documents share those objects until a field is assigned with `AssignField`, so writing to them directly changes the next documents too. Replacing the whole object, `doc.Service = new Service { ... }`, is safe.

## What a document has by default [serilog-formatter-defaults]

* `service.name` is the name of the entry assembly, unless `OTEL_SERVICE_NAME`, `OTEL_RESOURCE_ATTRIBUTES` (`service.name`) or `ELASTIC_APM_SERVICE_NAME` says otherwise. `service.environment` comes from `OTEL_RESOURCE_ATTRIBUTES` (`deployment.environment`), `ELASTIC_APM_ENVIRONMENT`, `ASPNETCORE_ENVIRONMENT` or `DOTNET_ENVIRONMENT`.
* On Linux `container.id` is read from the cgroup of the process, with cgroup v1 and v2.
* `agent` is not set: a formatter that writes to a file leaves it to the agent that collects the file. The data shipper, [`Elastic.Serilog.Sinks`](serilog-data-shipper.md), ships the events itself and sets `agent` to itself.
* A property of the event that is not an ECS field is written to `labels` when it is a string or a boolean, and to `metadata` for other values.

## ECS aware message templates [_ecs_aware_message_templates_2]

This formatter also allows you to set ECS fields directly from the message template using properties that adhere to the [https://messagetemplates.org/](https://messagetemplates.org/) format.

The available ECS message template properties are listed under `LogTemplateProperties.*` e.g `LogTemplateProperties.TraceId`

```csharp
Log.Information("The time is {TraceId}", "my-trace-id");
```

Will override `trace.id` on the resulting ECS json document.


