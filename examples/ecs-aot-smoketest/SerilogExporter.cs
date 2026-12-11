// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using Elastic.Channels;
using Elastic.Channels.Diagnostics;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Serilog.Sinks;
using Elastic.Transport;
using Serilog;
using Serilog.Core;

public class SerilogExporter(ITransport<ITransportConfiguration> transport)
{
	public Logger CreateSerilogLogger(out WaitHandle waitHandle, out IChannelDiagnosticsListener listener)
	{
		var countdown = new CountdownEvent(1);
		waitHandle = countdown.WaitHandle;

		IChannelDiagnosticsListener? listen = null;
		var options = new ElasticsearchSinkOptions(transport)
		{
			DataStream = new DataStreamName("logs", "serilog", "tests"),
			ConfigureChannel = c =>
			{
				c.BufferOptions = new BufferOptions
				{
					WaitHandle = countdown,
					OutboundBufferMaxSize = 1
				};
			},
			ChannelDiagnosticsCallback = l => listen = l
		};

		var loggerConfig = new LoggerConfiguration()
			.MinimumLevel.Information()
			.WriteTo.Elasticsearch(options);
		listener = listen ?? throw new Exception("No listener");

		var logger = loggerConfig.CreateLogger();
		return logger;
	}
}
