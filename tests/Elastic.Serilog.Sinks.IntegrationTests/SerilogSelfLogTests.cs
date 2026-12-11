// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Elastic.Channels;
using Elastic.Channels.Diagnostics;
using AwesomeAssertions;
using Serilog;
using DataStreamName = Elastic.Ingest.Elasticsearch.DataStreams.DataStreamName;

namespace Elastic.Serilog.Sinks.IntegrationTests
{
	[ClassDataSource<SerilogCluster>(Shared = SharedType.Keyed, Key = nameof(SerilogCluster))]
	public class SerilogSelfLogTests : SerilogTestBase
	{
		private readonly CountdownEvent _waitHandle;

		[After(Test)]
		public void DisposeWaitHandle() => _waitHandle.Dispose();
		private IChannelDiagnosticsListener? _listener;
		private ElasticsearchSinkOptions SinkOptions { get; }

		private static ICollection<Uri> AlterNodes(ICollection<Uri> uris) => uris.Select(u =>
			{
				var builder = new UriBuilder(u)
				{
					Scheme = "https"
				};
				return builder.Uri;
			})
			.ToList();

		public SerilogSelfLogTests(SerilogCluster cluster) : base(cluster, AlterNodes)
		{
			_waitHandle = new CountdownEvent(1);
			SinkOptions = new ElasticsearchSinkOptions(Client.Transport)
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
			List<string> messages = [];
			global::Serilog.Debugging.SelfLog.Enable(messages.Add);

			var loggerConfig = new LoggerConfiguration()
				.MinimumLevel.Information()
				.WriteTo.Console()
				.WriteTo.Elasticsearch(SinkOptions);

			using var logger = loggerConfig.CreateLogger();
			logger.Information("Hello world");

			if (!_waitHandle.WaitHandle.WaitOne(TimeSpan.FromSeconds(10)))
				throw new Exception($"No flush occurred in 10 seconds: {_listener}", _listener?.ObservedException);

			messages.Should().NotBeEmpty();
			global::Serilog.Debugging.SelfLog.Disable();
		}
	}
}
