// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using Serilog;
using TUnit.Core;

namespace Elastic.CommonSchema.Serilog.Tests
{
	public class MessageTests : LogTestsBase
	{
		public MessageTests() : base() =>
			LoggerConfiguration = LoggerConfiguration
				.Enrich.WithThreadId()
				.Enrich.WithThreadName()
				.Enrich.WithMachineName()
				.Enrich.WithProcessId()
				.Enrich.WithProcessName()
				.Enrich.WithEnvironmentUserName();

		[Test]
		public void SeesMessage() => TestLogger((logger, getLogEvents) =>
		{
			logger.Information("My log message!");

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Message.Should().Be("My log message!");
		});

		[Test]
		public void ANamedPropertyDoesNotOverwriteTheFieldsOfTheEvent() => TestLogger((logger, getLogEvents) =>
		{
			var then = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
			logger.Information("Info {Message} {Timestamp} {LogLevel} {EcsVersion}", "X", then, "Loud", "0.1");

			var ecsEvents = ToEcsEvents(getLogEvents());

			var (_, info) = ecsEvents.Single();
			info.Message.Should().StartWith("Info \"X\" ").And.EndWith(" \"Loud\" \"0.1\"");
			info.Timestamp.Should().NotBe(new DateTimeOffset(then));
			info.Log!.Level.Should().Be("Information");
			info.Ecs!.Version.Should().NotBe("0.1");
			info.Labels.Should().Contain("Message", "X").And.Contain("LogLevel", "Loud").And.Contain("EcsVersion", "0.1");
			info.Metadata.Should().ContainKey("Timestamp");
		});

		[Test]
		public void TheFormatterDoesNotSetTheAgent() => TestLogger((logger, getLogEvents) =>
		{
			logger.Information("Info");

			var (_, info) = ToEcsEvents(getLogEvents()).Single();

			// whatever collects the events adds its own agent; this library is not the agent
			info.Agent.Should().BeNull();
		});

		[Test]
		public void SeesMessageWithProp() => TestLogger((logger, getLogEvents) =>
		{
			logger.Information("Info {ValueX} {SomeY}", "X", 2.2);

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Message.Should().Be("Info \"X\" 2.2");
			info.Labels.Should().ContainKey("ValueX");
			info.Metadata.Should().ContainKey("SomeY");

			var x = info.Labels["ValueX"];
			x.Should().NotBeNull().And.Be("X");

			var y = info.Metadata["SomeY"] as double?;
			y.Should().HaveValue().And.Be(2.2);

		});

		[Test]
		public void SeesMessageWithDictProp() => TestLogger((logger, getLogEvents) =>
		{
			logger.Information("Info {ValueX} {SomeY} {DictValue}", "X", 2.2, new Dictionary<string, string>() { { "fieldOne", "value1" }, { "fieldTwo", "value2" } });

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Message.Should().Be("Info \"X\" 2.2 [(\"fieldOne\": \"value1\"), (\"fieldTwo\": \"value2\")]");
			info.Labels.Should().ContainKey("ValueX");
			info.Metadata.Should().ContainKey("SomeY");
			info.Metadata.Should().ContainKey("DictValue");

			var x = info.Labels["ValueX"];
			x.Should().NotBeNull().And.Be("X");

			var y = info.Metadata["SomeY"] as double?;
			y.Should().HaveValue().And.Be(2.2);

			var dict = info.Metadata["DictValue"] as MetadataDictionary;
			dict.Should().NotBeNull();
			dict!["fieldOne"].Should().Be("value1");
			dict["fieldTwo"].Should().Be("value2");
		});

		[Test]
		public void SeesMessageWithObjectProp() => TestLogger((logger, getLogEvents) =>
		{
			logger.Information("Info {@MyObj}", new { TestProp = "testing", Child = new { ChildProp = 3.3 } });

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Message.Should().Be("Info { TestProp: \"testing\", Child: { ChildProp: 3.3 } }");
			info.Metadata.Should().ContainKey("MyObj");


			var json = info.Metadata["MyObj"] as MetadataDictionary;
			json.Should().NotBeNull();
			json!["TestProp"].Should().Be("testing");
			var child = json["Child"] as MetadataDictionary;
			child.Should().NotBeNull();
			child!["ChildProp"].Should().Be(3.3);
		});

		[Test]
		[Arguments("Elapsed")]
		[Arguments("ElapsedMilliseconds")]
		public void SeesMessageWithElapsedProp(string property) => TestLogger((logger, getLogEvents) =>
		{
			logger.Information($"Info {{{property}}}", 2.2);

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Event.Duration.Should().Be(2200000);
			info.Metadata.Should().BeNull();
		});

		[Test]
		[Arguments("Elapsed")]
		[Arguments("ElapsedMilliseconds")]
		public void SeesMessageWithElapsedLongProp(string property) => TestLogger((logger, getLogEvents) =>
		{
			logger.Information($"Info {{{property}}}", (long)2);

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Event.Duration.Should().Be(2000000);
			info.Metadata.Should().BeNull();
		});

		[Test]
		[Arguments("Method")]
		[Arguments("RequestMethod")]
		public void SeesMessageWithMethodProp(string property) => TestLogger((logger, getLogEvents) =>
		{
			logger.Information($"Request {{{property}}}", "GET");

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Http.RequestMethod.Should().Be("GET");
			info.Metadata.Should().BeNull();
		});

		[Test]
		[Arguments("Path")]
		[Arguments("RequestPath")]
		public void SeesMessageWithPathProp(string property) => TestLogger((logger, getLogEvents) =>
		{
			logger.Information($"Request {{{property}}}", "/");

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Url.Path.Should().Be("/");
			info.Metadata.Should().BeNull();
		});

		[Test]
		public void SeesMessageWithStatusCodeProp() => TestLogger((logger, getLogEvents) =>
		{
			logger.Information("Request {StatusCode}", 200);

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Http.ResponseStatusCode.Should().Be(200);
			info.Metadata.Should().BeNull();
		});

		[Test]
		public void SeesMessageWithSchemeProp() => TestLogger((logger, getLogEvents) =>
		{
			logger.Information("Request {Scheme}", "https");

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Url.Scheme.Should().Be("https");
			info.Metadata.Should().BeNull();
		});

		[Test]
		[Arguments("QueryString", "", null)]
		[Arguments("QueryString", "?", "")]
		[Arguments("QueryString", "?p=1&q=2", "p=1&q=2")]
		public void SeesMessageWithQueryStringProp(string property, string value, object expectedValue) => TestLogger((logger, getLogEvents) =>
		{
			logger.Information($"Request {{{property}}}", value);

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			if (expectedValue == null)
				info.Url.Should().BeNull();
			else
				((object)info.Url.Query).Should().Be(expectedValue);
			info.Metadata.Should().BeNull();
		});

		[Test]
		public void SeesMessageWithRequestIdProp() => TestLogger((logger, getLogEvents) =>
		{
			logger.Information("Request {RequestId}", "34985y39y6tg95");

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Http.RequestId.Should().Be("34985y39y6tg95");
			info.Metadata.Should().BeNull();
		});
	}
}
