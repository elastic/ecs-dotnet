# Elastic.Serilog.Sinks

A [Serilog](https://serilog.net/) sink that writes logs directly to [Elasticsearch](https://www.elastic.co/elasticsearch/) or [Elastic Cloud](https://www.elastic.co/cloud/) using the Elastic Common Schema.

**NOTE:** To use version `9.0.0` of the sink you need at least version `8.15.0` of the Elastic Stack.

## Example

There's a few ways that you can extend a `Serilog` `LoggerConfiguration`:

```csharp
Log.Logger = new LoggerConfiguration()
	.MinimumLevel.Debug()
	.Enrich.FromLogContext()
	// ... and one of the sinks below
	.CreateLogger();
```

**NOTE:** Don't forget we also publish an [`Elastic.Apm.SerilogEnricher`](https://github.com/elastic/ecs-dotnet/blob/main/src/Elastic.Apm.SerilogEnricher/README.md) for the Elastic APM Agent!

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
})
```
Writing to `Elastic Cloud`:
```csharp
.WriteTo.ElasticCloud("cloudId", "apiKey", opts =>
{
	opts.DataStream = new DataStreamName("logs", "console-example", "demo");
})
```

With a user name and password instead of an API key: `.WriteTo.ElasticCloud("cloudId", "cloudUser", "cloudPass", opts => ...)`.

`opts` is an instance of `ElasticsearchSinkOptions` with the following options


| Option | Description |
|-------|-------------|
| `Transport` | An instance of `Elastic.Transport` that dictates where the sink sends its data and how it connects, for instance the `Transport` of an Elasticsearch client. Defaults to `http://localhost:9200` |
| `DataStream` | Where to write data, defaults to the `logs-dotnet-default` data stream. |
| `BootstrapMethod` | Whether the sink should attempt to install component and index templates to ensure the data stream has ECS mappings. Can be be either `None` (the default), `Silent` (attempt but fail silently), `Failure` (attempt and fail with exceptions if bootstrapping fails). |
| `TextFormatting`| Allows explicit control over the `EcsTextFormatterConfiguration` used to emit ECS json documents. See [`Elastic.CommonSchema.Serilog`](https://github.com/elastic/ecs-dotnet/tree/main/src/Elastic.CommonSchema.Serilog) for available options. |
| `ConfigureChannel` | A callback receiving the `DatastreamChannelOptions` which allows you to control sizing, backpressure etc. This is also where the ingest pipeline is set, `channelOpts.Pipeline = "my-pipeline"`. See [`Elastic.Ingest.Elasticsearch`](https://github.com/elastic/elastic-ingest-dotnet/blob/main/src/Elastic.Ingest.Elasticsearch/README.md#elasticingestelasticsearch) for more information.

Note that you can also pass `ElasticsearchSinkOptions` directly

```csharp
.WriteTo.Elasticsearch(new ElasticsearchSinkOptions(client.Transport)
```

This allows you to reuse the `Transport` used by the Elasticsearch Client for instance.

### ECS Aware Message Templates

This sink by proxy of its formatter allows you to set ECS fields directly from the message template using properties that adhere to the
https://messagetemplates.org/ format.

The available ECS message template properties are listed under `LogTemplateProperties.*` e.g `LogTemplateProperties.TraceId`

```csharp
Log.Information("The time is {TraceId}", "my-trace-id");
```

Will override `trace.id` on the resulting ECS json document.

### Application Settings Configuration

This sink can be configured through `appsettings.json` when used in combination with [`Serilog.Settings.Configuration`](https://github.com/serilog/serilog-settings-configuration).

#### Elasticsearch appsettings configuration

When configuring through `appsettings` only the `bootstrapMethod` configuration is **required**

```json5
{
  "Serilog": {
    "Using": [ "Elastic.Serilog.Sinks" ],
    "MinimumLevel": { "Default": "Information" },
    "WriteTo": [
      {
        "Name": "Elasticsearch",
        "Args": {
          "bootstrapMethod": "Silent",
          "nodes": [ "http://elastichost:9200" ],
          "useSniffing": true,
          "apiKey": "<apiKey>",
          "username": "<username>",
          "password": "<password>",

          "ilmPolicy" : "my-policy",
          "dataStream" : "logs-dotnet-default",
          "includeHost" : true,
          "includeUser" : true,
          "includeProcess" : true,
          "includeActivity" : true,
          "filterProperties" : [ "prop1", "prop2" ],
          "proxy": "http://localhost:8200",
          "proxyUsername": "x",
          "proxyPassword": "y",
          "debugMode": false,

          //EXPERT settings, do not set unless you need to 
          "maxRetries": 3,
          "maxConcurrency": 20,
          "maxInflight": 100000,
          "maxExportSize": 1000,
          "maxLifeTime": "00:00:05",
          "fullMode": "Wait"
        }
      }
    ]
  }
}
```

The arguments are the parameter names of the `Elasticsearch` and `ElasticCloud` extension methods in `ConfigSinkExtensions`:

| Argument | Description |
|-------|-------------|
| `bootstrapMethod` | `None`, `Silent` or `Failure`: whether the sink installs the component and index templates, and what it does when that fails. |
| `nodes` / `endpoint` / `cloudId` | Where to write: the URLs of the nodes (`Elasticsearch`), the URL of the deployment or its cloud id (`ElasticCloud`). |
| `useSniffing` | Discover the other nodes of the cluster from the one given. |
| `apiKey`, `username` + `password` | Authentication. When both are set, the API key is used. |
| `dataStream` | The data stream to write to, `type-dataset-namespace`, for instance `logs-dotnet-default`. |
| `ilmPolicy` | The ILM policy for the data stream, when you do not want the default. |
| `includeHost`, `includeProcess`, `includeUser` | Whether the document has the `host`, `process` and `user` fields. All default to `true`. |
| `includeActivity` | Whether the document has `trace.id`, `transaction.id` and `span.id` from `System.Diagnostics.Activity.Current`. Defaults to `true`. |
| `filterProperties` | Names of log event properties that are not written to the document's `labels` or `metadata`. |
| `proxy`, `proxyUsername`, `proxyPassword` | An HTTP proxy to connect through. |
| `fingerprint` | The SHA-256 fingerprint of the certificate of the cluster, when it is self-signed. |
| `debugMode` | Keep the request and response of each call, to diagnose a problem. Do not leave it on. |
| `maxRetries`, `maxConcurrency`, `maxInflight`, `maxExportSize`, `maxLifeTime`, `fullMode` | The buffer: how often a failed export is retried, how many exports run at once, how many events wait to be exported, how many go into one request, how long a partly filled request waits, and what to do when the buffer is full (`Wait`, `DropNewest`, `DropOldest`, `DropWrite`). |

#### Elastic Cloud appsettings configuration

When configuring through `appsettings` only the `bootstrapMethod` configuration is **required**

Specify either `endpoint` or `cloudId`; with both set, `cloudId` takes precedence.

You'll need to specify either `apiKey` or `username` and `password`.

```json5
{
  "Serilog": {
    "Using": [ "Elastic.Serilog.Sinks" ],
    "MinimumLevel": { "Default": "Information" },
    "WriteTo": [
      {
        "Name": "ElasticCloud",
        "Args": {
          "bootstrapMethod": "Silent",
          "endpoint": "https://<redacted>.es.us-central1.gcp.cloud.es.io",
          "cloudId": "<cloudId>",
          "apiKey": "<apiKey>",
          "username": "<username>",
          "password": "<password>",
          
          "ilmPolicy" : "my-policy",
          "dataStream" : "logs-dotnet-default",
          "includeHost" : true,
          "includeUser" : true,
          "includeProcess" : true,
          "includeActivity" : true,
          "filterProperties" : [ "prop1", "prop2" ],
          "proxy": "http://localhost:8200",
          "proxyUsername": "x",
          "proxyPassword": "y",
          "debugMode": false,

          //EXPERT settings, do not set unless you need to 
          "maxRetries": 3,
          "maxConcurrency": 20,
          "maxInflight": 100000,
          "maxExportSize": 1000,
          "maxLifeTime": "00:00:05",
          "fullMode": "Wait"
        }
      }
    ]
  }
}
```


### When events cannot be delivered

The sink reports events that it could not export to Serilog's failure listener. With `FallbackChain` (in Serilog 4.3, which this repository builds against) the events go to a second sink, for instance a file that [Filebeat](https://www.elastic.co/beats/filebeat) or Elastic Agent ships later:

```csharp
.WriteTo.FallbackChain(
	wt => wt.Elasticsearch(new[] { new Uri("http://localhost:9200") }, opts => { /* ... */ }),
	wt => wt.File(new EcsTextFormatter(), "failed-logs.json")
)
```

A bulk request that Elasticsearch answers with `429` or `503` is sent again, up to `BufferOptions.ExportMaxRetries` times (`maxRetries` in `appsettings.json`). A request that throws, for instance because the node is down, is not sent again, as it may have reached the cluster and would be indexed twice: its events are handed to the failure listener, and `ConfigureChannel` with `ExportExceptionCallback` receives the exception.

### Comparison with [`Serilog.Sinks.Elasticsearch`](https://github.com/serilog-contrib/serilog-sinks-elasticsearch)

* `Serilog.Sinks.Elasticsearch` is an amazing community led sink that has a ton of options and works against older Elasticsearch versions `< 8.0`.
* `Serilog.Sinks.Elasticsearch` is unofficially supported by Elastic with some of the .NET team helping to maintain it.
* `Elastic.Serilog.Sinks` is **officially** supported by Elastic and was purposely built to adhere to newer best practices around logging, data streams and ILM.
* `Elastic.Serilog.Sinks` is purposely built to have fewer configuration options and be more prescriptive than `Serilog.Sinks.Elasticsearch`.
  * That is not to say there aren't plenty of configuration hooks in `Elastic.Serilog.Sinks` 

#### Notable absent features:
* `Elastic.Serilog.Sinks` only works with `Elasticsearch 8.x` and up. 
  * This is because the bootstrapping (`BootstrapMethod`) attempts to load templates built for Elasticsearch 8.0 and up. 
* `Elastic.Serilog.Sinks` has only one way it emits data to Elasticsearch conforming to the [ecs-logging specification](https://github.com/elastic/ecs-logging)
  * That doesn't mean you can not introduce your own additional properties though.
* `Elastic.Serilog.Sinks` has no durable mode. 
  * If you need higher guarantees on log delivery use [`Serilog.Sinks.File`](https://github.com/serilog/serilog-sinks-file) with our [ECS log formatter](https://www.nuget.org/packages/Elastic.CommonSchema.Serilog/) for Serilog and use [filebeat](https://www.elastic.co/beats/filebeat) to ship these logs.
  * Check out [Elastic Agent & Fleet](https://www.elastic.co/guide/en/fleet/current/fleet-overview.html) to simplify collecting logs and metrics on the edge.

If you miss a particular feature from `Serilog.Sinks.Elasticsearch` in `Elastic.Serilog.Sinks` please open a [feature request](https://github.com/elastic/ecs-dotnet/issues/new?assignees=&labels=enhancement&template=feature_request.md&title=%5BFEATURE%5D)! We'd love to grow this sink organically moving forward.

