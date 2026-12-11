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
/// What becomes of an event on its way to the cluster, over every sequence of answers the cluster can give: each event is stored
/// or reported as lost, exactly once, and the number of bulk requests is what the retry rules of the channel predict.
/// </summary>
public class ChannelDeliveryProperties
{
	private static readonly DateTimeOffset Moment = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

	// the first request of an event is followed by at most this many retries (BufferOptions.ExportMaxRetries)
	private const int MaxRetries = 3;

	private enum Answer { Ok, TooManyRequests, Unavailable, BadGateway, ServerError, ItemUnavailable, Throws }

	private sealed record Scenario(int Events, Answer[] Script);

	private static readonly Gen<Scenario> Scenarios = Gen.Select(Gen.Int[1, 4], Gen.Enum<Answer>().Array[0, 14], (events, script) => new Scenario(events, script));

	/// <summary>
	/// The rules, restated without the channel: a bulk answered with 429 or 503, or whose item says 503, is sent again up to
	/// <see cref="MaxRetries"/> times and is lost when the last answer is still one of those. One that threw, or that the cluster
	/// answered with 500 or 502 (it may have been processed: sending it again could index twice), is lost at once. Ok stores the event.
	/// The cluster says Ok when its script is used up.
	/// </summary>
	private static (int bulks, int stored, int lost) Predict(Scenario s)
	{
		int bulks = 0, stored = 0, lost = 0, next = 0;
		Answer Take() { bulks++; return next < s.Script.Length ? s.Script[next++] : Answer.Ok; }
		for (var e = 0; e < s.Events; e++)
		{
			for (var attempt = 0; ; attempt++)
			{
				var answer = Take();
				if (answer == Answer.Ok) { stored++; break; }
				if (answer is Answer.Throws or Answer.BadGateway or Answer.ServerError || attempt == MaxRetries) { lost++; break; }
			}
		}
		return (bulks, stored, lost);
	}

	[Test, Timeout(120_000)]
	public void EveryEventIsStoredOrReportedLostOnce(CancellationToken cancellationToken) =>
		Scenarios.Sample(s =>
		{
			var cluster = new ScriptedCluster(s.Script);
			var listener = new Listener();
			var done = new CountdownEvent(1);
			using (var sink = Sink(cluster, done, listener))
			{
				for (var i = 0; i < s.Events; i++)
				{
					done.Reset(1);
					sink.Emit(Event());
					// the export, retries included, is over when the buffer says so
					done.Wait(cancellationToken);
				}
			}

			var (bulks, stored, lost) = Predict(s);
			cluster.Bulks.Should().Be(bulks, "the number of bulk requests follows the retry rules");
			cluster.Stored.Should().Be(stored, "the events the cluster accepted");
			listener.Lost.Should().Be(lost, "the events reported as lost");
			(cluster.Stored + listener.Lost).Should().Be(s.Events, "each event is stored or reported lost, never both and never neither");
		}, iter: Iterations);

	private static int Iterations => int.TryParse(Environment.GetEnvironmentVariable("CSCHECK_ITERATIONS"), out var n) ? n : 60;

	private static ElasticsearchSink Sink(IRequestInvoker cluster, CountdownEvent done, Listener listener)
	{
		var sink = new ElasticsearchSink(new ElasticsearchSinkOptions(new DistributedTransport(new TransportConfigurationDescriptor(
			new SingleNodePool(new Uri("http://localhost:9200")), invoker: cluster, productRegistration: ElasticsearchProductRegistration.Default)))
		{
			ConfigureChannel = c =>
			{
				c.BufferOptions.WaitHandle = done;
				c.BufferOptions.OutboundBufferMaxSize = 1;
				c.BufferOptions.ExportBackoffPeriod = _ => TimeSpan.Zero;
			}
		});
		((ISetLoggingFailureListener)sink).SetFailureListener(listener);
		return sink;
	}

	private static LogEvent Event() =>
		new(Moment, LogEventLevel.Information, null, new MessageTemplate("hello", []), []);

	private sealed class Listener : ILoggingFailureListener
	{
		private int _lost;

		public int Lost => Volatile.Read(ref _lost);

		public void OnLoggingFailed(object sender, LoggingFailureKind kind, string message, IReadOnlyCollection<LogEvent>? events, Exception? exception) =>
			Interlocked.Add(ref _lost, events?.Count ?? 1);
	}

	/// <summary> Answers the bulk requests from its script, one answer each, then says Ok. Everything else it answers Ok. </summary>
	private sealed class ScriptedCluster(Answer[] script) : IRequestInvoker
	{
		private const string Ok = "{\"errors\":false,\"items\":[{\"create\":{\"status\":201}}]}";
		private readonly InMemoryRequestInvoker _ok = new(Encoding.UTF8.GetBytes(Ok), statusCode: 200);
		private readonly InMemoryRequestInvoker _tooMany = new([], statusCode: 429);
		private readonly InMemoryRequestInvoker _unavailable = new([], statusCode: 503);
		private readonly InMemoryRequestInvoker _badGateway = new([], statusCode: 502);
		private readonly InMemoryRequestInvoker _serverError = new([], statusCode: 500);
		private readonly InMemoryRequestInvoker _itemUnavailable =
			new(Encoding.UTF8.GetBytes("{\"errors\":true,\"items\":[{\"create\":{\"status\":503,\"error\":{\"type\":\"unavailable\",\"reason\":\"x\"}}}]}"), statusCode: 200);
		private int _bulks;
		private int _stored;

		public int Bulks => Volatile.Read(ref _bulks);

		public int Stored => Volatile.Read(ref _stored);

		public ResponseFactory ResponseFactory => _ok.ResponseFactory;

		public TResponse Request<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
			where TResponse : TransportResponse, new() =>
			Pick(endpoint).Request<TResponse>(endpoint, boundConfiguration, postData);

		public Task<TResponse> RequestAsync<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData, CancellationToken cancellationToken)
			where TResponse : TransportResponse, new() =>
			Pick(endpoint).RequestAsync<TResponse>(endpoint, boundConfiguration, postData, cancellationToken);

		private InMemoryRequestInvoker Pick(Endpoint endpoint)
		{
			if (!endpoint.Uri.AbsolutePath.Contains("_bulk", StringComparison.Ordinal))
				return _ok;
			var n = Interlocked.Increment(ref _bulks) - 1;
			switch (n < script.Length ? script[n] : Answer.Ok)
			{
				case Answer.TooManyRequests: return _tooMany;
				case Answer.Unavailable: return _unavailable;
				case Answer.BadGateway: return _badGateway;
				case Answer.ServerError: return _serverError;
				case Answer.ItemUnavailable: return _itemUnavailable;
				case Answer.Throws: throw new HttpRequestException("connection reset");
				default:
					Interlocked.Increment(ref _stored);
					return _ok;
			}
		}

		public void Dispose() { }
	}
}
