// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using AwesomeAssertions;
using TUnit.Core;

namespace Elastic.CommonSchema.Tests;

/// <summary> A property of a log event is data of the event: it sets the ECS field of its name, unless that field is read from the event itself </summary>
public class AssignEventPropertyTests
{
	private static EcsDocument Document() =>
		new() { Message = "the message", Timestamp = new DateTimeOffset(2001, 2, 3, 4, 5, 6, TimeSpan.Zero), Log = new Log { Level = "Information" } };

	[Test]
	[Arguments("Message")]
	[Arguments("message")]
	[Arguments("MESSAGE")]
	public void TheMessageIsKept(string name)
	{
		var document = Document();

		document.AssignEventProperty(name, "other");

		document.Message.Should().Be("the message");
		document.Labels.Should().Contain(name, "other");
	}

	[Test]
	[Arguments("Timestamp")]
	[Arguments("@timestamp")]
	public void TheTimestampIsKept(string name)
	{
		var document = Document();

		document.AssignEventProperty(name, new DateTime(1999, 1, 1, 10, 0, 0, DateTimeKind.Utc));

		document.Timestamp.Should().Be(new DateTimeOffset(2001, 2, 3, 4, 5, 6, TimeSpan.Zero));
		document.Metadata.Should().ContainKey(name);
	}

	[Test]
	[Arguments("LogLevel")]
	[Arguments("log.level")]
	public void TheLogLevelIsKept(string name)
	{
		var document = Document();

		document.AssignEventProperty(name, "Loud");

		document.Log!.Level.Should().Be("Information");
		document.Labels.Should().Contain(name, "Loud");
	}

	[Test]
	[Arguments("EcsVersion")]
	[Arguments("ecs.version")]
	public void TheEcsVersionIsKept(string name)
	{
		var document = Document();

		document.AssignEventProperty(name, "0.1");

		document.Ecs?.Version.Should().NotBe("0.1");
		document.Labels.Should().Contain(name, "0.1");
	}

	[Test]
	public void ABooleanIsALabelAndANumberIsMetadata()
	{
		var document = Document();

		document.AssignEventProperty("Message", true);
		document.AssignEventProperty("LogLevel", 3);

		document.Labels.Should().Contain("Message", "true");
		document.Metadata!["LogLevel"].Should().Be(3);
	}

	[Test]
	[Arguments("TraceId", "abc")]
	[Arguments("trace.id", "abc")]
	public void OtherEcsFieldsAreSetAsBefore(string name, string value)
	{
		var document = Document();

		document.AssignEventProperty(name, value);

		document.TraceId.Should().Be(value);
		document.Labels.Should().BeNull();
	}

	[Test]
	public void AnUnknownNameIsALabelLikeAssignField()
	{
		var document = Document();

		document.AssignEventProperty("Custom", "x");

		document.Labels.Should().Contain("Custom", "x");
	}
}
