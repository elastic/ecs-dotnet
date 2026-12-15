// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text.Json;
using AwesomeAssertions;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Loggers;
using BenchmarkDotNet.Order;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Running;
using BenchmarkDotNet.Toolchains.InProcess.NoEmit;
using Elastic.CommonSchema.BenchmarkDotNetExporter;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// The exporter writes the benchmark documents to a directory (#338) and can add the columns of the summary table to them (#176).
/// The tests run real benchmarks in process, a dry run, and read what the exporter wrote.
/// </summary>
public class BenchmarkExporterOutputTests
{
	public class Sample
	{
		private static int _sink;

		[Benchmark(Baseline = true)]
		public int Quick()
		{
			// both do work that takes time: a benchmark of nothing has no variance, and BenchmarkDotNet reports a NaN for its skewness
			for (var i = 0; i < 2_000; i++)
				_sink += i;
			return _sink;
		}

		[Benchmark]
		public int Slower()
		{
			var total = 0;
			for (var i = 0; i < 20_000; i++)
				total += i;
			return total;
		}
	}

	private sealed class Constant(string header, string value) : IColumn
	{
		public string Id => "Constant-" + header;
		public string ColumnName => header;
		public bool AlwaysShow => true;
		public ColumnCategory Category => ColumnCategory.Custom;
		public int PriorityInCategory => 0;
		public bool IsNumeric => false;
		public UnitType UnitType => UnitType.Dimensionless;
		public string Legend => header;
		public bool IsAvailable(Summary summary) => true;
		public bool IsDefault(Summary summary, BenchmarkCase benchmarkCase) => false;
		public string GetValue(Summary summary, BenchmarkCase benchmarkCase) => value;
		public string GetValue(Summary summary, BenchmarkCase benchmarkCase, SummaryStyle style) => value;
	}

	private static string NewDirectory() => Path.Combine(Path.GetTempPath(), "ecs-bdn-" + Guid.NewGuid().ToString("N"));

	private static List<JsonElement> Run(ElasticsearchBenchmarkExporterOptions options, string directory, Action<ManualConfig>? configure = null)
	{
		var config = ManualConfig.CreateEmpty()
			.AddJob(Job.Dry.WithToolchain(InProcessNoEmitToolchain.Instance))
			.AddLogger(NullLogger.Instance)
			.AddColumnProvider(DefaultColumnProviders.Instance)
			.WithOrderer(new DefaultOrderer(SummaryOrderPolicy.SlowestToFastest))
			.WithArtifactsPath(Path.Combine(directory, "artifacts"))
			.WithOption(ConfigOptions.DisableOptimizationsValidator, true)
			.AddExporter(new ElasticsearchBenchmarkExporter(options));
		configure?.Invoke(config);
		BenchmarkRunner.Run<Sample>(config);

		var files = Directory.GetFiles(options.OutputDirectory, "*.ndjson");
		files.Should().HaveCount(1);
		return File.ReadAllLines(files[0]).Select(l => JsonDocument.Parse(l).RootElement.Clone()).ToList();
	}

	[Test]
	public void TheDocumentsAreWrittenToTheDirectoryAsNdjsonAndNoElasticsearchIsNeeded()
	{
		var directory = NewDirectory();
		var documents = Run(ElasticsearchBenchmarkExporterOptions.ToDirectory(Path.Combine(directory, "out")), directory);

		documents.Should().HaveCount(2);
		documents.Select(d => d.GetProperty("event").GetProperty("action").GetString()).Should().BeEquivalentTo("Quick", "Slower");
		foreach (var document in documents)
		{
			document.GetProperty("benchmark").GetProperty("mean").GetDouble().Should().BeGreaterThan(0);
			document.TryGetProperty("@timestamp", out _).Should().BeTrue();
			document.GetProperty("benchmark").TryGetProperty("columns", out _).Should().BeFalse("the columns are opt in");
		}
	}

	[Test]
	public void EveryColumnIsExportedWithTheValueOfItsOwnRow()
	{
		var directory = NewDirectory();
		var options = ElasticsearchBenchmarkExporterOptions.ToDirectory(Path.Combine(directory, "out"));
		options.IncludeAllColumns = true;
		var documents = Run(options, directory, c => c.AddColumn(new Constant("My.Extra", "x")));

		foreach (var document in documents)
		{
			var columns = document.GetProperty("benchmark").GetProperty("columns");
			columns.GetProperty("Method").GetString().Should().Be(document.GetProperty("event").GetProperty("action").GetString(), "a row belongs to its own benchmark");
			columns.TryGetProperty("Mean", out _).Should().BeTrue();
			columns.GetProperty("My_Extra").GetString().Should().Be("x", "a dot in a header would be an object in Elasticsearch");
		}
	}

	[Test]
	public void ChosenColumnsAreExportedByHeaderIgnoringCase()
	{
		var directory = NewDirectory();
		var options = ElasticsearchBenchmarkExporterOptions.ToDirectory(Path.Combine(directory, "out"));
		options.IncludeColumns = ["mean", "METHOD", "Nope"];
		var documents = Run(options, directory);

		foreach (var document in documents)
			document.GetProperty("benchmark").GetProperty("columns").EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("Mean", "Method");
	}

	[Test]
	public void AllColumnsWinOverChosenColumns()
	{
		var directory = NewDirectory();
		var options = ElasticsearchBenchmarkExporterOptions.ToDirectory(Path.Combine(directory, "out"));
		options.IncludeColumns = ["Mean"];
		options.IncludeAllColumns = true;
		var documents = Run(options, directory);

		documents.Should().OnlyContain(d => d.GetProperty("benchmark").GetProperty("columns").EnumerateObject().Count() > 1);
	}
}
