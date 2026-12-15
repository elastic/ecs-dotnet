// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text;
using AwesomeAssertions;
using CsCheck;
using Elastic.Serilog.Sinks;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using Serilog.Core;
using Serilog.Events;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// The lifecycle of the Serilog sink against a model, over every sequence of operations: it is open until it is disposed and closed
/// after, an event emitted to a closed sink is reported to the failure listener and one emitted to an open sink is not, and neither
/// Emit nor Dispose ever throws (Serilog sinks must not).
/// </summary>
public class SinkLifecycleProperties
{
	private static readonly DateTimeOffset Moment = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

	private enum Op { Emit, Dispose }

	[Test, Timeout(120_000)]
	public void ASinkReportsWhatItIsGivenAfterItIsDisposed(CancellationToken cancellationToken) =>
		Gen.Enum<Op>().Array[0, 12].Sample(ops =>
		{
			var listener = new Listener();
			var sink = Sink(listener);
			var expectedFailures = 0;
			var disposed = false;

			foreach (var op in ops)
			{
				switch (op)
				{
					case Op.Emit:
						sink.Emit(Event());
						if (disposed)
							expectedFailures++;
						break;
					case Op.Dispose:
						sink.Dispose();
						disposed = true;
						break;
				}
				listener.Failures.Should().Be(expectedFailures, "only what is emitted to a disposed sink is reported");
			}

			sink.Dispose(); // idempotent
			listener.Failures.Should().Be(expectedFailures);
		}, iter: Iterations);

	private static int Iterations => int.TryParse(Environment.GetEnvironmentVariable("CSCHECK_ITERATIONS"), out var n) ? n : 60;

	private static ElasticsearchSink Sink(Listener listener)
	{
		var cluster = new InMemoryRequestInvoker(Encoding.UTF8.GetBytes("{\"errors\":false,\"items\":[]}"), statusCode: 200);
		var sink = new ElasticsearchSink(new ElasticsearchSinkOptions(new DistributedTransport(new TransportConfigurationDescriptor(
			new SingleNodePool(new Uri("http://localhost:9200")), invoker: cluster, productRegistration: ElasticsearchProductRegistration.Default))));
		((ISetLoggingFailureListener)sink).SetFailureListener(listener);
		return sink;
	}

	private static LogEvent Event() =>
		new(Moment, LogEventLevel.Information, null, new MessageTemplate("hello", []), []);

	private sealed class Listener : ILoggingFailureListener
	{
		private int _failures;

		public int Failures => Volatile.Read(ref _failures);

		public void OnLoggingFailed(object sender, LoggingFailureKind kind, string message, IReadOnlyCollection<LogEvent>? events, Exception? exception) =>
			Interlocked.Add(ref _failures, events?.Count ?? 1);
	}
}
