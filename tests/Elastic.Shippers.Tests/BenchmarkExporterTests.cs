// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Collections.Immutable;
using System.Globalization;
using AwesomeAssertions;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Environments;
using BenchmarkDotNet.Loggers;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Validators;
using Elastic.CommonSchema.BenchmarkDotNetExporter;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

public class BenchmarkExporterTests
{
	/// <summary>
	/// A run that produced no reports has nothing to export. The exporter used to wait for a flush that cannot come, 20 seconds, and
	/// then report that nothing was flushed as an error.
	/// </summary>
	// the timeout is the assertion: the wait is 20 seconds, so an exporter that waits fails the test
	[Test, Timeout(10_000)]
	public void ASummaryWithoutReportsIsNotWaitedFor(CancellationToken cancellationToken)
	{
		var summary = new Summary("empty", ImmutableArray<BenchmarkReport>.Empty, HostEnvironmentInfo.GetCurrent(), "results", "log",
			TimeSpan.Zero, CultureInfo.InvariantCulture, ImmutableArray<ValidationError>.Empty, ImmutableArray<IColumnHidingRule>.Empty, SummaryStyle.Default);
		var exporter = new ElasticsearchBenchmarkExporter(new ElasticsearchBenchmarkExporterOptions("http://localhost:1"));
		var logger = new AccumulationLogger();

		exporter.ExportToLog(summary, logger);

		logger.GetLog().Should().NotContain("No flush");
	}
}
