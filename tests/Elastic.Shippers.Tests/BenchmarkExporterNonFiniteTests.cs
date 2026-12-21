// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text.Json;
using AwesomeAssertions;
using BenchmarkDotNet.Mathematics;
using Elastic.Channels;
using Elastic.CommonSchema.BenchmarkDotNetExporter.Domain;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// JSON has no NaN and no Infinity. A statistic that is not finite (the skewness of iterations that all took the same time) used to make the
/// channel throw an ArgumentException and fail the whole export (#681). It is now left out of the document, as a null.
/// </summary>
public class BenchmarkExporterNonFiniteTests
{
	private static BenchmarkDocument Document(Statistics statistics, string action) => new()
	{
		Benchmark = new BenchmarkData(statistics, true),
		Event = new BenchmarkEvent { Action = action }
	};

	private static Statistics Constant() => new([1, 1, 1]);

	/// <summary> The documents the channel sends in one bulk request, with the channel the exporter builds </summary>
	private static async Task<List<JsonElement>> Bulk(params BenchmarkDocument[] documents)
	{
		var cluster = new BulkRecorder();
		var exceptions = new List<Exception>();
		var transport = new DistributedTransport<ITransportConfiguration>(
			new TransportConfiguration(new SingleNodePool(new Uri("http://localhost:9200")), cluster, null!, ElasticsearchProductRegistration.Default));
		var channelOptions = new EcsDataStreamChannelOptions<BenchmarkDocument>(transport, new DataStreamName("benchmarks", "dotnet", "default"))
		{
			BufferOptions = new BufferOptions { OutboundBufferMaxSize = documents.Length, OutboundBufferMaxLifetime = TimeSpan.FromSeconds(5) },
			ExportExceptionCallback = e => { lock (exceptions) exceptions.Add(e); }
		};
		using var channel = new EcsDataStreamChannel<BenchmarkDocument>(channelOptions);
		foreach (var d in documents)
			channel.TryWrite(d).Should().BeTrue();
		var body = await cluster.Request();
		exceptions.Should().BeEmpty();
		return body.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1).Where((_, i) => i % 2 == 1)
			.Select(l => JsonDocument.Parse(l).RootElement.Clone()).ToList();
	}

	[Test, Timeout(60_000)]
	public async Task ANaNStatisticDoesNotFailTheExportAndTheOtherDocumentsAreSent(CancellationToken cancellationToken)
	{
		var documents = await Bulk(Document(Constant(), "bad"), Document(new Statistics([1, 2, 3, 4, 10]), "good"));

		documents.Select(d => d.GetProperty("event").GetProperty("action").GetString()).Should().BeEquivalentTo("bad", "good");
		var bad = documents.Single(d => d.GetProperty("event").GetProperty("action").GetString() == "bad").GetProperty("benchmark");
		bad.GetProperty("mean").GetDouble().Should().Be(1);
		bad.GetProperty("n").GetInt32().Should().Be(3);
		bad.GetProperty("success").GetBoolean().Should().BeTrue();
		bad.GetProperty("percentiles").GetProperty("p50").GetDouble().Should().Be(1);
		bad.TryGetProperty("skewness", out var skewness).Should().BeTrue();
		skewness.ValueKind.Should().Be(JsonValueKind.Null, "a statistic that is not a number is no value, and not a bogus number");
	}

	[Test, Timeout(60_000)]
	public async Task InfinityAndMinusInfinityAreLeftOutToo(CancellationToken cancellationToken)
	{
		var documents = await Bulk(
			Document(new Statistics([1, double.PositiveInfinity, 2]), "plus"),
			Document(new Statistics([double.NegativeInfinity, 1, 2]), "minus"),
			Document(new Statistics([1, 2, 3, 4, 10]), "good"));

		documents.Select(d => d.GetProperty("event").GetProperty("action").GetString()).Should().BeEquivalentTo("plus", "minus", "good");
		foreach (var document in documents)
		{
			var benchmark = document.GetProperty("benchmark");
			benchmark.GetProperty("n").GetInt32().Should().BeGreaterThan(0);
			benchmark.GetProperty("success").GetBoolean().Should().BeTrue();
		}
		var plus = documents.Single(d => d.GetProperty("event").GetProperty("action").GetString() == "plus").GetProperty("benchmark");
		plus.GetProperty("max").ValueKind.Should().Be(JsonValueKind.Null);
		plus.GetProperty("min").GetDouble().Should().Be(1);
		var minus = documents.Single(d => d.GetProperty("event").GetProperty("action").GetString() == "minus").GetProperty("benchmark");
		minus.GetProperty("min").ValueKind.Should().Be(JsonValueKind.Null);
		minus.GetProperty("max").GetDouble().Should().Be(2);
	}

	/// <summary> The file output used to write the string "NaN" while Elasticsearch failed: both leave the statistic out now </summary>
	[Test]
	public void TheFileOutputWritesTheSameNullAsElasticsearch()
	{
		var json = JsonDocument.Parse(Document(Constant(), "bad").Serialize()).RootElement.GetProperty("benchmark");

		json.GetProperty("skewness").ValueKind.Should().Be(JsonValueKind.Null);
		json.GetProperty("mean").GetDouble().Should().Be(1);
	}

	[Test]
	public void ANullStatisticReadsBackAsNaNAndAFiniteOneUnchanged()
	{
		var benchmark = JsonDocument.Parse(Document(Constant(), "bad").Serialize()).RootElement.GetProperty("benchmark").GetRawText();

		var read = JsonSerializer.Deserialize<BenchmarkData>(benchmark)!;

		double.IsNaN(read.Skewness).Should().BeTrue();
		read.Mean.Should().Be(1);
	}

	/// <summary> Finite values are written exactly as before the converter: this is the output of the code without it </summary>
	[Test]
	public void FiniteStatisticsAreWrittenAsTheyWere()
	{
		var json = JsonDocument.Parse(Document(new Statistics([1, 2, 3, 4, 10]), "good").Serialize()).RootElement.GetProperty("benchmark").GetRawText();

		json.Should().Be("{\"success\":true,\"all_outliers\":[10],\"interquartile_range\":2,\"kurtosis\":1.7843200000000001,\"lower_fence\":-1,\"lower_outliers\":[],\"max\":10,\"mean\":4,\"median\":3,\"min\":1,\"n\":5,\"percentiles\":{\"p0\":1,\"p25\":2,\"p50\":3,\"p67\":3.68,\"p80\":5.200000000000001,\"p85\":6.400000000000002,\"p90\":7.599999999999998,\"p95\":8.799999999999999,\"p100\":10},\"q1\":2,\"q3\":4,\"skewness\":0.8145870119269027,\"standard_deviation\":3.5355339059327378,\"standard_error\":1.5811388300841895,\"upper_fence\":7,\"upper_outliers\":[10],\"variance\":12.5}");
	}
}
