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
/// What becomes of events that travel in one bulk request, over every sequence of answers the cluster can give, among them the ones
/// where some items of the bulk fail and the rest are stored: the items that failed are sent again, alone, and each event is stored
/// or reported lost exactly once.
/// </summary>
public class ChannelBatchProperties
{
	private static readonly DateTimeOffset Moment = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

	// the first request of a bulk is followed by at most this many retries (BufferOptions.ExportMaxRetries)
	private const int MaxRetries = 3;

	private enum Kind { Ok, TooManyRequests, Unavailable, BadGateway, GatewayTimeout, ServerError, Throws, SomeItemsFailing }

	/// <summary> What the cluster answers: for <see cref="Kind.SomeItemsFailing"/> the bit <c>i</c> of the mask says item <c>i</c> of the bulk fails with <c>ItemStatus</c>, a status an item is sent again for </summary>
	private readonly record struct Answer(Kind Kind, int Mask, int ItemStatus);

	private sealed record Scenario(int Events, Answer[] Script);

	private static readonly Gen<Answer> Answers = Gen.Select(Gen.Enum<Kind>(), Gen.Int[0, 15], Gen.OneOf(429, 502, 503, 504), (kind, mask, status) => new Answer(kind, mask, status));

	private static readonly Gen<Scenario> Scenarios = Gen.Select(Gen.Int[1, 4], Answers.Array[0, 12], (events, script) => new Scenario(events, script));

	private static int Failing(int mask, int items) => Enumerable.Range(0, items).Count(i => (mask & (1 << i)) != 0);

	/// <summary>
	/// The rules, restated without the channel. The bulk starts with every event. A whole answer of 429 or 503 sends all the items that are left
	/// again, up to <see cref="MaxRetries"/> times, and loses them when the last answer is still one of those. 500, 502, 504 and a request that threw
	/// lose them at once. Items answered with 429, 502, 503 or 504 are sent again alone, the others are stored. Ok stores what is left. The cluster says Ok when
	/// its script is used up.
	/// </summary>
	private static (int bulks, int stored, int lost) Predict(Scenario s)
	{
		int bulks = 0, stored = 0, lost = 0, next = 0, left = s.Events;
		for (var attempt = 0; left > 0; attempt++)
		{
			bulks++;
			var answer = next < s.Script.Length ? s.Script[next++] : new Answer(Kind.Ok, 0, 0);
			switch (answer.Kind)
			{
				case Kind.Ok:
					stored += left;
					left = 0;
					break;
				case Kind.TooManyRequests or Kind.Unavailable:
					if (attempt == MaxRetries) { lost += left; left = 0; }
					break;
				case Kind.SomeItemsFailing:
					var failing = Failing(answer.Mask, left);
					stored += left - failing;
					left = failing;
					if (left > 0 && attempt == MaxRetries) { lost += left; left = 0; }
					break;
				default: // 500, 502, 504, a request that threw
					lost += left;
					left = 0;
					break;
			}
		}
		return (bulks, stored, lost);
	}

	[Test, Timeout(120_000)]
	public void EveryEventOfABulkIsStoredOrReportedLostOnce(CancellationToken cancellationToken) =>
		Scenarios.Sample(s =>
		{
			var cluster = new ScriptedCluster(s.Script, s.Events);
			var listener = new Listener();
			var done = new CountdownEvent(1);
			using (var sink = Sink(cluster, done, listener, s.Events))
			{
				for (var i = 0; i < s.Events; i++)
					sink.Emit(Event());
				// the export, retries included, is over when the buffer says so
				done.Wait(cancellationToken);
			}

			var (bulks, stored, lost) = Predict(s);
			cluster.Bulks.Should().Be(bulks, "the number of bulk requests follows the retry rules");
			cluster.Stored.Should().Be(stored, "the events the cluster stored");
			listener.Lost.Should().Be(lost, "the events reported as lost");
			(cluster.Stored + listener.Lost).Should().Be(s.Events, "each event is stored or reported lost, never both and never neither");
		}, iter: int.TryParse(Environment.GetEnvironmentVariable("CSCHECK_ITERATIONS"), out var n) ? n : 60, threads: 1);

	private static ElasticsearchSink Sink(IRequestInvoker cluster, CountdownEvent done, Listener listener, int events)
	{
		var sink = new ElasticsearchSink(new ElasticsearchSinkOptions(new DistributedTransport(new TransportConfigurationDescriptor(
			new SingleNodePool(new Uri("http://localhost:9200")), invoker: cluster, productRegistration: ElasticsearchProductRegistration.Default)))
		{
			ConfigureChannel = c =>
			{
				c.BufferOptions.WaitHandle = done;
				// the events fill the buffer: they leave in one bulk request
				c.BufferOptions.OutboundBufferMaxSize = events;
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

	/// <summary>
	/// Answers the bulk requests from its script, one answer each, then says Ok. It follows how many items are left in the bulk, as the
	/// channel does: a request that is sent again carries only the items that failed.
	/// </summary>
	private sealed class ScriptedCluster(Answer[] script, int events) : IRequestInvoker
	{
		private readonly InMemoryRequestInvoker _tooMany = new([], statusCode: 429);
		private readonly InMemoryRequestInvoker _unavailable = new([], statusCode: 503);
		private readonly InMemoryRequestInvoker _badGateway = new([], statusCode: 502);
		private readonly InMemoryRequestInvoker _gatewayTimeout = new([], statusCode: 504);
		private readonly InMemoryRequestInvoker _serverError = new([], statusCode: 500);
		private readonly InMemoryRequestInvoker _ok = new(Items(events, 0, 201), statusCode: 200);
		private int _bulks;
		private int _stored;
		private int _left = events;

		public int Bulks => Volatile.Read(ref _bulks);

		public int Stored => Volatile.Read(ref _stored);

		public ResponseFactory ResponseFactory => _ok.ResponseFactory;

		private static byte[] Items(int count, int failMask, int status)
		{
			var items = Enumerable.Range(0, count).Select(i =>
				(failMask & (1 << i)) != 0
					? "{\"create\":{\"status\":" + status + ",\"error\":{\"type\":\"unavailable\",\"reason\":\"x\"}}}"
					: "{\"create\":{\"status\":201}}");
			return Encoding.UTF8.GetBytes($"{{\"errors\":{(failMask != 0 ? "true" : "false")},\"items\":[{string.Join(",", items)}]}}");
		}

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
			var answer = n < script.Length ? script[n] : new Answer(Kind.Ok, 0, 0);
			switch (answer.Kind)
			{
				case Kind.TooManyRequests: return _tooMany;
				case Kind.Unavailable: return _unavailable;
				case Kind.BadGateway: return _badGateway;
				case Kind.GatewayTimeout: return _gatewayTimeout;
				case Kind.ServerError: return _serverError;
				case Kind.Throws: throw new HttpRequestException("connection reset");
				case Kind.SomeItemsFailing:
					var failing = Enumerable.Range(0, _left).Count(i => (answer.Mask & (1 << i)) != 0);
					Interlocked.Add(ref _stored, _left - failing);
					var response = new InMemoryRequestInvoker(Items(_left, answer.Mask, answer.ItemStatus), statusCode: 200);
					_left = failing;
					return response;
				default:
					Interlocked.Add(ref _stored, _left);
					return new InMemoryRequestInvoker(Items(_left, 0, 201), statusCode: 200);
			}
		}

		public void Dispose() { }
	}
}
