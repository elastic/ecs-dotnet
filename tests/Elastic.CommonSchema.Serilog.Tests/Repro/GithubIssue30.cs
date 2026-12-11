// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Linq;
using AwesomeAssertions;
using Serilog;
using TUnit.Core;

namespace Elastic.CommonSchema.Serilog.Tests.Repro
{
	public class GithubIssue30 : LogTestsBase
	{
		public GithubIssue30() : base() =>
			LoggerConfiguration = LoggerConfiguration
				.Enrich.WithThreadId()
				.Enrich.WithThreadName()
				.Enrich.WithMachineName()
				.Enrich.WithProcessId()
				.Enrich.WithProcessName()
				.Enrich.WithEnvironmentUserName();

		[Test]
		public void DoesNotCaptureSurroundingDoubleQuotes() => TestLogger((logger, getLogEvents) =>
		{
			logger.Information("My log message!");

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Log.Level.Should().Be("Information");
			info.Error.Should().BeNull();

			info.Host.Name.Should().NotBeEmpty().And.NotContain("\"");
			info.Process.Name.Should().NotBeEmpty().And.NotContain("\"");
			info.Process.Pid.Should().BeGreaterThan(0);
			info.Process.ThreadId.Should().NotBeNull().And.NotBe(info.Process.Pid);
		});
	}
}
