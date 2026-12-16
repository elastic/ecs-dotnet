// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using BenchmarkDotNet.Attributes;
using Elastic.Channels;
using Elastic.Extensions.Logging;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using LogEvent = Elastic.Extensions.Logging.LogEvent;

namespace Elastic.CommonSchema.Benchmarks;

/// <summary>
/// What the calling thread pays for one log call, by the way the call is written: the extension methods, <c>LoggerMessage.Define</c> and the
/// <c>[LoggerMessage]</c> source generator (https://learn.microsoft.com/dotnet/core/extensions/logging/high-performance-logging), through a
/// <see cref="ILoggerFactory"/> and the Elastic provider. The channel drains while the benchmark runs, so the retained events do not weigh on the garbage collector;
/// BenchmarkDotNet counts the allocations of the calling thread only, which is the number to read.
/// </summary>
[MemoryDiagnoser, ShortRunJob]
public partial class HighPerformanceLoggingBenchmarks
{
	private ElasticsearchLoggerProvider _provider = null!;
	private ILoggerFactory _factory = null!;
	private ILogger _logger = null!;
	private ILogger _warningOnly = null!;
	private readonly Exception _exception = new InvalidOperationException("boom");
	private static readonly Action<ILogger, string, int, Exception?> Defined =
		LoggerMessage.Define<string, int>(LogLevel.Information, new EventId(5, "Defined"), "Hello {Name} {Count}");
	private static readonly Func<ILogger, int, IDisposable?> DefinedScope = LoggerMessage.DefineScope<int>("Scope {ScopeId}");

	[LoggerMessage(EventId = 77, EventName = "Generated", Level = LogLevel.Information, Message = "Hello {Name} {Count}")]
	private static partial void Generated(ILogger logger, string name, int count);

	[LoggerMessage(EventId = 78, Level = LogLevel.Information, Message = "Hello")]
	private static partial void GeneratedNoArguments(ILogger logger);

	[LoggerMessage(EventId = 79, Level = LogLevel.Error, Message = "Failed {Name}")]
	private static partial void GeneratedWithException(ILogger logger, Exception exception, string name);

	[GlobalSetup]
	public void Setup()
	{
		var transport = new DistributedTransport(new TransportConfigurationDescriptor(
			new SingleNodePool(new Uri("http://localhost:9200")),
			invoker: new InMemoryRequestInvoker([], statusCode: 200),
			productRegistration: ElasticsearchProductRegistration.Default));
		var options = new ElasticsearchLoggerOptions { Transport = transport };
		_provider = new ElasticsearchLoggerProvider(new Monitor(options), [new Draining()]);
		_factory = LoggerFactory.Create(b => b.SetMinimumLevel(LogLevel.Information).AddProvider(_provider));
		_logger = _factory.CreateLogger("bench");
		_warningOnly = LoggerFactory.Create(b => b.SetMinimumLevel(LogLevel.Warning).AddProvider(_provider)).CreateLogger("bench-warning");
	}

	[GlobalCleanup]
	public void Cleanup()
	{
		_factory.Dispose();
		_provider.Dispose();
	}

	[Benchmark(Baseline = true)]
	public void ExtensionMethodWithTwoArguments() => _logger.LogInformation("Hello {Name} {Count}", "world", 42);

	[Benchmark]
	public void LoggerMessageDefine() => Defined(_logger, "world", 42, null);

	[Benchmark]
	public void LoggerMessageGenerated() => Generated(_logger, "world", 42);

	[Benchmark]
	public void LoggerMessageGeneratedNoArguments() => GeneratedNoArguments(_logger);

	[Benchmark]
	public void LoggerMessageGeneratedWithException() => GeneratedWithException(_logger, _exception, "x");

	/// <summary> The level is below what the factory passes on: the framework stops it before the provider </summary>
	[Benchmark]
	public void ADisabledLevel() => _warningOnly.LogInformation("Hello {Name} {Count}", "world", 42);

	[Benchmark]
	public void ScopeWithTemplate()
	{
		using (_logger.BeginScope("Scope {ScopeId}", 5))
			GeneratedNoArguments(_logger);
	}

	[Benchmark]
	public void ScopeDefined()
	{
		using (DefinedScope(_logger, 5))
			GeneratedNoArguments(_logger);
	}

	private static readonly Dictionary<string, object> ScopeState = new() { ["Tenant"] = "t1", ["Region"] = "eu" };

	[Benchmark]
	public void ScopeWithDictionary()
	{
		using (_logger.BeginScope(ScopeState))
			GeneratedNoArguments(_logger);
	}

	private sealed class Monitor(ElasticsearchLoggerOptions value) : IOptionsMonitor<ElasticsearchLoggerOptions>
	{
		public ElasticsearchLoggerOptions CurrentValue => value;
		public ElasticsearchLoggerOptions Get(string? name) => value;
		public IDisposable? OnChange(Action<ElasticsearchLoggerOptions, string?> listener) => null;
	}

	private sealed class Draining : IChannelSetup
	{
		public void ConfigureChannel(IngestChannelOptionsBase<LogEvent> channelOptions)
		{
			channelOptions.BufferOptions.InboundBufferMaxSize = 1_000_000;
			channelOptions.BufferOptions.OutboundBufferMaxSize = 500;
			channelOptions.BufferOptions.OutboundBufferMaxLifetime = TimeSpan.FromMilliseconds(20);
		}
	}
}
