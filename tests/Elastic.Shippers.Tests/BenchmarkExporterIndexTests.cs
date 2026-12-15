// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using AwesomeAssertions;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Loggers;
using BenchmarkDotNet.Running;
using BenchmarkDotNet.Toolchains.InProcess.NoEmit;
using Elastic.CommonSchema.BenchmarkDotNetExporter;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary> The benchmark exporter can write to an index, and to a write alias, as well as to a data stream (#447). </summary>
public class BenchmarkExporterIndexTests
{
	private static async Task<string> Exports(Action<ElasticsearchBenchmarkExporterOptions> configure)
	{
		var cluster = new BulkRecorder();
		var options = new ElasticsearchBenchmarkExporterOptions(new Uri("http://localhost:9200")) { EnableDebugMode = false };
		configure(options);
		var exporter = new ElasticsearchBenchmarkExporter(options,
			o => new TransportConfiguration(new SingleNodePool(o.Nodes[0]), cluster, null!, ElasticsearchProductRegistration.Default));
		var artifacts = Path.Combine(Path.GetTempPath(), "ecs-bdn-" + Guid.NewGuid().ToString("N"));
		var config = ManualConfig.CreateEmpty()
			.AddJob(Job.Default.WithToolchain(InProcessNoEmitToolchain.Instance).WithLaunchCount(1).WithWarmupCount(1).WithIterationCount(5).WithInvocationCount(16).WithUnrollFactor(1))
			.AddLogger(NullLogger.Instance)
			.AddColumnProvider(BenchmarkDotNet.Columns.DefaultColumnProviders.Instance)
			.WithArtifactsPath(artifacts)
			.WithOption(ConfigOptions.DisableOptimizationsValidator, true)
			.AddExporter(exporter);
		BenchmarkRunner.Run<BenchmarkExporterOutputTests.Sample>(config);
		return await cluster.Request();
	}

	[Test, Timeout(60_000)]
	public async Task TheExporterWritesToADataStreamByDefault(CancellationToken cancellationToken) =>
		(await Exports(_ => { })).Should().Contain("benchmarks-dotnet-default");

	[Test, Timeout(60_000)]
	public async Task TheExporterWritesToTheIndexOfTheFormat(CancellationToken cancellationToken) =>
		(await Exports(o => o.IndexFormat = "bench-{0:yyyy}")).Should().Contain("bench-" + DateTime.Now.Year).And.NotContain("benchmarks-dotnet");

	[Test, Timeout(60_000)]
	public async Task TheExporterWritesToTheWriteAliasAsItIs(CancellationToken cancellationToken) =>
		(await Exports(o => { o.IndexFormat = "bench-write"; o.IndexIsWriteAlias = true; })).Should().Contain("bench-write").And.NotContain("benchmarks-dotnet");
}
