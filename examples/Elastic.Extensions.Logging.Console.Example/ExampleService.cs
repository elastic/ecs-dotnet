// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Elastic.Extensions.Logging.Console.Example;

/// <summary> Simulate work that logs in low volume with some time in between each log call </summary>
public class ExampleService : BackgroundService
{
	private readonly ILogger<ExampleService> _logger;

	public ExampleService(ILogger<ExampleService> logger) => _logger = logger;

	protected override async Task ExecuteAsync(CancellationToken ctx)
	{
		for (var i = 0; i < 100; i++)
		{
			if (i % 10 == 0)
				_logger.LogWarning("We are logging way too much: {CustomData}", i);
			else
				_logger.LogInformation("We are logging way too much: {CustomData}", i);
			if (i % 100 == 0)
				await Task.Delay(1, ctx);
		}
	}
}
