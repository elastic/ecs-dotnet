// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Linq;
using AwesomeAssertions;
using TUnit.Core;

namespace Elastic.CommonSchema.Serilog.Tests
{
	public class EcsFieldsInTemplateTests : LogTestsBase
	{
		public EcsFieldsInTemplateTests() : base() { }

		[Test]
		public void EcsFieldsDoNotEndUpAsLabelsOrMetadata() => TestLogger((logger, getLogEvents) =>
		{
			logger.Information("Info {TraceId} {FaasColdstart}", "trace-123", true);

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.TraceId.Should().Be("trace-123");
			info.Faas.Coldstart.Should().BeTrue();
		});

		[Test]
		public void CanSpecifyEntityDirectly() => TestLogger((logger, getLogEvents) =>
		{
			logger.Information("Info {@Event} {@As}",
				new Event { Kind = "something"},
				new As { Number = 1337 }
			);

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Event.Should().NotBeNull();
			info.Event.Kind.Should().Be("something");
			info.As.Should().NotBeNull();
			info.As.Number.Should().Be(1337);
			info.Metadata.Should().BeNull();
		});

		[Test]
		public void EntityFieldsShouldBeTypedOrTheyGoInMetaData() => TestLogger((logger, getLogEvents) =>
		{
			logger.Information("Info {@Event} {@As}",
				new { Kind = "something"},
				new { Number = 1337 }
			);

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Event.Should().NotBeNull();
			info.Event.Kind.Should().NotBe("something");
			info.As.Should().BeNull();

			info.Metadata.Should().NotBeEmpty().And.ContainKey("Event").And.ContainKey("As");
		});


		[Test]
		public void EcsFieldsRequireType() => TestLogger((logger, getLogEvents) =>
		{
			logger.Information("Info {TraceId} {FaasColdstart}", 1, "NotABoolean");

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.TraceId.Should().BeNull();
			info.Faas.Should().BeNull();

			info.Labels.Should().ContainKey("FaasColdstart");
			info.Metadata.Should().ContainKey("TraceId");
		});

		[Test]
		public void SupportsStringification() => TestLogger((logger, getLogEvents) =>
		{
			logger.Information("Info {$TraceId} {FaasColdstart}", 1, "NotABoolean");

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.TraceId.Should().NotBeNull();
			info.TraceId.Should().Be("1");
		});

		[Test]
		public void SupportsStructureCapturing() => TestLogger((logger, getLogEvents) =>
		{
			logger.Information("Info {TraceId} {@FaasColdstart}", new { x = 1 }, new { y = 2 });

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.TraceId.Should().NotBeNull();
			info.TraceId.Should().Be("{ x = 1 }");
			info.Faas.Should().BeNull();
			info.Metadata.Should().ContainKey("FaasColdstart");
			var structured = info.Metadata["FaasColdstart"] as MetadataDictionary;
			structured.Should().NotBeNull();
			structured!["y"].Should().Be(2);
		});


	}
}
