// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using AwesomeAssertions;
using TUnit.Core;

namespace Elastic.CommonSchema.Tests
{
	/// <summary>
	/// <see cref="EcsDocument.AssignField"/> is what the shippers call with the properties of a log event. A value that does not fit the
	/// field it is named after is kept as a label or metadata, it does not throw: the event would be lost.
	/// </summary>
	public class AssignFieldTests
	{
		[Test]
		public void AStringThatIsNoDateIsKeptAsALabel()
		{
			var document = new EcsDocument();

			document.AssignField("@timestamp", ";)dt");

			document.Timestamp.Should().BeNull();
			document.Labels!["@timestamp"].Should().Be(";)dt");
		}

		[Test]
		public void ADateStringSetsTheField()
		{
			var document = new EcsDocument();

			document.AssignField("@timestamp", "2024-05-27T23:56:15.785Z");

			document.Timestamp.Should().Be(new DateTimeOffset(2024, 5, 27, 23, 56, 15, 785, TimeSpan.Zero));
			document.Labels.Should().BeNull();
		}

		[Test]
		[Arguments(long.MaxValue)]
		[Arguments(long.MinValue)]
		public void AMillisecondCountOutsideTheRangeOfDatesIsKeptAsMetadata(long milliseconds)
		{
			var document = new EcsDocument();

			document.AssignField("@timestamp", milliseconds);

			document.Timestamp.Should().BeNull();
			document.Metadata!["@timestamp"].Should().Be(milliseconds);
		}

		[Test]
		public void AMillisecondCountSetsTheField()
		{
			var document = new EcsDocument();

			document.AssignField("@timestamp", 1_716_854_175_785L);

			document.Timestamp.Should().Be(DateTimeOffset.FromUnixTimeMilliseconds(1_716_854_175_785L));
		}
	}
}
