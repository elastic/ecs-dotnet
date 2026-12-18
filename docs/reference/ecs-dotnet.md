---
applies_to:
  stack: ga
  serverless: ga
mapped_pages:
  - https://www.elastic.co/guide/en/ecs-logging/dotnet/current/ecs-dotnet.html
---

# .NET model of ECS [ecs-dotnet]

The `Elastic.CommonSchema` project contains a full C# representation of the [Elastic Common Schema (ECS)](https://github.com/elastic/ecs). The intention of this library is to form a reliable and correct basis for integrating into Elasticsearch, using both Microsoft .NET and ECS.

These types can be used either as-is or in conjunction with the [Official .NET clients for Elasticsearch](https://github.com/elastic/elasticsearch-net). The types are annotated with the corresponding `DataMember` attributes, enabling out-of-the-box serialization support with the Elasticsearch.net clients.


## Installation [_installation]

Add a reference to the Elastic.CommonSchema package:

```xml
<PackageReference Include="Elastic.CommonSchema" Version="8.6.0" />
```

::::{tip}
Use [Elastic.Ingest.Elasticsearch.CommonSchema](https://github.com/elastic/ecs-dotnet/tree/main/src/Elastic.Ingest.Elasticsearch.CommonSchema) to easily persist ECS documents to Elasticsearch or Elastic Cloud.
::::



### Versioning [_versioning]

The types follow one version of the [Elastic Common Schema](https://github.com/elastic/ecs): `EcsDocument.Version` (9.3.0 in the current source), which is also what a document writes to `ecs.version`. The templates that a [channel](ecs-ingest-channels.md) registers when it bootstraps are those of the same ECS version, so the schema in Elasticsearch and the documents agree.

The version of the NuGet package is the release version of the repository, not the ECS version.
