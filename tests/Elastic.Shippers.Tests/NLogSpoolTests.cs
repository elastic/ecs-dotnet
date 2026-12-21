// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using AwesomeAssertions;
using Elastic.Channels.DiskSpooling;
using NLog;
using NLog.Config;
using NLog.Layouts;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary> The disk spool of the NLog target: what the cluster refused is on disk, and a target that starts on the directory sends it </summary>
public class NLogSpoolTests
{
	private static string TempDirectory() => Path.Combine(Path.GetTempPath(), "nlog-spool-" + Guid.NewGuid().ToString("N"));

	private static LogFactory Factory(global::NLog.Targets.ElasticsearchTarget target)
	{
		var factory = new LogFactory();
		var config = new LoggingConfiguration(factory);
		config.AddRule(NLog.LogLevel.Trace, NLog.LogLevel.Fatal, target);
		factory.Configuration = config;
		return factory;
	}

	[Test, Timeout(60_000)]
	public async Task EventsTheClusterRefusedAreSentByATargetThatStartsOnTheDirectory(CancellationToken cancellationToken)
	{
		var directory = TempDirectory();
		try
		{
			var down = new SpoolCluster(503);
			var first = Factory(new global::NLog.Targets.ElasticsearchTarget
			{
				RequestInvoker = down, Name = "elastic", SpoolDirectory = directory, SpoolDrainWaitSeconds = 1, OutboundBufferMaxSize = 1,
				ExportMaxRetries = 1
			});
			first.GetLogger("spool").Info("first spooled event");
			first.GetLogger("spool").Info("second spooled event");
			await down.FirstBulk();
			// the wait ends inside the request of the channel: go on from another thread, or the shutdown waits for that request
			await Task.Yield();
			first.Shutdown();

			var up = new SpoolCluster(200);
			var second = Factory(new global::NLog.Targets.ElasticsearchTarget { RequestInvoker = up, Name = "elastic", SpoolDirectory = directory });
			// a target starts when the first event reaches it; the backlog is sent without one more
			second.GetLogger("spool").Info("third event, after the restart");
			var sent = await up.BulkBodies(3);
			second.Shutdown();

			sent.Should().Contain("first spooled event").And.Contain("second spooled event");
		}
		finally
		{
			if (Directory.Exists(directory))
				Directory.Delete(directory, true);
		}
	}

	[Test, Timeout(60_000)]
	public async Task ALayoutDirectoryIsRenderedAndTheBacklogSurvivesARestart(CancellationToken cancellationToken)
	{
		const string variable = "ELASTIC_NLOG_SPOOL_TEST_ROOT";
		var root = TempDirectory();
		var previous = Environment.GetEnvironmentVariable(variable);
		Environment.SetEnvironmentVariable(variable, root);
		try
		{
			var layout = "${environment:" + variable + "}/spool";
			var expected = root + "/spool";
			var down = new SpoolCluster(503);
			var first = Factory(new global::NLog.Targets.ElasticsearchTarget
			{
				RequestInvoker = down, Name = "elastic", SpoolDirectory = layout, SpoolDrainWaitSeconds = 1, OutboundBufferMaxSize = 1,
				ExportMaxRetries = 1
			});
			first.GetLogger("spool").Info("first spooled event");
			first.GetLogger("spool").Info("second spooled event");
			await down.FirstBulk();
			await Task.Yield();
			first.Shutdown();

			// the renderer was expanded: the directory exists, and nothing was made of the literal text
			Directory.Exists(expected).Should().BeTrue();
			Directory.Exists(Path.Combine(Directory.GetCurrentDirectory(), "${environment:" + variable + "}")).Should().BeFalse();

			var up = new SpoolCluster(200);
			var second = Factory(new global::NLog.Targets.ElasticsearchTarget { RequestInvoker = up, Name = "elastic", SpoolDirectory = layout });
			second.GetLogger("spool").Info("third event, after the restart");
			var sent = await up.BulkBodies(3);
			second.Shutdown();

			sent.Should().Contain("first spooled event").And.Contain("second spooled event");
		}
		finally
		{
			Environment.SetEnvironmentVariable(variable, previous);
			if (Directory.Exists(root))
				Directory.Delete(root, true);
		}
	}

	[Test]
	public void TheDirectoryAttributeIsALayoutAndALiteralPathStaysLiteral()
	{
		const string variable = "ELASTIC_NLOG_SPOOL_TEST_XML";
		var previous = Environment.GetEnvironmentVariable(variable);
		Environment.SetEnvironmentVariable(variable, "/somewhere");
		try
		{
			var xml = """
				<nlog xmlns="http://www.nlog-project.org/schemas/NLog.xsd" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" throwConfigExceptions="true">
					<extensions><add assembly="Elastic.NLog.Targets"/></extensions>
					<targets>
						<target xsi:type="Elasticsearch" name="elastic" SpoolDirectory="${environment:ELASTIC_NLOG_SPOOL_TEST_XML}/spool" />
					</targets>
					<rules><logger name="*" minlevel="Info" writeTo="elastic" /></rules>
				</nlog>
				""";
			var factory = new LogFactory();
			factory.Setup().LoadConfigurationFromXml(xml);
			var target = factory.Configuration!.FindTargetByName<global::NLog.Targets.ElasticsearchTarget>("elastic")!;
			target.SpoolDirectory.Should().BeOfType<SimpleLayout>();
			target.SpoolDirectory!.Render(LogEventInfo.CreateNullEvent()).Should().Be("/somewhere/spool");

			var literal = new global::NLog.Targets.ElasticsearchTarget { SpoolDirectory = "/var/spool/app" };
			literal.SpoolDirectory!.Render(LogEventInfo.CreateNullEvent()).Should().Be("/var/spool/app");
		}
		finally
		{
			Environment.SetEnvironmentVariable(variable, previous);
		}
	}

	[Test]
	public void TheAttributesOfTheTargetBindTheSpool()
	{
		var directory = TempDirectory();
		var xml = $"""
			<nlog xmlns="http://www.nlog-project.org/schemas/NLog.xsd" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" throwConfigExceptions="true">
				<extensions><add assembly="Elastic.NLog.Targets"/></extensions>
				<targets>
					<target xsi:type="Elasticsearch" name="elastic"
						SpoolDirectory="{directory}" SpoolMaxBytes="314572800" SpoolDurability="FsyncPerBatch" SpoolFullMode="DropOldest"
						SpoolMaxAgeSeconds="21600" SpoolDrainWaitSeconds="3" />
				</targets>
				<rules><logger name="*" minlevel="Info" writeTo="elastic" /></rules>
			</nlog>
			""";
		var factory = new LogFactory();
		factory.Setup().LoadConfigurationFromXml(xml);

		var target = factory.Configuration!.FindTargetByName<global::NLog.Targets.ElasticsearchTarget>("elastic")!;
		target.SpoolDirectory!.Render(LogEventInfo.CreateNullEvent()).Should().Be(directory);
		target.SpoolMaxBytes.Should().Be(300L * 1024 * 1024);
		target.SpoolDurability.Should().Be(SpoolDurability.FsyncPerBatch);
		target.SpoolFullMode.Should().Be(SpoolFullMode.DropOldest);
		target.SpoolMaxAgeSeconds.Should().Be(6 * 3600);
		target.SpoolDrainWaitSeconds.Should().Be(3);
	}

	[Test]
	public void WithoutADirectoryThereIsNoSpool()
	{
		var target = new global::NLog.Targets.ElasticsearchTarget();
		target.SpoolDirectory.Should().BeNull();
		target.SpoolDurability.Should().BeNull("what is not set keeps the default of the spool");
		target.SpoolFullMode.Should().BeNull();
	}
}
