// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Threading.Channels;
using Elastic.CommonSchema.Serilog;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Mapping;
using Elastic.Transport;
using AwesomeAssertions;
using TUnit.Core;

namespace Elastic.Serilog.Sinks.Tests;

public class AppSettingsConfigTests : JsonConfigTestBase
{
	[Test]
	public void SimpleConfiguration()
	{
		var json =
			CreateJson("Elasticsearch", // language=json
				$$"""
				  	{
				  		"nodes": [ "http://elastichost:9200" ]
				  	}
				  """);

		GetBits(json, out var sink, out var formatterConfig, out var channel, out var transportConfig);

		transportConfig.NodePool.Nodes.Should().NotBeNullOrEmpty()
			.And.Contain(n => n.Uri.ToString() == "http://elastichost:9200/");
	}

	[Test]
	public void ComplexElasticsearchOptions()
	{
		var json =
			CreateJson("Elasticsearch", // language=json
				$$"""
					{
						"bootstrapMethod": "Silent",
						"nodes": [ "http://elastichost:9200" ],
						"useSniffing": false,
						"ilmPolicy" : "my-policy",
						"dataStream" : "logs-myapplication-default",
						"includeHost" : false,
						"includeUser" : false,
						"includeProcess" : true,
						"includeActivity" : false,
						"filterProperties" : [ "prop1", "prop2" ],
						"proxy": "http://localhost:8200",
						"proxyUsername": "x",
						"proxyPassword": "y",
						"debugMode": true,
						"apiKey": "api-key",
						"maxRetries": 2,
						"maxConcurrency": 20,
						"maxInflight": 1000000,
						"maxExportSize": 10000,
						"maxLifeTime": "00:01:00",
						"fullMode": "DropNewest"
					}
				""");

		GetBits(json, out var sink, out var formatterConfig, out var channel, out var transportConfig);

		sink.Options.BootstrapMethod.Should().Be(BootstrapMethod.Silent);
		sink.Options.IlmPolicy.Should().Be("my-policy");
		sink.Options.DataStream.ToString().Should().Be("logs-myapplication-default");
		sink.Options.EcsTextFormatterConfiguration.LogEventPropertiesToFilter.Should().BeEquivalentTo("prop1", "prop2");
		sink.Options.EcsTextFormatterConfiguration.IncludeHost.Should().Be(false);
		sink.Options.EcsTextFormatterConfiguration.IncludeActivityData.Should().Be(false);
		sink.Options.EcsTextFormatterConfiguration.IncludeProcess.Should().Be(true);
		sink.Options.EcsTextFormatterConfiguration.IncludeUser.Should().Be(false);
		formatterConfig.IncludeUser.Should().Be(sink.Options.EcsTextFormatterConfiguration.IncludeUser);
		formatterConfig.IncludeProcess.Should().Be(sink.Options.EcsTextFormatterConfiguration.IncludeProcess);

		channel.Options.Strategy.Target.BulkUrl.Should().StartWith("logs-myapplication-default/");

		channel.Options.BufferOptions.ExportMaxRetries.Should().Be(2);
		channel.Options.BufferOptions.ExportMaxConcurrency.Should().Be(20);
		channel.Options.BufferOptions.InboundBufferMaxSize.Should().Be(1_000_000);
		channel.Options.BufferOptions.OutboundBufferMaxSize.Should().Be(10_000);
		channel.Options.BufferOptions.OutboundBufferMaxLifetime.Should().Be(TimeSpan.FromMinutes(1));
		channel.Options.BufferOptions.BoundedChannelFullMode.Should().Be(BoundedChannelFullMode.DropNewest);

		transportConfig.NodePool.Nodes.Should().NotBeNullOrEmpty()
			.And.Contain(n => n.Uri.ToString() == "http://elastichost:9200/");

		transportConfig.ProxyAddress.Should().Be("http://localhost:8200/");
		transportConfig.ProxyUsername.Should().Be("x");
		transportConfig.ProxyPassword.Should().Be("y");
		//because debugMode was set
		transportConfig.DisableDirectStreaming.Should().Be(true);
		transportConfig.Authentication.Should().NotBeNull();
	}

	[Test]
	public void ComplexCloudOptions()
	{
		var json =
			CreateJson("ElasticCloud", // language=json
				$$"""
					{
						"bootstrapMethod": "Silent",
						"endpoint": "http://elastichost:9200",
						"apiKey": "api-key",
						"ilmPolicy" : "my-policy",
						"dataStream" : "logs-myapplication-default",
						"includeHost" : false,
						"includeUser" : false,
						"includeProcess" : true,
						"includeActivity" : false,
						"filterProperties" : [ "prop1", "prop2" ],
						"proxy": "http://localhost:8200",
						"proxyUsername": "x",
						"proxyPassword": "y",
						"debugMode": true,
						"maxRetries": 2,
						"maxConcurrency": 20,
						"maxInflight": 1000000,
						"maxExportSize": 10000,
						"maxLifeTime": "00:01:00",
						"fullMode": "DropNewest"
					}
				""");

		GetBits(json, out var sink, out var formatterConfig, out var channel, out var transportConfig);

		sink.Options.BootstrapMethod.Should().Be(BootstrapMethod.Silent);
		sink.Options.IlmPolicy.Should().Be("my-policy");
		sink.Options.DataStream.ToString().Should().Be("logs-myapplication-default");
		sink.Options.EcsTextFormatterConfiguration.LogEventPropertiesToFilter.Should().BeEquivalentTo("prop1", "prop2");
		sink.Options.EcsTextFormatterConfiguration.IncludeHost.Should().Be(false);
		sink.Options.EcsTextFormatterConfiguration.IncludeActivityData.Should().Be(false);
		sink.Options.EcsTextFormatterConfiguration.IncludeProcess.Should().Be(true);
		sink.Options.EcsTextFormatterConfiguration.IncludeUser.Should().Be(false);
		formatterConfig.IncludeUser.Should().Be(sink.Options.EcsTextFormatterConfiguration.IncludeUser);
		formatterConfig.IncludeProcess.Should().Be(sink.Options.EcsTextFormatterConfiguration.IncludeProcess);

		channel.Options.Strategy.Target.BulkUrl.Should().StartWith("logs-myapplication-default/");

		channel.Options.BufferOptions.ExportMaxRetries.Should().Be(2);
		channel.Options.BufferOptions.ExportMaxConcurrency.Should().Be(20);
		channel.Options.BufferOptions.InboundBufferMaxSize.Should().Be(1_000_000);
		channel.Options.BufferOptions.OutboundBufferMaxSize.Should().Be(10_000);
		channel.Options.BufferOptions.OutboundBufferMaxLifetime.Should().Be(TimeSpan.FromMinutes(1));
		channel.Options.BufferOptions.BoundedChannelFullMode.Should().Be(BoundedChannelFullMode.DropNewest);

		transportConfig.NodePool.Nodes.Should().NotBeNullOrEmpty()
			.And.Contain(n => n.Uri.ToString() == "http://elastichost:9200/");

		transportConfig.ProxyAddress.Should().Be("http://localhost:8200/");
		transportConfig.ProxyUsername.Should().Be("x");
		transportConfig.ProxyPassword.Should().Be("y");
		//because debugMode was set
		transportConfig.DisableDirectStreaming.Should().Be(true);
		transportConfig.Authentication.Should().NotBeNull();
	}

	// ---- the section overload: Args.settings

	private static string Section(string settings) => CreateJson("Elasticsearch", "{ \"settings\": " + settings + " }");

	[Test]
	public void ASettingsSectionIsADataStreamChannelByDefault()
	{
		var json = Section("""{ "Nodes": [ "http://elastichost:9200" ], "DataStream": "logs-myapp-prod", "IlmPolicy": "p", "BootstrapMethod": "Silent" }""");

		GetBits(json, out var sink, out _, out var channel, out _);

		sink.Options.DataStream.ToString().Should().Be("logs-myapp-prod");
		sink.Options.IlmPolicy.Should().Be("p");
		sink.Options.BootstrapMethod.Should().Be(BootstrapMethod.Silent);
		channel.Options.Strategy.Target.BulkUrl.Should().StartWith("logs-myapp-prod/");
	}

	[Test]
	public void ASettingsSectionBindsTheIndexTheOffsetAndTheAlias()
	{
		var index = GetChannel(Section("""{ "Nodes": [ "http://elastichost:9200" ], "IndexFormat": "app-{0:yyyy.MM.dd}", "IndexOffsetHours": 2 }"""))
			.Should().BeOfType<EcsIndexChannel<LogEventEcsDocument>>().Which.Options.Should().BeOfType<EcsIndexChannelOptions<LogEventEcsDocument>>().Subject;
		index.IsWriteAlias.Should().BeFalse();
		index.IndexOffset.Should().Be(TimeSpan.FromHours(2));

		var alias = GetChannel(Section("""{ "Nodes": [ "http://elastichost:9200" ], "IndexFormat": "app-write", "IndexIsWriteAlias": true }"""))
			.Should().BeOfType<EcsIndexChannel<LogEventEcsDocument>>().Which.Options.Should().BeOfType<EcsIndexChannelOptions<LogEventEcsDocument>>().Subject;
		alias.IsWriteAlias.Should().BeTrue();
	}

	[Test]
	public void ASettingsSectionBindsAWiredStreamThatWinsOverTheIndex()
	{
		var json = Section("""{ "Nodes": [ "http://elastichost:9200" ], "WiredStream": "LogsEcs", "IndexFormat": "ignored" }""");

		GetChannel(json).Should().BeOfType<EcsWiredStreamChannel<LogEventEcsDocument>>().Which.Options
			.Should().BeOfType<EcsWiredStreamChannelOptions<LogEventEcsDocument>>().Which.Endpoint.Should().Be(WiredStreamIngestEndpoint.LogsEcs);
	}

	[Test]
	public void ASettingsSectionBindsTheBufferTheTransportAndTheFormatter()
	{
		var json = Section("""
			{ "Uri": "http://elastichost:9200", "ApiKey": "key", "MaxRetries": 2, "MaxConcurrency": 20, "MaxInflight": 1000, "MaxExportSize": 100, "MaxLifeTime": "00:01:00", "FullMode": "DropNewest",
			  "RequestTimeout": "00:00:07", "IncludeHost": false, "IncludeUser": false, "FilterProperties": [ "a", "b" ] }
			""");

		GetBits(json, out var sink, out _, out var channel, out var transportConfig);

		var buffer = channel.Options.BufferOptions;
		buffer.ExportMaxRetries.Should().Be(2);
		buffer.ExportMaxConcurrency.Should().Be(20);
		buffer.InboundBufferMaxSize.Should().Be(1000);
		buffer.OutboundBufferMaxSize.Should().Be(100);
		buffer.OutboundBufferMaxLifetime.Should().Be(TimeSpan.FromMinutes(1));
		buffer.BoundedChannelFullMode.Should().Be(BoundedChannelFullMode.DropNewest);
		transportConfig.RequestTimeout.Should().Be(TimeSpan.FromSeconds(7));
		sink.Options.EcsTextFormatterConfiguration.IncludeHost.Should().BeFalse();
		sink.Options.EcsTextFormatterConfiguration.IncludeUser.Should().BeFalse();
		sink.Options.EcsTextFormatterConfiguration.IncludeProcess.Should().BeTrue("what is not set keeps its default");
		sink.Options.EcsTextFormatterConfiguration.LogEventPropertiesToFilter.Should().BeEquivalentTo("a", "b");
	}

	[Test]
	public void ASettingsSectionWithAKeyItDoesNotKnowIsAnError()
	{
		// the overloads with an argument for each setting ignore what they do not know: here a misspelled key says so
		foreach (var typo in new[] { "IndexFormt", "WiredStreem", "RequestTimout", "indexformat2" })
		{
			var json = Section("{ \"Nodes\": [ \"http://elastichost:9200\" ], \"" + typo + "\": \"x\" }");

			var act = () => GetChannel(json);

			act.Should().Throw<Exception>().Which.ToString().Should().Contain(typo);
		}
	}

	[Test]
	public void ASettingsSectionWithAValueThatDoesNotParseOrSettingsThatConflictIsAnError()
	{
		foreach (var (settings, expected) in new[]
		{
			("""{ "Nodes": [ "http://x:9200" ], "WiredStream": "LogsNope" }""", "LogsEcs"),
			("""{ "Nodes": [ "http://x:9200" ], "MaxRetries": "many" }""", "whole number"),
			("""{ "Nodes": [ "http://x:9200" ], "IncludeHost": "maybe" }""", "true or false"),
			("""{ "Nodes": [ "http://x:9200" ], "BootstrapMethod": "Later" }""", "Silent"),
			("""{ "Nodes": [ "http://x:9200" ], "CloudId": "a:b" }""", "exactly one"),
			("""{ "Nodes": [ "http://x:9200" ], "ApiKey": "k", "Username": "u", "Password": "p" }""", "ApiKey"),
			("""{ }""", "exactly one"),
		})
		{
			var act = () => GetChannel(Section(settings));

			act.Should().Throw<Exception>().Which.ToString().Should().Contain(expected);
		}
	}

	[Test]
	public void TheKeysAreNotCaseSensitive()
	{
		GetChannel(Section("""{ "nodes": [ "http://elastichost:9200" ], "indexformat": "app", "indexiswritealias": true }"""))
			.Should().BeOfType<EcsIndexChannel<LogEventEcsDocument>>();
	}

	private static string SpoolDirectory() => Path.Combine(Path.GetTempPath(), "serilog-appsettings-spool-" + Guid.NewGuid().ToString("N"));

	[Test]
	public void ASettingsSectionBindsTheSpool()
	{
		var directory = SpoolDirectory();
		try
		{
			var json = Section("{ \"Nodes\": [ \"http://elastichost:9200\" ], \"SpoolDirectory\": " + System.Text.Json.JsonSerializer.Serialize(directory) +
				", \"SpoolMaxBytes\": 314572800, \"SpoolDurability\": \"FsyncPerBatch\", \"SpoolFullMode\": \"DropOldest\", \"SpoolMaxAge\": \"06:00:00\", \"SpoolDrainWait\": \"00:00:03\" }");

			GetBits(json, out var sink, out _, out var channel, out _);

			var spool = ((ElasticsearchSinkOptions<LogEventEcsDocument>)sink.Options).Spool.Should().NotBeNull().And.Subject.As<SpoolSettings>();
			spool.Directory.Should().Be(directory);
			spool.MaxBytes.Should().Be(300L * 1024 * 1024);
			spool.Durability.Should().Be(global::Elastic.Channels.DiskSpooling.SpoolDurability.FsyncPerBatch);
			spool.FullMode.Should().Be(global::Elastic.Channels.DiskSpooling.SpoolFullMode.DropOldest);
			spool.MaxAge.Should().Be(TimeSpan.FromHours(6));
			spool.DrainWait.Should().Be(TimeSpan.FromSeconds(3));
			channel.Options.BufferOptions.Spool.Should().BeOfType<global::Elastic.Channels.DiskSpooling.DiskSpool>();
			sink.Dispose();
		}
		finally
		{
			if (Directory.Exists(directory))
				Directory.Delete(directory, true);
		}
	}

	[Test]
	public void WithoutASpoolDirectoryThereIsNoSpool()
	{
		GetBits(Section("""{ "Nodes": [ "http://elastichost:9200" ], "SpoolMaxBytes": 314572800 }"""), out var sink, out _, out var channel, out _);

		((ElasticsearchSinkOptions<LogEventEcsDocument>)sink.Options).Spool.Should().BeNull();
		channel.Options.BufferOptions.Spool.Should().BeNull();
	}

	[Test]
	public void TheArgumentsOfTheSinkBindTheSpool()
	{
		var directory = SpoolDirectory();
		try
		{
			var json = CreateJson("Elasticsearch", "{ \"bootstrapMethod\": \"None\", \"nodes\": [ \"http://elastichost:9200\" ], \"spoolDirectory\": " + System.Text.Json.JsonSerializer.Serialize(directory) +
				", \"spoolDurability\": \"OsBuffered\", \"spoolMaxAge\": \"00:30:00\", \"spoolDrainWait\": \"00:00:04\" }");

			GetBits(json, out var sink, out _, out var channel, out _);

			var spool = ((ElasticsearchSinkOptions<LogEventEcsDocument>)sink.Options).Spool!;
			spool.Directory.Should().Be(directory);
			spool.Durability.Should().Be(global::Elastic.Channels.DiskSpooling.SpoolDurability.OsBuffered);
			spool.MaxAge.Should().Be(TimeSpan.FromMinutes(30));
			spool.DrainWait.Should().Be(TimeSpan.FromSeconds(4));
			spool.MaxBytes.Should().BeNull("what is not set keeps the default of the spool");
			channel.Options.BufferOptions.Spool.Should().BeOfType<global::Elastic.Channels.DiskSpooling.DiskSpool>();
			sink.Dispose();
		}
		finally
		{
			if (Directory.Exists(directory))
				Directory.Delete(directory, true);
		}
	}

	// ---- the arguments of the long overloads: the index, the alias and the wired stream

	[Test]
	public void TheArgumentsOfTheSinkBindAnIndexTheOffsetAndTheAlias()
	{
		var index = GetChannel(CreateJson("Elasticsearch", """{ "bootstrapMethod": "None", "nodes": [ "http://elastichost:9200" ], "indexFormat": "app-{0:yyyy.MM.dd}", "indexOffsetHours": 2 }"""))
			.Should().BeOfType<EcsIndexChannel<LogEventEcsDocument>>().Which.Options.Should().BeOfType<EcsIndexChannelOptions<LogEventEcsDocument>>().Subject;
		index.IsWriteAlias.Should().BeFalse();
		index.IndexOffset.Should().Be(TimeSpan.FromHours(2));

		var alias = GetChannel(CreateJson("Elasticsearch", """{ "bootstrapMethod": "None", "nodes": [ "http://elastichost:9200" ], "indexFormat": "app-write", "indexIsWriteAlias": true }"""))
			.Should().BeOfType<EcsIndexChannel<LogEventEcsDocument>>().Which.Options.Should().BeOfType<EcsIndexChannelOptions<LogEventEcsDocument>>().Subject;
		alias.IsWriteAlias.Should().BeTrue();
	}

	[Test]
	public void TheArgumentsOfTheSinkBindAWiredStreamThatWinsOverTheIndex()
	{
		var json = CreateJson("Elasticsearch", """{ "bootstrapMethod": "None", "nodes": [ "http://elastichost:9200" ], "wiredStream": "LogsOtel", "indexFormat": "ignored" }""");

		GetChannel(json).Should().BeOfType<EcsWiredStreamChannel<LogEventEcsDocument>>().Which.Options
			.Should().BeOfType<EcsWiredStreamChannelOptions<LogEventEcsDocument>>().Which.Endpoint.Should().Be(WiredStreamIngestEndpoint.LogsOtel);
	}

	[Test]
	public void TheArgumentsOfTheCloudSinkBindAnIndexAndAWiredStream()
	{
		GetChannel(CreateJson("ElasticCloud", """{ "bootstrapMethod": "None", "endpoint": "http://elastichost:9200", "apiKey": "k", "indexFormat": "app" }"""))
			.Should().BeOfType<EcsIndexChannel<LogEventEcsDocument>>();
		GetChannel(CreateJson("ElasticCloud", """{ "bootstrapMethod": "None", "endpoint": "http://elastichost:9200", "apiKey": "k", "wiredStream": "LogsEcs" }"""))
			.Should().BeOfType<EcsWiredStreamChannel<LogEventEcsDocument>>();
	}

	[Test]
	public void WithoutAnIndexTheArgumentsOfTheSinkWriteToADataStream()
	{
		GetChannel(CreateJson("Elasticsearch", """{ "bootstrapMethod": "None", "nodes": [ "http://elastichost:9200" ], "indexIsWriteAlias": true, "indexOffsetHours": 2 }"""))
			.Should().BeOfType<EcsDataStreamChannel<LogEventEcsDocument>>();
	}

	[Test]
	public void ASettingsSectionBindsTheDrainWaitOfTheSpoolAndItIsAKnownKey()
	{
		var directory = SpoolDirectory();
		try
		{
			GetBits(Section("{ \"Nodes\": [ \"http://elastichost:9200\" ], \"SpoolDirectory\": " + System.Text.Json.JsonSerializer.Serialize(directory) + ", \"SpoolDrainWait\": \"00:00:30\" }"),
				out var sink, out _, out _, out _);

			((ElasticsearchSinkOptions<LogEventEcsDocument>)sink.Options).Spool!.DrainWait.Should().Be(TimeSpan.FromSeconds(30));
			sink.Dispose();
		}
		finally
		{
			if (Directory.Exists(directory))
				Directory.Delete(directory, true);
		}
	}
}
