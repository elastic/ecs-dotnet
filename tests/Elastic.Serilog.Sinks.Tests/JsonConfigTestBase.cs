// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Reflection;
using Elastic.CommonSchema;
using Elastic.CommonSchema.Serilog;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Transport;
using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Core;

namespace Elastic.Serilog.Sinks.Tests;

public class JsonConfigTestBase
{
	protected static void GetBits(string json,
		out ElasticsearchSink<LogEventEcsDocument> sink,
		out EcsTextFormatterConfiguration<LogEventEcsDocument> formatterConfig,
		out EcsDataStreamChannel<LogEventEcsDocument> channel,
		out ITransportConfiguration transportConfig)
	{
		var config = new ConfigurationBuilder()
			.AddJsonString(json)
			.Build();

		var loggerConfig = new LoggerConfiguration()
			.ReadFrom.Configuration(config);

		var field = loggerConfig.GetType().GetField("_logEventSinks", BindingFlags.Instance | BindingFlags.NonPublic);
		var sinks = field?.GetValue(loggerConfig) as IList<ILogEventSink>;
		sinks.Should().HaveCount(1);
		sink = sinks?.FirstOrDefault() as ElasticsearchSink<LogEventEcsDocument> ?? throw new NullReferenceException();
		formatterConfig = Reflect<EcsTextFormatterConfiguration<LogEventEcsDocument>>(sink, "_formatterConfiguration");
		channel = Reflect<EcsDataStreamChannel<LogEventEcsDocument>>(sink, "_channel");

		var transport = channel.Options.Transport as ITransport<ITransportConfiguration> ?? throw new NullReferenceException();
		transportConfig = transport.Configuration;

		sink.Should().NotBeNull();
		formatterConfig.Should().NotBeNull();
		channel.Should().NotBeNull();
		transportConfig.Should().NotBeNull();
	}

	/// <summary> The channel the sink configured by <paramref name="json"/> writes to, of whatever kind </summary>
	protected static object GetChannel(string json)
	{
		var config = new ConfigurationBuilder().AddJsonString(json).Build();
		var loggerConfig = new LoggerConfiguration().ReadFrom.Configuration(config);
		var field = loggerConfig.GetType().GetField("_logEventSinks", BindingFlags.Instance | BindingFlags.NonPublic);
		var sink = (field?.GetValue(loggerConfig) as IList<ILogEventSink>)?.Single() ?? throw new NullReferenceException();
		return sink.GetType().BaseType?.GetRuntimeFields().First(f => f.Name == "_channel").GetValue(sink) ?? throw new NullReferenceException("_channel");
	}

	private static TReturn Reflect<TReturn>(object obj, string fieldName) where TReturn : class =>
		obj.GetType().BaseType?.GetRuntimeFields().FirstOrDefault(f => f.Name == fieldName)?.GetValue(obj) as TReturn ?? throw new NullReferenceException(fieldName);

	protected static string CreateJson(string to, string argsBlock) =>
		// language=json
		$$"""
		  {
		  	"Serilog": {
		  		"Using": [ "Elastic.Serilog.Sinks" ],
		  		"MinimumLevel": { "Default": "Information" },
		  		"WriteTo": [
		  			{
		  				"Name": "{{to}}",
		  				"Args": {{argsBlock}}
		  			}
		  		]
		  	}
		  }
		  """;
}
