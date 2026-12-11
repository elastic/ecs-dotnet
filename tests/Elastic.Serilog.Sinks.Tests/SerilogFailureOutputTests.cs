// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using Elastic.Channels;
using Elastic.Channels.Diagnostics;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using AwesomeAssertions;
using Serilog;
using Serilog.Sinks.InMemory;
using TUnit.Core;
using DataStreamName = Elastic.Ingest.Elasticsearch.DataStreams.DataStreamName;

namespace Elastic.Serilog.Sinks.Tests
{
	public class SerilogFailureOutputTests
	{
		private readonly CountdownEvent _waitHandle;
		private IChannelDiagnosticsListener? _listener;
		private ElasticsearchSinkOptions SinkOptions { get; }

		[After(Test)]
		public void DisposeWaitHandle() => _waitHandle.Dispose();

		public SerilogFailureOutputTests()
		{
			_waitHandle = new CountdownEvent(1);
			// every request fails, whatever answers on localhost:9200
			var failing = new TransportConfigurationDescriptor(
				new SingleNodePool(new Uri("http://localhost:9200")),
				invoker: new InMemoryRequestInvoker([], statusCode: 503),
				productRegistration: ElasticsearchProductRegistration.Default
			);
			SinkOptions = new ElasticsearchSinkOptions(new DistributedTransport(failing))
			{
				DataStream = new DataStreamName("logs", "serilog", "tests"),
				ConfigureChannel = c =>
				{
					c.BufferOptions = new BufferOptions
					{
						ExportMaxRetries = 0,
						WaitHandle = _waitHandle,
						OutboundBufferMaxSize = 1
					};
				},
				ChannelDiagnosticsCallback = (l) => _listener = l
			};
		}

		[Test] public void AssertLogs()
		{
			var loggerConfig = new LoggerConfiguration()
				.MinimumLevel.Information()
				.WriteTo.FallbackChain(
					fc => fc.Elasticsearch(SinkOptions),
					fc => fc.InMemory()
				);

			using var logger = loggerConfig.CreateLogger();
			logger.Information("Hello world");

			if (!_waitHandle.WaitHandle.WaitOne(TimeSpan.FromSeconds(10)))
				throw new Exception($"No flush occurred in 10 seconds: {_listener}", _listener?.ObservedException);

			var messages = InMemorySink.Instance.LogEvents.ToArray();
			messages.Should().HaveCount(1);
		}
	}
}
