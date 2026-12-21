// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using AwesomeAssertions;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Mapping;
using Elastic.Serilog.Sinks;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using Serilog.Debugging;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// What the sink says to the SelfLog about the events it abandoned names the target it writes to: the data stream, the index, or the wired stream.
/// </summary>
public class SinkAbandonedTargetTests
{
	private const string Prefix = "3 events were abandoned: the sink was disposed before they were exported to ";

	// SelfLog is one writer for the process: no other test may run while this one has it
	[Test, NotInParallel]
	public void AbandonedEventsNameTheDataStream() =>
		Abandoned(new ElasticsearchSinkOptions(Transport()) { DataStream = new DataStreamName("logs", "abandoned", "ns") })
			.Should().EndWith(Prefix + "logs-abandoned-ns");

	[Test, NotInParallel]
	public void AbandonedEventsNameTheIndexFormat() =>
		Abandoned(new ElasticsearchSinkOptions(Transport()) { IndexFormat = "app-{0:yyyy.MM.dd}" })
			.Should().EndWith(Prefix + "app-{0:yyyy.MM.dd}");

	[Test, NotInParallel]
	public void AbandonedEventsNameTheWiredStream() =>
		Abandoned(new ElasticsearchSinkOptions(Transport()) { WiredStream = WiredStreamIngestEndpoint.LogsEcs })
			.Should().EndWith(Prefix + WiredStreamIngestEndpoint.LogsEcs.ToBulkPathPrefix());

	private static string Abandoned(ElasticsearchSinkOptions options)
	{
		var lines = new List<string>();
		SelfLog.Enable(line => { lock (lines) { lines.Add(line.TrimEnd()); } });
		try { new SelfLogCallbackListener<Elastic.CommonSchema.Serilog.LogEventEcsDocument>(options).ItemsAbandonedCallback!(3); }
		finally { SelfLog.Disable(); }
		return lines.Should().ContainSingle().Subject;
	}

	private static DistributedTransport Transport() =>
		new(new TransportConfigurationDescriptor(new SingleNodePool(new Uri("http://localhost:9200")), productRegistration: ElasticsearchProductRegistration.Default));
}
