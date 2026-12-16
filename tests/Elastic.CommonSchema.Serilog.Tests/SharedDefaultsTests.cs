// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Linq;
using AwesomeAssertions;
using Serilog;
using TUnit.Core;

namespace Elastic.CommonSchema.Serilog.Tests
{
	public class SharedDefaultsTests : LogTestsBase
	{
		[Test]
		public void EcsPropertiesOfAnEventDoNotLeakIntoLaterDocuments() => TestLogger((logger, getLogEvents) =>
		{
			logger.ForContext("host.os.family", "leaked-family")
				.ForContext("service.version", "leaked-version")
				.ForContext("MachineName", "leaked-machine")
				.ForContext("ecs.version", "leaked-ecs")
				.Information("first");
			logger.Information("second");

			var docs = ToEcsEvents(getLogEvents()).Select(e => e.Item2).ToList();
			docs[0].Host!.Os!.Family.Should().Be("leaked-family");
			docs[0].Service!.Version.Should().Be("leaked-version");
			docs[0].Host!.Name.Should().Be("leaked-machine");

			docs[1].Host!.Os!.Family.Should().BeNull();
			docs[1].Service!.Version.Should().NotBe("leaked-version");
			docs[1].Host!.Name.Should().NotBe("leaked-machine");
			docs[1].Ecs!.Version.Should().NotBe("leaked-ecs");
		});
	}
}
