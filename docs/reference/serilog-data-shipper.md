---
applies_to:
  stack: ga
  serverless: ga
mapped_pages:
  - https://www.elastic.co/guide/en/ecs-logging/dotnet/current/serilog-data-shipper.html
---

# Elastic.Serilog.Sinks [serilog-data-shipper]

A [Serilog](https://serilog.net/) sink that writes logs directly to [Elasticsearch](https://www.elastic.co/elasticsearch/) or [Elastic Cloud](https://www.elastic.co/cloud)

## Installation [_installation_6]

Add a reference to the `Elastic.Serilog.Sinks` package:

```xml
<PackageReference Include="Elastic.Serilog.Sinks" Version="8.6.0" />
```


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
.WriteTo.ElasticCloud("cloudId", "cloudUser", "cloudPass", opts =>
```

`opts` is an instance of `ElasticsearchSinkOptions` with the following options


## Configuration [_configuration_2]

| Option | Description |
| --- | --- |
| `Transport` | An instance of `Elastic.Transport` that dictates where the sink sends its data and how it connects, for instance the `Transport` of an Elasticsearch client. Defaults to `http://localhost:9200` |
| `DataStream` | Where to write data, defaults to the `logs-dotnet-default` data stream. |
| `BootstrapMethod` | Whether the sink should attempt to install component and index templates to ensure the data stream has ECS mappings. Can be either `None` (the default), `Silent` (attempt but fail silently), `Failure` (attempt and report a failure to the logging failure listener). The templates are registered in the background: creating the sink does not wait for Elasticsearch, so the first events can be sent before the templates exist. |
| `TextFormatting` | Allows explicit control of over the `EcsTextFormatterConfiguration` used to emit ECS json documents. See [`Elastic.CommonSchema.Serilog`](https://github.com/elastic/ecs-dotnet/tree/main/src/Elastic.CommonSchema.Serilog) for available options. |
| `ConfigureChannel` | A callback receiving the `DatastreamChannelOptions` which allows you to control sizing, backpressure etc. This is also where the ingest pipeline is set, `channelOpts.Pipeline = "my-pipeline"`. See [`Elastic.Ingest.Elasticsearch`](https://github.com/elastic/elastic-ingest-dotnet/blob/main/src/Elastic.Ingest.Elasticsearch/README.md#elasticingestelasticsearch) for more information. |

Note that you can also pass `ElasticsearchSinkOptions` directly

```csharp
.WriteTo.Elasticsearch(new ElasticsearchSinkOptions(client.Transport))
```

This allows you to reuse the `Transport` used by the Elasticsearch Client for instance.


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


## ECS aware message templates [_ecs_aware_message_templates_4]

This sink by proxy of its formatter allows you to set ECS fields directly from the message template using properties that adhere to the [https://messagetemplates.org/](https://messagetemplates.org/) format.

The available ECS message template properties are listed under `LogTemplateProperties.*` e.g `LogTemplateProperties.TraceId`

```csharp
Log.Information("The time is {TraceId}", "my-trace-id");
```

Will override `trace.id` on the resulting ECS json document.


## When events cannot be delivered

The sink reports events that it could not export to Serilog's failure listener. With `FallbackChain` (in Serilog 4.3, which this repository builds against) the events go to a second sink, for instance a file that [Filebeat](https://www.elastic.co/beats/filebeat) or Elastic Agent ships later:

```csharp
.WriteTo.FallbackChain(
	wt => wt.Elasticsearch(new[] { new Uri("http://localhost:9200") }, opts => { /* ... */ }),
	wt => wt.File(new EcsTextFormatter(), "failed-logs.json")
)
```

A bulk request that Elasticsearch answers with `429` or `503` is sent again, up to `BufferOptions.ExportMaxRetries` times (`maxRetries` in `appsettings.json`). A request that throws, for instance because the node is down, is not sent again, as it may have reached the cluster and would be indexed twice: its events are handed to the failure listener, and `ConfigureChannel` with `ExportExceptionCallback` receives the exception.

## Troubleshooting [_troubleshooting]

In case of issues, you can enable the [Serilog Self-Log feature](https://github.com/serilog/serilog/wiki/Debugging-and-Diagnostics#selflog) to expose any error you might have encountered.


## Comparison with [`Serilog.Sinks.Elasticsearch`](https://github.com/serilog-contrib/serilog-sinks-elasticsearch) [_comparison_with_serilog_sinks_elasticsearchhttpsgithub_comserilog_contribserilog_sinks_elasticsearch]

* `Serilog.Sinks.Elasticsearch` is an amazing community led sink that has a ton of options and works against older Elasticsearch versions `< 8.0`.
* `Serilog.Sinks.Elasticsearch` is unofficially supported by Elastic with some of the .NET team helping to maintain it.
* `Elastic.Serilog.Sinks` is **officially** supported by Elastic and was purposely built to adhere to newer best practices around logging, data streams and ILM.
* `Elastic.Serilog.Sinks` is purposely built to have fewer configuration options and be more prescriptive than `Serilog.Sinks.Elasticsearch`.
* That is not to say there aren’t plenty of configuration hooks in `Elastic.Serilog.Sinks`

### Notable absent features: [_notable_absent_features]

* `Elastic.Serilog.Sinks` only works with `Elasticsearch 8.x` and up.
* This is because the bootstrapping (`BootstrapMethod`) attempts to load templates built for Elasticsearch 8.0 and up.
* `Elastic.Serilog.Sinks` has only one way it emits data to Elasticsearch confirming to the [ecs-logging specification](https://github.com/elastic/ecs-logging)
* That doesn’t mean you can not introduce your own additional properties though.
* `Elastic.Serilog.Sinks` has no durable mode.
* If you need higher guarantees on log delivery use [`Serilog.Sinks.File`](https://github.com/serilog/serilog-sinks-file) with our [ECS log formatter](https://www.nuget.org/packages/Elastic.CommonSchema.Serilog/) for Serilog and use [filebeat](https://www.elastic.co/beats/filebeat) to ship these logs.
* Check out [Elastic Agent and Fleet](docs-content://reference/fleet/index.md) to simplify collecting logs and metrics on the edge.

If you miss a particular feature from `Serilog.Sinks.Elasticsearch` in `Elastic.Serilog.Sinks` please open a [feature request](https://github.com/elastic/ecs-dotnet/issues/new?assignees=&labels=enhancement&template=feature_request.md&title=%5BFEATURE%5D)! We’d love to grow this sink organically moving forward.
