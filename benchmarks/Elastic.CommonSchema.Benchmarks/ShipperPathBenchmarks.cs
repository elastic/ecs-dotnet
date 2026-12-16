// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Buffers;
using System.Text.Json;
using BenchmarkDotNet.Attributes;
using Elastic.CommonSchema.Serialization;
using Elastic.Extensions.Logging;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog.Events;
using Serilog.Parsing;
using LogEvent = Elastic.Extensions.Logging.LogEvent;
using Elastic.Extensions.Logging.Common;

namespace Elastic.CommonSchema.Benchmarks;

/// <summary>
/// What the calling thread pays for one log call: BenchmarkDotNet counts the allocations of the thread that runs the benchmark, so the
/// export side of the channel does not show up here.
/// </summary>
[MemoryDiagnoser, ShortRunJob]
public class LoggerCallBenchmarks
{
	private ElasticsearchLoggerProvider _provider = null!;
	private ILogger _logger = null!;
	private ILogger _scopedLogger = null!;
	private IDisposable _scope = null!;
	private readonly Exception _exception = new InvalidOperationException("boom");

	[GlobalSetup]
	public void Setup()
	{
		var transport = new DistributedTransport(new TransportConfigurationDescriptor(
			new SingleNodePool(new Uri("http://localhost:9200")),
			invoker: new InMemoryRequestInvoker([], statusCode: 200),
			productRegistration: ElasticsearchProductRegistration.Default));
		var options = new ElasticsearchLoggerOptions { Transport = transport };
		_provider = new ElasticsearchLoggerProvider(new Monitor(options), [new BigBuffer()]);
		var scopes = new LoggerExternalScopeProvider();
		_provider.SetScopeProvider(scopes);
		_logger = _provider.CreateLogger("bench");
		_scopedLogger = _provider.CreateLogger("bench-scoped");
		_scope = scopes.Push(new Dictionary<string, object> { ["RequestId"] = "abc", ["Tenant"] = "t1" });
	}

	[GlobalCleanup]
	public void Cleanup()
	{
		_scope.Dispose();
		_provider.Dispose();
	}

	[Benchmark(Baseline = true)]
	public void Message() => _logger.LogInformation("hello");

	private LogEvent _prebuilt = null!;

	/// <summary> Only the hand-over to the channel, which is Elastic.Ingest code </summary>
	[Benchmark]
	public bool ChannelTryWriteOnly() => _provider.GetChannel().TryWrite(_prebuilt ??= new LogEvent { Message = "x" });

	[Benchmark]
	public void MessageWithTwoArguments() => _logger.LogInformation("hello {Name} {Count}", "world", 42);

	[Benchmark]
	public void WithException() => _logger.LogError(_exception, "failed {Name}", "x");

	[Benchmark]
	public void WithTwoScopeValues() => _scopedLogger.LogInformation("hello {Name}", "world");

	private sealed class Monitor(ElasticsearchLoggerOptions value) : IOptionsMonitor<ElasticsearchLoggerOptions>
	{
		public ElasticsearchLoggerOptions CurrentValue => value;
		public ElasticsearchLoggerOptions Get(string? name) => value;
		public IDisposable? OnChange(Action<ElasticsearchLoggerOptions, string?> listener) => null;
	}

	private sealed class BigBuffer : IChannelSetup
	{
		public void ConfigureChannel(IngestChannelOptionsBase<LogEvent> channelOptions)
		{
			channelOptions.BufferOptions.InboundBufferMaxSize = 10_000_000;
			channelOptions.BufferOptions.OutboundBufferMaxSize = 1_000;
			channelOptions.BufferOptions.OutboundBufferMaxLifetime = TimeSpan.FromMilliseconds(200);
		}
	}
}

/// <summary> Writing one log event into the buffer of a bulk request </summary>
[MemoryDiagnoser, ShortRunJob]
public class WriteToBufferBenchmarks
{
	private LogEvent _event = null!;
	private readonly ArrayBufferWriter<byte> _buffer = new(64 * 1024);

	[GlobalSetup]
	public void Setup()
	{
		_event = EcsDocument.CreateNewWithDefaults<LogEvent>(DateTimeOffset.UtcNow, new InvalidOperationException("boom"));
		_event.Message = "hello world";
		_event.Log = new Log { Level = "information", Logger = "bench" };
		_event.Labels = new Labels { ["Name"] = "world", ["Count"] = "42" };
	}

	/// <summary> How the provider writes it today </summary>
	[Benchmark(Baseline = true)]
	public int SerializeToBytesAndCopy()
	{
		_buffer.ResetWrittenCount();
		var serialized = _event.SerializeToUtf8Bytes();
		var span = _buffer.GetSpan(serialized.Length);
		serialized.AsSpan().CopyTo(span);
		_buffer.Advance(serialized.Length);
		return _buffer.WrittenCount;
	}

	[Benchmark]
	public int SerializeIntoTheBuffer()
	{
		_buffer.ResetWrittenCount();
		_event.Serialize(_buffer);
		return _buffer.WrittenCount;
	}
}

/// <summary> Turning a Serilog event into an ECS document </summary>
[MemoryDiagnoser, ShortRunJob]
public class SerilogConvertBenchmarks
{
	private global::Serilog.Events.LogEvent _event = null!;
	private readonly Serilog.EcsTextFormatterConfiguration _configuration = new();

	[GlobalSetup]
	public void Setup()
	{
		var template = new MessageTemplateParser().Parse("hello {Name} {Count}");
		_event = new global::Serilog.Events.LogEvent(DateTimeOffset.UtcNow, LogEventLevel.Information, null, template,
		[
			new LogEventProperty("Name", new ScalarValue("world")),
			new LogEventProperty("Count", new ScalarValue(42)),
			new LogEventProperty("SourceContext", new ScalarValue("bench"))
		]);
	}

	[Benchmark]
	public EcsDocument Convert() => global::Elastic.CommonSchema.Serilog.LogEventConverter.ConvertToEcs(_event, _configuration);
}

/// <summary> Where the allocations of creating a document go </summary>
[MemoryDiagnoser, ShortRunJob]
public class CreateDocumentBenchmarks
{
	private readonly ElasticsearchLoggerOptions _options = new();
	private readonly ElasticsearchLoggerOptions _bare = new() { IncludeHost = false, IncludeProcess = false, IncludeUser = false, IncludeActivityData = false };

	[Benchmark(Baseline = true)]
	public LogEvent NewDocument() => new();

	[Benchmark]
	public LogEvent WithDefaultsNothingIncluded() => EcsDocument.CreateNewWithDefaults<LogEvent>(DateTimeOffset.UtcNow, null, _bare);

	[Benchmark]
	public LogEvent WithDefaults() => EcsDocument.CreateNewWithDefaults<LogEvent>(DateTimeOffset.UtcNow, null, _options);

	[Benchmark]
	public (Log, Event) LogAndEvent() => (new Log { Level = "information", Logger = "x" }, new Event { Action = "a", Code = 7.ToString(), Severity = 6 });
}

/// <summary> The state and scope enrichment of a log call </summary>
[MemoryDiagnoser, ShortRunJob]
public class EnrichBenchmarks
{
	private readonly ElasticsearchLoggerOptions _options = new();
	private object _state2 = null!;
	private object _state0 = null!;
	private readonly LoggerExternalScopeProvider _scopes = new();
	private IDisposable _scope = null!;

	[GlobalSetup]
	public void Setup()
	{
		var capture = new Capture();
		capture.LogInformation("hello {Name} {Count}", "world", 42);
		_state2 = capture.State!;
		capture.LogInformation("hello");
		_state0 = capture.State!;
		_scope = _scopes.Push(new Dictionary<string, object> { ["RequestId"] = "abc", ["Tenant"] = "t1" });
	}

	[GlobalCleanup]
	public void Cleanup() => _scope.Dispose();

	[Benchmark(Baseline = true)]
	public LogEvent NothingToAdd() => new();

	[Benchmark]
	public LogEvent StateWithoutArguments()
	{
		var e = new LogEvent();
		e.AddStateValues(_state0, _options);
		return e;
	}

	[Benchmark]
	public LogEvent StateWithTwoArguments()
	{
		var e = new LogEvent();
		e.AddStateValues(_state2, _options);
		return e;
	}

	[Benchmark]
	public LogEvent TwoScopeValues()
	{
		var e = new LogEvent();
		e.AddScopeValues(_scopes, _options);
		return e;
	}

	private readonly List<KeyValuePair<string, object>> _stateWithEnumerable = [new("Ids", new[] { 1, 2, 3 }), new("Name", "n")];
	private readonly LoggerExternalScopeProvider _dictionaryScopes = new();
	private IDisposable _dictionaryScope = null!;

	/// <summary> A list in the state is written as a string, with a builder (#506) </summary>
	[Benchmark]
	public LogEvent EnumerableValueInState()
	{
		var e = new LogEvent();
		e.AddStateValues(_stateWithEnumerable, _options);
		return e;
	}

	/// <summary> A dictionary as a scope, as <c>BeginScope(new Dictionary&lt;string, object&gt;())</c> is, with a list in it </summary>
	[Benchmark]
	public LogEvent DictionaryScopeWithAList()
	{
		_dictionaryScope ??= _dictionaryScopes.Push(new Dictionary<string, object> { ["Tags"] = new[] { "a", "b" }, ["Tenant"] = "t1" });
		var e = new LogEvent();
		e.AddScopeValues(_dictionaryScopes, _options);
		return e;
	}

	[Benchmark]
	public string EventIdCode() => new EventId(7).Id.ToString();

	private sealed class Capture : ILogger
	{
		public object? State { get; private set; }
		public IDisposable BeginScope<TState>(TState state) where TState : notnull => throw new NotSupportedException();
		public bool IsEnabled(LogLevel logLevel) => true;
		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => State = state;
	}
}
