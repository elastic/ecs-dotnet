// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Linq;
using AwesomeAssertions;
using Serilog.Context;
using TUnit.Core;

namespace Elastic.CommonSchema.Serilog.Tests.Repro;

public class GithubIssue402 : LogTestsBase
{
	public GithubIssue402() : base() { }

	private void Setup<T>(string key, T value, Action<EcsDocument, T> assert) => TestLogger((logger, getLogEvents) =>
	{
		LogTemplateProperties.All.Should().Contain(key);
		using (LogContext.PushProperty(key, value))
			logger.Information("Logging something with log context");

		var logEvents = getLogEvents();
		logEvents.Should().HaveCount(1);

		var ecsEvents = ToEcsEvents(logEvents);

		var (_, info) = ecsEvents.First();
		info.Message.Should().Be("Logging something with log context");
		assert(info, value);

		//info.Labels.Should().NotBeNull().And.ContainKey("client.user.id");
		//info.Labels["ShipmentId"].Should().Be("my-shipment-id");

		//info.Metadata.Should().NotBeNull().And.ContainKey("ShipmentAmount");
		//info.Metadata["ShipmentAmount"].Should().Be(2.3);
	});

	[Test]
	public void CanAssignNestedAs() => Setup("client.as.number", 1, (info, v) =>
	{
		info.Client.Should().NotBeNull();
		info.Client!.As.Should().NotBeNull();
		info.Client!.As!.Number.Should().Be(v);
	});

	[Test]
	public void CanAssignNestedNatIp() => Setup("client.nat.ip", "ip", (info, v) =>
	{
		info.Client.Should().NotBeNull();
		info.Client!.NatIp.Should().Be(v);
	});

	[Test]
	public void CanAssignDeeplyNestedThreatX509() => Setup("threat.indicator.x509.serial_number", "123", (info, v) =>
	{
		info.Threat.Should().NotBeNull();
		info.Threat!.IndicatorX509.Should().NotBeNull();
		info.Threat!.IndicatorX509!.SerialNumber.Should().Be(v);
		//info.Threat.IndicatorFile.Pe.Company
	});
	[Test]
	public void CanAssignMultipleEntitiesDeep() => Setup("threat.indicator.file.pe.company", "comp", (info, v) =>
	{
		info.Threat.Should().NotBeNull();
		info.Threat!.IndicatorFile.Should().NotBeNull();
		info.Threat!.IndicatorFile!.Pe.Should().NotBeNull();
		info.Threat.IndicatorFile!.Pe!.Company.Should().Be(v);
	});

	[Test]
	public void CanAssignThreatIndicatorAs() => Setup("threat.indicator.as.number", 123, (info, v) =>
	{
		info.Threat.Should().NotBeNull();
		info.Threat!.IndicatorAs.Should().NotBeNull();
		info.Threat!.IndicatorAs!.Number.Should().Be(v);
	});

	[Test]

	[Skip("self referential process parent not (yet) supported")]
	public void CanAssignProcesssParent() => Setup("process.parent.executable", "bin", (info, v) =>
	{
		info.Process.Should().NotBeNull();
	});
}
