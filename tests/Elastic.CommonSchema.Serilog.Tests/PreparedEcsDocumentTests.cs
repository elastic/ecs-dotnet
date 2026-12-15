// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Linq;
using AwesomeAssertions;
using Serilog;
using Serilog.Events;
using Serilog.Parsing;
using TUnit.Core;

namespace Elastic.CommonSchema.Serilog.Tests
{
	public class PreparedEcsDocumentTests : LogTestsBase
	{
		[Test]
		public void FieldsOfThePreparedDocumentWinAndTheOthersAreFilledIn() => TestLogger((logger, getLogEvents) =>
		{
			var prepared = new EcsDocument
			{
				Host = new Host { Name = "prepared-host" },
				Service = new Service { Name = "prepared-service" },
				Tags = ["a", "b"],
				Labels = new Labels { ["from"] = "document" },
				Metadata = new MetadataDictionary { ["number"] = 42L }
			};

			logger.ForEcsDocument(prepared).Warning("Hello {Name}", "world");

			var (_, doc) = ToEcsEvents(getLogEvents()).Single();
			doc.Host!.Name.Should().Be("prepared-host");
			doc.Service!.Name.Should().Be("prepared-service");
			doc.Tags.Should().BeEquivalentTo(["a", "b"]);
			// not set on the prepared document: derived from the event
			doc.Message.Should().Be("Hello \"world\"");
			doc.Log!.Level.Should().Be("Warning");
			doc.Timestamp.Should().NotBeNull();
			doc.Process.Should().NotBeNull();
			doc.Ecs.Should().NotBeNull();
			// the labels and the metadata of the document and the properties of the event
			doc.Labels.Should().Contain("from", "document").And.Contain("Name", "world");
			doc.Metadata.Should().ContainKey("number");
		});

		[Test]
		public void MessageAndTimestampOfThePreparedDocumentAreKept() => TestLogger((logger, getLogEvents) =>
		{
			var timestamp = new DateTimeOffset(2020, 2, 3, 4, 5, 6, TimeSpan.Zero);
			var prepared = new EcsDocument { Message = "prepared message", Timestamp = timestamp };

			logger.ForEcsDocument(prepared).Information("the template");

			var (_, doc) = ToEcsEvents(getLogEvents()).Single();
			doc.Message.Should().Be("prepared message");
			doc.Timestamp.Should().Be(timestamp);
			doc.Log!.Level.Should().Be("Information");
		});

		[Test]
		public void TheDocumentOfTheCallerIsNotChangedByTheEvent() => TestLogger((logger, getLogEvents) =>
		{
			var prepared = new EcsDocument
			{
				Labels = new Labels { ["from"] = "document" },
				Metadata = new MetadataDictionary { ["number"] = 1L }
			};

			var prepare = logger.ForEcsDocument(prepared);
			prepare.Information("one {First}", "a");
			prepare.Information("two {Second}", "b");

			prepared.Labels.Should().HaveCount(1);
			prepared.Metadata.Should().HaveCount(1);
			prepared.Message.Should().BeNull();
			var docs = ToEcsEvents(getLogEvents()).Select(e => e.Base).ToList();
			docs[0].Labels.Should().ContainKey("First").And.NotContainKey("Second");
			docs[1].Labels.Should().ContainKey("Second").And.NotContainKey("First");
		});

		[Test]
		public void ThePreparedDocumentIsNotWrittenAsAProperty() => TestLogger((logger, getLogEvents) =>
		{
			logger.ForEcsDocument(new EcsDocument { Host = new Host { Name = "h" } }).Information("x");

			var (json, doc) = ToEcsEvents(getLogEvents()).Single();
			json.Should().NotContain("\"EcsDocument\"");
			doc.Labels.Should().NotContainKey("EcsDocument");
			(doc.Metadata?.ContainsKey("EcsDocument") ?? false).Should().BeFalse();
		});

		[Test]
		public void AScalarPropertyOfTheKeyDoesTheSame() => TestLogger((logger, getLogEvents) =>
		{
			var evnt = new LogEvent(
				DateTimeOffset.UtcNow, LogEventLevel.Error, null, new MessageTemplateParser().Parse("Plain"),
				[new LogEventProperty(SpecialProperties.SpecialKeys.EcsDocument, new ScalarValue(new EcsDocument { Host = new Host { Name = "scalar-host" } }))]);
			logger.Write(evnt);

			var (_, doc) = ToEcsEvents(getLogEvents()).Single();
			doc.Host!.Name.Should().Be("scalar-host");
			doc.Log!.Level.Should().Be("Error");
		});

		[Test]
		public void AnEventWithoutAPreparedDocumentIsTheSameAsBefore() => TestLogger((logger, getLogEvents) =>
		{
			logger.Information("plain");

			var (_, doc) = ToEcsEvents(getLogEvents()).Single();
			doc.Host.Should().NotBeNull();
			doc.Message.Should().Be("plain");
		});

		[Test]
		public void MapCustomStillRunsAfterThePreparedDocument() => TestLogger((logger, getLogEvents) =>
		{
			Formatter = new EcsTextFormatter(new EcsTextFormatterConfiguration
			{
				MapCustom = (d, _) =>
				{
					d.Service = new Service { Name = d.Host?.Name + "-mapped" };
					return d;
				}
			});

			logger.ForEcsDocument(new EcsDocument { Host = new Host { Name = "h" } }).Information("x");

			ToEcsEvents(getLogEvents()).Single().Base.Service!.Name.Should().Be("h-mapped");
		});
	}
}
