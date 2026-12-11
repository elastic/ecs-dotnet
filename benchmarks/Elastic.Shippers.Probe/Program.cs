// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

// Measures what the Elastic.Extensions.Logging provider costs the thread that logs, and what it ships, against a fake bulk endpoint
// that takes 20 ms to answer (or a local HttpListener with `http`).
//
//   dotnet run --project benchmarks/Elastic.Shippers.Probe -c Release -- [all|latency|throughput|multi|blocking|hang|http|serilog]
//
// latency/multi  per-call cost of ILogger.Log at a paced rate: median, p99, p99.9, max, and the allocation per call
// throughput     events exported per second for 1 to 8 writers and different export concurrency
// blocking       what the constructor, a reload and a dispose cost the calling thread
// hang           the same against an endpoint that never answers
// http           latency through the real HttpRequestInvoker
// serilog        the same latency measurement for the Serilog sink
//
// Numbers depend on the machine; compare runs on one machine, before and after a change.
using System.Diagnostics;
using Elastic.Channels;
using Elastic.Extensions.Logging;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using Microsoft.Extensions.Logging;
using Serilog;
using Elastic.Serilog.Sinks;
using Microsoft.Extensions.Options;
using LogEvent = Elastic.Extensions.Logging.LogEvent;

// A bulk endpoint that takes `delayMs` to answer, reads the body like a real connection would, and counts what it saw.
sealed class FakeBulk : IRequestInvoker
{
	private readonly InMemoryRequestInvoker _inner = new(System.Text.Encoding.UTF8.GetBytes("{\"took\":1,\"errors\":false,\"items\":[]}"), 200, null, "application/json");
	private readonly int _delayMs;
	public ITransportConfiguration? Config;
	public long Requests, Bytes;
	public FakeBulk(int delayMs) => _delayMs = delayMs;
	public ResponseFactory ResponseFactory => _inner.ResponseFactory;
	public async Task<TResponse> RequestAsync<TResponse>(Endpoint endpoint, BoundConfiguration bc, PostData? postData, CancellationToken ct) where TResponse : TransportResponse, new()
	{
		Interlocked.Increment(ref Requests);
		if (postData != null && Config != null)
		{
			var counting = new CountingStream();
			await postData.WriteAsync(counting, Config, bc.DisableDirectStreaming, ct).ConfigureAwait(false);
			Interlocked.Add(ref Bytes, counting.Length);
		}
		if (_delayMs > 0) await Task.Delay(_delayMs, ct).ConfigureAwait(false);
		return await _inner.RequestAsync<TResponse>(endpoint, bc, null, ct).ConfigureAwait(false);
	}
	public TResponse Request<TResponse>(Endpoint endpoint, BoundConfiguration bc, PostData? postData) where TResponse : TransportResponse, new()
	{
		Interlocked.Increment(ref Requests);
		if (postData != null && Config != null)
		{
			var counting = new CountingStream();
			postData.Write(counting, Config, bc.DisableDirectStreaming);
			Interlocked.Add(ref Bytes, counting.Length);
		}
		if (_delayMs > 0) Thread.Sleep(_delayMs);
		return _inner.Request<TResponse>(endpoint, bc, null);
	}
	public void Dispose() { }
	sealed class CountingStream : Stream
	{
		long _len;
		public override bool CanRead => false; public override bool CanSeek => false; public override bool CanWrite => true;
		public override long Length => _len; public override long Position { get => _len; set { } }
		public override void Flush() { }
		public override int Read(byte[] b, int o, int c) => 0; public override long Seek(long o, SeekOrigin s) => 0; public override void SetLength(long v) { }
		public override void Write(byte[] b, int o, int c) => _len += c;
		public override void Write(ReadOnlySpan<byte> b) => _len += b.Length;
		public override Task WriteAsync(byte[] b, int o, int c, CancellationToken t) { _len += c; return Task.CompletedTask; }
		public override ValueTask WriteAsync(ReadOnlyMemory<byte> b, CancellationToken t = default) { _len += b.Length; return default; }
	}
}

sealed class Setup(int concurrency, Action<IngestChannelOptionsBase<LogEvent>>? more = null) : IChannelSetup
{
	public long Exported;
	public void ConfigureChannel(IngestChannelOptionsBase<LogEvent> o)
	{
		o.BufferOptions.ExportMaxConcurrency = concurrency;
		o.ExportItemsAttemptCallback = (_, count) => Interlocked.Add(ref Exported, count);
		more?.Invoke(o);
	}
}

sealed class Monitor(ElasticsearchLoggerOptions v) : IOptionsMonitor<ElasticsearchLoggerOptions>
{
	public Action<ElasticsearchLoggerOptions, string?>? Listener;
	public ElasticsearchLoggerOptions CurrentValue => v;
	public ElasticsearchLoggerOptions Get(string? name) => v;
	public IDisposable? OnChange(Action<ElasticsearchLoggerOptions, string?> l) { Listener = l; return null; }
}

static class P
{
	public static bool UseHttp;
	static System.Net.HttpListener? _listener;
	public static long HttpRequests;

	static void StartHttp(int delayMs)
	{
		_listener = new System.Net.HttpListener();
		_listener.Prefixes.Add("http://localhost:19200/");
		_listener.Start();
		var body = System.Text.Encoding.UTF8.GetBytes("{\"took\":1,\"errors\":false,\"items\":[]}");
		_ = Task.Run(async () =>
		{
			while (_listener.IsListening)
			{
				var ctx = await _listener.GetContextAsync();
				_ = Task.Run(async () =>
				{
					Interlocked.Increment(ref HttpRequests);
					using var ms = new MemoryStream(); await ctx.Request.InputStream.CopyToAsync(ms);
					if (delayMs > 0) await Task.Delay(delayMs);
					ctx.Response.ContentType = "application/json"; ctx.Response.Headers.Add("X-Elastic-Product", "Elasticsearch");
					ctx.Response.OutputStream.Write(body); ctx.Response.Close();
				});
			}
		});
	}

	static (ElasticsearchLoggerProvider provider, FakeBulk bulk, Setup setup, Monitor monitor, ElasticsearchLoggerOptions options) Make(int delayMs, int concurrency, BootstrapMethod bootstrap = BootstrapMethod.None, Action<IngestChannelOptionsBase<LogEvent>>? more = null)
	{
		var bulk = new FakeBulk(delayMs);
		var cfg = UseHttp
			? new TransportConfigurationDescriptor(new SingleNodePool(new Uri("http://localhost:19200")), productRegistration: ElasticsearchProductRegistration.Default)
			: new TransportConfigurationDescriptor(new SingleNodePool(new Uri("http://localhost:9200")), invoker: bulk, productRegistration: ElasticsearchProductRegistration.Default);
		bulk.Config = cfg;
		var options = new ElasticsearchLoggerOptions { Transport = new DistributedTransport(cfg), BootstrapMethod = bootstrap };
		var setup = new Setup(concurrency, more);
		var monitor = new Monitor(options);
		var sw = Stopwatch.StartNew();
		var provider = new ElasticsearchLoggerProvider(monitor, [setup]);
		Console.WriteLine($"  provider constructed in {sw.Elapsed.TotalMilliseconds:F1} ms");
		return (provider, bulk, setup, monitor, options);
	}

	static string Pct(long[] ticks, int n, double p) { var s = new long[n]; Array.Copy(ticks, s, n); Array.Sort(s); var v = s[Math.Min(n - 1, (int)(n * p))]; return $"{v * 1e6 / Stopwatch.Frequency,9:F1}"; }

	static void Latency(string label, int rate, int seconds, int delayMs, int concurrency)
	{
		Console.WriteLine($"[latency] {label}: target {rate:N0}/s for {seconds}s, bulk latency {delayMs} ms, concurrency {concurrency}");
		var (provider, bulk, setup, _, _) = Make(delayMs, concurrency);
		var logger = provider.CreateLogger("probe");
		var total = rate * seconds;
		var ticks = new long[total];
		var gcBefore = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
		var cpuBefore = Process.GetCurrentProcess().TotalProcessorTime;
		var allocBefore = GC.GetTotalAllocatedBytes(); var pauseBefore = GC.GetTotalPauseDuration();
		var start = Stopwatch.GetTimestamp();
		var interval = Stopwatch.Frequency / (double)rate;
		for (var i = 0; i < total; i++)
		{
			var due = start + (long)(i * interval);
			while (Stopwatch.GetTimestamp() < due) Thread.SpinWait(20);
			var t0 = Stopwatch.GetTimestamp();
			logger.LogInformation("event {Id}", i);
			ticks[i] = Stopwatch.GetTimestamp() - t0;
		}
		var wall = (Stopwatch.GetTimestamp() - start) / (double)Stopwatch.Frequency;
		var cpu = (Process.GetCurrentProcess().TotalProcessorTime - cpuBefore).TotalSeconds;
		var alloc = GC.GetTotalAllocatedBytes() - allocBefore; var pause = GC.GetTotalPauseDuration() - pauseBefore;
		Console.WriteLine($"  allocated {alloc / 1024.0 / 1024 / wall:F0} MiB/s whole process = {alloc / (double)total / 1024:F1} KiB per event; GC paused the process {pause.TotalMilliseconds:F0} ms ({pause.TotalSeconds / wall * 100:F1}% of wall)");
		Thread.Sleep(1500);
		Console.WriteLine($"  call latency us: p50 {Pct(ticks, total, .5)}  p90 {Pct(ticks, total, .9)}  p99 {Pct(ticks, total, .99)}  p99.9 {Pct(ticks, total, .999)}  max {Pct(ticks, total, 1.0)}");
		Console.WriteLine($"  wall {wall:F2}s, process cpu {cpu:F2}s ({cpu / wall * 100:F0}% of one core), gc gen0/1/2 {GC.CollectionCount(0) - gcBefore.Item1}/{GC.CollectionCount(1) - gcBefore.Item2}/{GC.CollectionCount(2) - gcBefore.Item3}");
		Console.WriteLine($"  exported {Interlocked.Read(ref setup.Exported):N0}/{total:N0}, bulk requests {bulk.Requests:N0}, bytes {bulk.Bytes / 1024.0 / 1024:F1} MiB, threadpool threads {ThreadPool.ThreadCount}");
		var sw = Stopwatch.StartNew(); provider.Dispose(); Console.WriteLine($"  Dispose took {sw.Elapsed.TotalMilliseconds:F0} ms");
	}

	static void LatencyMulti(string label, int writers, int ratePerWriter, int seconds, int delayMs, int concurrency)
	{
		Console.WriteLine($"[latency-multi] {label}: {writers} writers x {ratePerWriter:N0}/s = {writers * ratePerWriter:N0}/s for {seconds}s, bulk latency {delayMs} ms, concurrency {concurrency}");
		var (provider, bulk, setup, _, _) = Make(delayMs, concurrency);
		var logger = provider.CreateLogger("probe");
		var total = ratePerWriter * seconds;
		var all = new long[writers][];
		var threads = Enumerable.Range(0, writers).Select(w => new Thread(() =>
		{
			var ticks = new long[total]; all[w] = ticks;
			var start = Stopwatch.GetTimestamp(); var interval = Stopwatch.Frequency / (double)ratePerWriter;
			for (var i = 0; i < total; i++)
			{
				var due = start + (long)(i * interval);
				while (Stopwatch.GetTimestamp() < due) Thread.SpinWait(20);
				var t0 = Stopwatch.GetTimestamp();
				logger.LogInformation("event {Id}", i);
				ticks[i] = Stopwatch.GetTimestamp() - t0;
			}
		}) { IsBackground = true }).ToArray();
		var cpuBefore = Process.GetCurrentProcess().TotalProcessorTime; var sw = Stopwatch.StartNew();
		var contBefore = System.Threading.Monitor.LockContentionCount; var itemsBefore = ThreadPool.CompletedWorkItemCount;
		var maxThreads = 0; var maxPending = 0L; var sampling = true;
		var sampler = new Thread(() => { while (Volatile.Read(ref sampling)) { maxThreads = Math.Max(maxThreads, ThreadPool.ThreadCount); maxPending = Math.Max(maxPending, ThreadPool.PendingWorkItemCount); Thread.Sleep(5); } }) { IsBackground = true };
		sampler.Start();
		foreach (var t in threads) t.Start(); foreach (var t in threads) t.Join();
		Volatile.Write(ref sampling, false);
		Console.WriteLine($"  lock contentions {System.Threading.Monitor.LockContentionCount - contBefore:N0}, thread pool work items {ThreadPool.CompletedWorkItemCount - itemsBefore:N0} ({(ThreadPool.CompletedWorkItemCount - itemsBefore) / (double)(writers * total) * 1000:F1} per 1,000 events), max pool threads {maxThreads}, max pending {maxPending}");
		var cpu = (Process.GetCurrentProcess().TotalProcessorTime - cpuBefore).TotalSeconds; var wall = sw.Elapsed.TotalSeconds;
		var merged = all.SelectMany(a => a).ToArray(); Array.Sort(merged);
		string P(double p) => $"{merged[Math.Min(merged.Length - 1, (int)(merged.Length * p))] * 1e6 / Stopwatch.Frequency,9:F1}";
		Console.WriteLine($"  call latency us: p50 {P(.5)}  p99 {P(.99)}  p99.9 {P(.999)}  p99.99 {P(.9999)}  max {P(1.0)}");
		// where do the slow calls (>100 us) of writer 0 fall: spacing in calls between them
		var slow = Enumerable.Range(0, total).Where(i => all[0][i] > Stopwatch.Frequency / 10_000).ToArray();
		var gaps = slow.Zip(slow.Skip(1), (a, b) => b - a).OrderBy(g => g).ToArray();
		Console.WriteLine($"  writer 0: {slow.Length:N0} calls over 100 us of {total:N0}; median gap between them {(gaps.Length > 0 ? gaps[gaps.Length / 2] : 0)} calls");
		var slowTotal = slow.Sum(i => all[0][i]) / (double)Stopwatch.Frequency; var fast = all[0].Where(t => t <= Stopwatch.Frequency / 10_000).Sum() / (double)Stopwatch.Frequency;
		Console.WriteLine($"  writer 0 time inside log calls: {fast * 1000:F0} ms in the {total - slow.Length:N0} fast calls, {slowTotal * 1000:F0} ms in the {slow.Length} slow ones ({slowTotal / (slowTotal + fast) * 100:F0}% of all time spent in log calls); wall {wall:F1}s");
		Console.WriteLine($"  writer 0 slow call indices (first 14): {string.Join(" ", slow.Take(14))}");
		Console.WriteLine($"  writer 0 slow call durations us (first 14): {string.Join(" ", slow.Take(14).Select(i => (all[0][i] * 1e6 / Stopwatch.Frequency).ToString("F0")))}");
		Console.WriteLine($"  cpu {cpu:F1}s / {wall:F1}s wall = {cpu / wall:F2} cores (writers spin to pace, so this counts them)");
		Thread.Sleep(1500); Console.WriteLine($"  exported {setup.Exported:N0}/{writers * total:N0}");
		provider.Dispose();
	}

	static void SerilogLatency(int rate, int seconds)
	{
		Console.WriteLine($"[serilog] Serilog sink, {rate:N0}/s for {seconds}s, bulk latency 20 ms");
		var bulk = new FakeBulk(20);
		var cfg = new TransportConfigurationDescriptor(new SingleNodePool(new Uri("http://localhost:9200")), invoker: bulk, productRegistration: ElasticsearchProductRegistration.Default);
		bulk.Config = cfg;
		var opts = new Elastic.Serilog.Sinks.ElasticsearchSinkOptions(new DistributedTransport(cfg));
		var logger = new Serilog.LoggerConfiguration().WriteTo.Elasticsearch(opts).CreateLogger();
		var total = rate * seconds; var ticks = new long[total];
		var start = Stopwatch.GetTimestamp(); var interval = Stopwatch.Frequency / (double)rate;
		for (var i = 0; i < total; i++)
		{
			var due = start + (long)(i * interval);
			while (Stopwatch.GetTimestamp() < due) Thread.SpinWait(20);
			var t0 = Stopwatch.GetTimestamp();
			logger.Information("event {Id}", i);
			ticks[i] = Stopwatch.GetTimestamp() - t0;
		}
		var sorted = (long[])ticks.Clone(); Array.Sort(sorted);
		string Q(double p) => $"{sorted[Math.Min(total - 1, (int)(total * p))] * 1e6 / Stopwatch.Frequency,9:F1}";
		var slow = Enumerable.Range(0, total).Where(i => ticks[i] > Stopwatch.Frequency / 10_000).ToArray();
		Console.WriteLine($"  call latency us: p50 {Q(.5)}  p99 {Q(.99)}  p99.9 {Q(.999)}  p99.99 {Q(.9999)}  max {Q(1.0)}");
		Console.WriteLine($"  slow call indices (first 12): {string.Join(" ", slow.Take(12))}");
		Thread.Sleep(1500); logger.Dispose();
	}

	static void Hang()
	{
		Console.WriteLine("[hang] endpoint that answers after 60 s (cancellable), 2,000 pending events");
		var h = Make(60_000, 4); var l = h.provider.CreateLogger("p");
		for (var i = 0; i < 2000; i++) l.LogInformation("e {I}", i);
		Thread.Sleep(200);
		var sw = Stopwatch.StartNew(); h.provider.Dispose(); Console.WriteLine($"  Dispose blocked the calling thread for {sw.Elapsed.TotalMilliseconds:F0} ms; exported {h.setup.Exported:N0}/2,000");
		Console.WriteLine("[hang] same endpoint, options reload");
		var r = Make(60_000, 4); var rl = r.provider.CreateLogger("p");
		for (var i = 0; i < 2000; i++) rl.LogInformation("e {I}", i);
		Thread.Sleep(200);
		sw.Restart(); r.monitor.Listener!(r.options, null); Console.WriteLine($"  reload callback blocked for {sw.Elapsed.TotalMilliseconds:F0} ms");
		Console.WriteLine("[hang] bootstrap Silent against an endpoint that answers after 5 s");
		var b = Make(5_000, 4, BootstrapMethod.Silent);
	}

	static void Throughput(string label, int writers, int concurrency, int seconds, int delayMs)
	{
		Console.WriteLine($"[throughput] {label}: {writers} writer thread(s), concurrency {concurrency}, bulk latency {delayMs} ms, {seconds}s flat out");
		var (provider, bulk, setup, _, _) = Make(delayMs, concurrency);
		var logger = provider.CreateLogger("probe");
		long calls = 0; var stop = false;
		var threads = Enumerable.Range(0, writers).Select(_ => new Thread(() =>
		{
			long n = 0;
			while (!Volatile.Read(ref stop)) { logger.LogInformation("event {Id}", n); n++; }
			Interlocked.Add(ref calls, n);
		}) { IsBackground = true }).ToArray();
		var cpuBefore = Process.GetCurrentProcess().TotalProcessorTime;
		var sw = Stopwatch.StartNew();
		foreach (var t in threads) t.Start();
		Thread.Sleep(seconds * 1000);
		Volatile.Write(ref stop, true);
		foreach (var t in threads) t.Join();
		var wall = sw.Elapsed.TotalSeconds;
		var cpu = (Process.GetCurrentProcess().TotalProcessorTime - cpuBefore).TotalSeconds;
		var exportedAtStop = Interlocked.Read(ref setup.Exported);
		Thread.Sleep(3000);
		var drops = provider.DiagnosticsListener?.ToString() ?? "";
		Console.WriteLine($"  log calls {calls:N0} = {calls / wall:N0}/s ({calls / wall / writers:N0}/s per writer); exported while running {exportedAtStop:N0} = {exportedAtStop / wall:N0}/s; exported after 3s drain {Interlocked.Read(ref setup.Exported):N0}");
		Console.WriteLine($"  process cpu {cpu:F1}s over {wall:F1}s wall = {cpu / wall:F2} cores busy of {Environment.ProcessorCount}, bulk requests {bulk.Requests:N0}, {bulk.Bytes / 1024.0 / 1024:F0} MiB serialized");
		foreach (var line in drops.Split('\n').Where(l => l.Contains("Failure", StringComparison.OrdinalIgnoreCase) || l.Contains("Publish", StringComparison.OrdinalIgnoreCase))) Console.WriteLine("    " + line.Trim());
		var sw2 = Stopwatch.StartNew(); provider.Dispose(); Console.WriteLine($"  Dispose took {sw2.Elapsed.TotalMilliseconds:F0} ms");
	}

	static void Blocking()
	{
		Console.WriteLine("[blocking] constructor and Dispose, slow bulk endpoint (200 ms per request)");
		Console.WriteLine(" idle provider:");
		var a = Make(200, 4); var sw = Stopwatch.StartNew(); a.provider.Dispose(); Console.WriteLine($"  Dispose took {sw.Elapsed.TotalMilliseconds:F0} ms");

		Console.WriteLine(" provider with 5,000 pending events:");
		var b = Make(200, 4); var l = b.provider.CreateLogger("p");
		for (var i = 0; i < 5000; i++) l.LogInformation("e {I}", i);
		sw.Restart(); b.provider.Dispose(); Console.WriteLine($"  Dispose took {sw.Elapsed.TotalMilliseconds:F0} ms, exported {b.setup.Exported:N0}/5,000");

		Console.WriteLine(" options reload with the same slow endpoint (the change callback disposes the old channel):");
		var c = Make(200, 4); var cl = c.provider.CreateLogger("p");
		for (var i = 0; i < 5000; i++) cl.LogInformation("e {I}", i);
		sw.Restart(); c.monitor.Listener!(c.options, null); Console.WriteLine($"  reload callback returned after {sw.Elapsed.TotalMilliseconds:F0} ms");
		c.provider.Dispose();

		Console.WriteLine(" bootstrap with BootstrapMethod.Silent:");
		var d = Make(200, 4, BootstrapMethod.Silent);
		Console.WriteLine($"  bulk endpoint saw {d.bulk.Requests} requests during construction");
		d.provider.Dispose();
	}

	public static void Main(string[] args)
	{
		var what = args.Length > 0 ? args[0] : "all";
		Console.WriteLine($"cores {Environment.ProcessorCount}, {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}, server GC {System.Runtime.GCSettings.IsServerGC}");
		if (what == "http")
		{
			UseHttp = true; StartHttp(20);
			LatencyMulti("real HttpRequestInvoker, 1 writer", 1, 50_000, 4, 20, 4);
			LatencyMulti("real HttpRequestInvoker, 4 writers", 4, 25_000, 4, 20, 4);
			Console.WriteLine($"  http requests served {HttpRequests:N0}");
			return;
		}
		if (what is "latency" or "all")
		{
			Latency("light", 5_000, 4, 20, 4);
			Latency("moderate", 50_000, 4, 20, 4);
			Latency("heavy", 200_000, 4, 20, 4);
		}
		if (what is "throughput" or "all")
		{
			Throughput("one writer", 1, 4, 6, 20);
			Throughput("one writer, concurrency 1", 1, 1, 6, 20);
			Throughput("four writers", 4, 4, 6, 20);
			Throughput("eight writers, concurrency 8", 8, 8, 6, 20);
		}
		if (what is "blocking" or "all") Blocking();
		if (what is "multi" or "all")
		{
			LatencyMulti("1 writer", 1, 50_000, 4, 20, 4);
			LatencyMulti("4 writers", 4, 25_000, 4, 20, 4);
			LatencyMulti("16 writers", 16, 6_000, 4, 20, 4);
		}
		if (what is "hang" or "all") Hang();
		if (what == "serilog") SerilogLatency(50_000, 4);
	}
}
