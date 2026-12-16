// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text;
using BenchmarkDotNet.Attributes;
using Elastic.CommonSchema.Serilog;
using Serilog.Events;
using Serilog.Parsing;

namespace Elastic.CommonSchema.Benchmarks;

/// <summary>
/// What the Serilog formatter costs for one event: the conversion to a document, the serialization and the write to the
/// <see cref="TextWriter"/> of a sink (a reused <see cref="StringWriter"/> here, so the writer itself allocates nothing per event).
/// </summary>
[MemoryDiagnoser, ShortRunJob]
public class FormatterBenchmarks
{
	private readonly StringBuilder _output = new(16 * 1024);
	private StringWriter _writer = null!;
	private EcsTextFormatter _formatter = null!;
	private global::Serilog.Events.LogEvent _typical = null!;
	private global::Serilog.Events.LogEvent _withException = null!;
	private global::Serilog.Events.LogEvent _unicode = null!;
	private EcsDocument _document = null!;

	[GlobalSetup]
	public void Setup()
	{
		_writer = new StringWriter(_output);
		_formatter = new EcsTextFormatter();
		var template = new MessageTemplateParser().Parse("hello {Name} {Count}");
		LogEventProperty[] Properties(string name) =>
		[
			new("Name", new ScalarValue(name)),
			new("Count", new ScalarValue(42)),
			new("SourceContext", new ScalarValue("bench"))
		];
		_typical = new global::Serilog.Events.LogEvent(DateTimeOffset.UtcNow, LogEventLevel.Information, null, template, Properties("world"));
		_withException = new global::Serilog.Events.LogEvent(DateTimeOffset.UtcNow, LogEventLevel.Error, ThrowAndCatch(), template, Properties("world"));
		// non-ASCII text is written as it is, so it is more than one byte per character
		_unicode = new global::Serilog.Events.LogEvent(DateTimeOffset.UtcNow, LogEventLevel.Information, null, template, Properties("wörld ✓ 日本語 🎉"));
		_document = global::Elastic.CommonSchema.Serilog.LogEventConverter.ConvertToEcs(_typical, new EcsTextFormatterConfiguration());
	}

	private static Exception ThrowAndCatch()
	{
		try { throw new InvalidOperationException("boom"); }
		catch (Exception e) { return e; }
	}

	/// <summary> What a sink calls </summary>
	[Benchmark(Baseline = true)]
	public int Format()
	{
		_output.Clear();
		_formatter.Format(_typical, _writer);
		return _output.Length;
	}

	[Benchmark]
	public int FormatWithException()
	{
		_output.Clear();
		_formatter.Format(_withException, _writer);
		return _output.Length;
	}

	[Benchmark]
	public int FormatUnicode()
	{
		_output.Clear();
		_formatter.Format(_unicode, _writer);
		return _output.Length;
	}

	/// <summary> Only the serialization of a document that is there already: what the formatter does after the conversion </summary>
	[Benchmark]
	public int SerializeToString() => _document.Serialize().Length;
}
