---
applies_to:
  stack: ga
  serverless: ga
mapped_pages:
  - https://www.elastic.co/guide/en/ecs-logging/dotnet/current/data-shippers.html
---

# Data shippers [data-shippers]

Our datashippers integrate with logging frameworks to facilitate sending events (such as logs) to various outputs.

Currently these shippers support Elastic Cloud & Elasticsearch but other outputs are in the works.

| Shipper | Package |
|---|---|
| [Serilog sink](serilog-data-shipper.md) | `Elastic.Serilog.Sinks` |
| [Microsoft.Extensions.Logging provider](extensions-logging-data-shipper.md) | `Elastic.Extensions.Logging` |
| NLog target ([readme](https://github.com/elastic/ecs-dotnet/tree/main/src/Elastic.NLog.Targets)) | `Elastic.NLog.Targets` |
| [BenchmarkDotNet exporter](benchmark-dotnet-data-shipper.md) | `Elastic.CommonSchema.BenchmarkDotNetExporter` |

They all send through the [ECS ingest channels](ecs-ingest-channels.md).

## Durable delivery [_durable_delivery]

A shipper keeps the events it has not sent yet in memory. The Serilog sink, the NLog target and the Microsoft.Extensions.Logging provider can write each batch to a [disk spool](disk-spooling.md) first, so that a crash or an Elasticsearch outage that outlasts the retries does not lose it. The spool is off until you set a directory. The BenchmarkDotNet exporter has no spool.
