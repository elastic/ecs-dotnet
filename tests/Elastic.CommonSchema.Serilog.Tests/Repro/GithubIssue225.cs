// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Linq;
using AwesomeAssertions;
using Serilog.Context;
using TUnit.Core;

namespace Elastic.CommonSchema.Serilog.Tests.Repro
{
	public class GithubIssue225 : LogTestsBase
	{
		public GithubIssue225() : base() { }

		[Test]
		public void Reproduce() => TestLogger((logger, getLogEvents) =>
		{
			using (LogContext.PushProperty("ShipmentId", "my-shipment-id"))
			using (LogContext.PushProperty("ShipmentAmount", 2.3))
				logger.Information("Logging something with log context");

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Message.Should().Be("Logging something with log context");

			info.Labels.Should().NotBeNull().And.ContainKey("ShipmentId");
			info.Labels["ShipmentId"].Should().Be("my-shipment-id");

			info.Metadata.Should().NotBeNull().And.ContainKey("ShipmentAmount");
			info.Metadata["ShipmentAmount"].Should().Be(2.3);

		});
	}
}
