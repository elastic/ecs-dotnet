// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.IO;
using System.Linq;
using System.Text;
using AwesomeAssertions;
using TUnit.Core;

namespace Elastic.CommonSchema.Serilog.Tests.Repro
{
	public class GithubIssue31 : LogTestsBase
	{
		public GithubIssue31() : base() { }

		[Test]
		public void Reproduce() => TestLogger((logger, getLogEvents) =>
		{
			logger.Information("Язык {@Data}", new { Значение = "Русский" });

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Message.Should().Be("Язык { Значение: \"Русский\" }");

			var infoString = info.Serialize();
			infoString.Should().Contain("Язык");
			infoString.Should().Contain("Значение");
			infoString.Should().Contain("Русский");

			var stream = new MemoryStream();
			info.Serialize(stream);

			var streamString = Encoding.UTF8.GetString(stream.GetBuffer());
			streamString.Should().Contain("Язык");
			streamString.Should().Contain("Значение");
			streamString.Should().Contain("Русский");
		});
	}
}
