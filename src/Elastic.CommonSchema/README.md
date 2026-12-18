# Elastic Common Schema .NET

The `Elastic.CommonSchema` project contains a full C# representation of [Elastic Common Schema](https://github.com/elastic/ecs) (ECS) - see [documentation](https://www.elastic.co/guide/en/ecs/current/index.html).

The intention is that this library forms a reliable and correct basis for integrations into Elasticsearch, that use both Microsoft .NET and ECS.

These types can be used in either as-is, or in conjunction with, the [Official .NET clients for Elasticsearch](https://github.com/elastic/elasticsearch-net). The types are annotated with the corresponding `DataMember` attributes, enabling out-of-the-box serialisation support with the Elasticsearch.net clients.


See also:

* [Elastic.Ingest.Elasticsearch.CommonSchema](https://github.com/elastic/ecs-dotnet/tree/main/src/Elastic.Ingest.Elasticsearch.CommonSchema) to easily persist ECS document to Elasticsearch or Elastic Cloud. 

## Packages

The .NET assemblies are published to NuGet under the package name [Elastic.CommonSchema](http://nuget.org/packages/Elastic.CommonSchema)

The main branch pushes new NuGet packages on successful CI builds to https://ci.appveyor.com/nuget/ecs-dotnet

## Versioning

The types follow one version of the [Elastic Common Schema](https://github.com/elastic/ecs): `EcsDocument.Version` (9.3.0 in the current source), which is also what a document writes to `ecs.version`. The templates that a [channel](https://github.com/elastic/ecs-dotnet/tree/main/src/Elastic.Ingest.Elasticsearch.CommonSchema) registers when it bootstraps are those of the same ECS version, so the schema in Elasticsearch and the documents agree.

The version of the NuGet package is the release version of the repository, not the ECS version.

## Getting started

### Installing

You can install Elastic.CommonSchema from the package manager console:

    PM> Install-Package Elastic.CommonSchema

Alternatively, simply search for Elastic.CommonSchema in the package manager UI.

### Usage

#### Creating an ECS event

Creating a new ECS event is as simple as newing up an instance:

```csharp
var ecsDocument = new EcsDocument
{
	Timestamp = DateTimeOffset.Parse("2019-10-23T19:44:38.485Z"),
	Dns = new Dns
	{
		Id = "23666",
		OpCode = "QUERY",
		Type = "answer",
		QuestionName = "www.example.com",
		QuestionType = "A",
		QuestionClass = "IN",
		QuestionRegisteredDomain = "example.com",
		HeaderFlags = new[] { "RD", "RA" },
		ResponseCode = "NOERROR",
		ResolvedIp = new[] { "10.0.190.47", "10.0.190.117" },
		Answers = new[]
		{
			new DnsAnswers
			{
				Data = "10.0.190.47",
				Name = "www.example.com",
				Type = "A",
				Class = "IN",
				Ttl = 59
			},
			new DnsAnswers
			{
				Data = "10.0.190.117",
				Name = "www.example.com",
				Type = "A",
				Class = "IN",
				Ttl = 59
			}
		}
	},
	Network = new Network
	{
		Type = "ipv4",
		Transport = "udp",
		Protocol = "dns",
		Direction = "outbound",
		CommunityId = "1:19beef+RWVW9+BEEF/Q45VFU+2Y=",
		Bytes = 126
	},
	Source = new Source { Ip = "192.168.86.26", Port = 5785, Bytes = 31 },
	Destination = new Destination { Ip = "8.8.4.4", Port = 53, Bytes = 95 },
	Client = new Client { Ip = "192.168.86.26", Port = 5785, Bytes = 31 },
	Server = new Server { Ip = "8.8.4.4", Port = 53, Bytes = 95 },
	Event = new Event
	{
		Duration = 122433000,
		Start = DateTimeOffset.Parse("2019-10-23T19:44:38.485Z"),
		End = DateTimeOffset.Parse("2019-10-23T19:44:38.607Z"),
		Kind = "event",
		Category = new[] { "network_traffic" }
	},
	Ecs = new Ecs { Version = "1.2.0" },
	Metadata = new Dictionary<string, object> { { "client", "ecs-dotnet" } }
};

```

### Dynamically assign ECS fields

Additionally ecs fields can be dynamically assigned through 

```csharp
ecsDocument.AssignField("orchestrator.cluster.id", "id");
```
This will assign `ecsDocument.Orchestrator.ClusterId` to `"id"` and automatically create a new `Orchestrator` instance if needed.

Any `string` or `boolean` value that is not a known `ecs` field will be assigned to `labels.*` everything else to `metadata.*`

### Serializing an ECS document

```csharp
string json = ecsDocument.Serialize();
byte[] utf8 = ecsDocument.SerializeToUtf8Bytes();
ecsDocument.Serialize(textWriter);   // writes the JSON of the document to a TextWriter, without the intermediate string
ecsDocument.Serialize(bufferWriter); // writes the UTF-8 bytes to an IBufferWriter<byte>
await ecsDocument.SerializeAsync(stream);
```

All of them write the same JSON. The `TextWriter` overload writes only the document: no new line.


### Documents made with defaults share some objects

`EcsDocument.CreateNewWithDefaults` gives every document the same `Host`, `Service`, `Container` and `Ecs` objects, because they come from a cache that is created once. `AssignField` copies them first when you set a field inside one of them (`host.os.family` for instance), so the other documents are not changed. Code that writes into the objects directly does not get that copy: `doc.Host.Name = "x"` changes the host of every document made from the same cache. Assign a new object (`doc.Host = new Host { Name = "x" }`) or use `AssignField("host.name", "x")` instead.

#### A note on the `Metadata` property

The C# `EcsDocument` type includes a property called `Metadata` with the signature:

```csharp
/// <summary>
/// Container for additional metadata against this event.
/// </summary>
[JsonPropertyName("metadata"), DataMember(Name = "metadata")]
public IDictionary<string, object> Metadata { get; set; }
```
This property is not part of the ECS specification, but is included as a means to index supplementary information.

#### Extending EcsDocument

In instances where using the `IDictionary<string, object> Metadata` property is not sufficient, or there is a clearer definition of the structure of the ECS-compatible document you would like to index, it is possible to subclass the `EcsDocument` object and provide your own property definitions.

Through `TryRead`/`ReceiveProperty`/`WriteAdditionalProperties` you can hook into the `EcsDocumentJsonConverter` and read/write additional properties.

```csharp
/// <summary>
/// An extended ECS document with an additional property
/// </summary>
[JsonConverter(typeof(EcsDocumentJsonConverterFactory))]
public class MyEcsDocument : EcsDocument
{
	[JsonPropertyName("my_root_property"), DataMember(Name = "my_root_property")]
	public MyCustomType MyRootProperty { get; set; }

	protected override bool TryRead(string propertyName, out Type type)
	{
		type = propertyName switch
		{
			"my_root_property" => typeof(MyCustomType),
			_ => null
		};
		return type != null;
	}

	protected override bool ReceiveProperty(string propertyName, object value) =>
		propertyName switch
		{
			"my_root_property" => null != (MyRootProperty = value as MyCustomType),
			_ => false
		};

	protected override void WriteAdditionalProperties(Action<string, object> write) => write("my_root_property", MyCustomType);
}
```

The Elastic.CommonSchema.BenchmarkDotNetExporter project takes this approach, in the [Domain source directory](https://github.com/elastic/ecs-dotnet/tree/main/src/Elastic.CommonSchema.BenchmarkDotNetExporter), where the BenchmarkDocument subclasses EcsDocument.

## Copyright and License

This software is Copyright (c) 2014-2020 by Elasticsearch BV.

This is free software, licensed under: [The Apache License Version 2.0](https://github.com/elastic/ecs-dotnet/blob/main/license.txt).
