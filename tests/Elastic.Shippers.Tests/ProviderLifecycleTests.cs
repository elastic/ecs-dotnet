// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using Elastic.Extensions.Logging;
using Elastic.Extensions.Logging.Options;
using Elastic.Ingest.Elasticsearch;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;
using AwesomeAssertions;
using CsCheck;
using Microsoft.Extensions.Options;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary> What the logger provider does with a reload that is still being built when the provider is disposed </summary>
public class ProviderLifecycleTests
{
	/// <summary>
	/// A reload builds its new shipper, then installs it. When the provider is disposed in between, nobody owns the new shipper
	/// any more: it has to be disposed, not installed. The provider hands out its channel, so a channel that still takes events
	/// after the dispose is a shipper that leaked.
	/// </summary>
	[Test, Timeout(30_000)]
	public async Task AReloadThatFinishesAfterDisposeDoesNotInstallItsShipper(CancellationToken cancellationToken)
	{
		var setup = new BlockingSecondSetup();
		var options = new ElasticsearchLoggerOptions { Transport = Transport() };
		var monitor = new RaisingOptionsMonitor(options);
		var provider = new ElasticsearchLoggerProvider(monitor, [setup]);

		var reload = Task.Run(() => monitor.Raise(options), cancellationToken);
		await setup.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken); // the reload is building its shipper

		provider.Dispose();
		setup.Release();
		await reload.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

		provider.GetChannel().TryWrite(new LogEvent { Message = "after dispose" }).Should().BeFalse("the provider is disposed");
	}

	private enum Op { Reload, Write, Observe, CreateLogger, Dispose }

	/// <summary>
	/// The lifecycle against a model, over every sequence of operations: a reload builds a shipper while the provider is running and
	/// does nothing after Dispose, Dispose is idempotent, and once disposed every channel the provider ever handed out refuses events.
	/// </summary>
	[Test, Timeout(120_000)]
	public void EveryChannelTheProviderHandedOutIsClosedAfterDispose(CancellationToken cancellationToken) =>
		Gen.Enum<Op>().Array[0, 14].Sample(ops =>
		{
			var counting = new CountingSetup();
			var options = new ElasticsearchLoggerOptions { Transport = Transport() };
			var monitor = new RaisingOptionsMonitor(options);
			var provider = new ElasticsearchLoggerProvider(monitor, [counting]);
			var observed = new List<Elastic.Channels.IBufferedChannel<LogEvent>> { provider.GetChannel() };
			var expectedShippers = 1;
			var disposed = false;

			foreach (var op in ops)
			{
				switch (op)
				{
					case Op.Reload:
						monitor.Raise(options);
						if (!disposed)
							expectedShippers++;
						break;
					case Op.Write:
						var accepted = provider.GetChannel().TryWrite(new LogEvent { Message = "x" });
						if (disposed)
							accepted.Should().BeFalse("the provider is disposed");
						break;
					case Op.Observe:
						observed.Add(provider.GetChannel());
						break;
					case Op.CreateLogger:
						provider.CreateLogger("category").Should().NotBeNull();
						break;
					case Op.Dispose:
						provider.Dispose();
						disposed = true;
						break;
				}
				counting.Calls.Should().Be(expectedShippers, "a reload builds one shipper while running and none after Dispose");
			}

			provider.Dispose();
			provider.Dispose(); // idempotent
			foreach (var channel in observed.Append(provider.GetChannel()))
				channel.TryWrite(new LogEvent { Message = "late" }).Should().BeFalse("every channel is closed once the provider is disposed");
		}, iter: Iterations);

	private static int Iterations => int.TryParse(Environment.GetEnvironmentVariable("CSCHECK_ITERATIONS"), out var n) ? n : 60;

	private sealed class CountingSetup : IChannelSetup
	{
		private int _calls;

		public int Calls => Volatile.Read(ref _calls);

		public void ConfigureChannel(IngestChannelOptionsBase<LogEvent> channelOptions) => Interlocked.Increment(ref _calls);
	}

	private static ITransport Transport() =>
		new DistributedTransport(new TransportConfigurationDescriptor(
			new SingleNodePool(new Uri("http://localhost:9200")),
			invoker: new InMemoryRequestInvoker(),
			productRegistration: ElasticsearchProductRegistration.Default));

	/// <summary> The first channel is built at once, the second waits to be released: that is the reload </summary>
	private sealed class BlockingSecondSetup : IChannelSetup
	{
		private int _calls;
		private readonly ManualResetEventSlim _release = new(false);

		public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public void Release() => _release.Set();

		public void ConfigureChannel(IngestChannelOptionsBase<LogEvent> channelOptions)
		{
			if (Interlocked.Increment(ref _calls) != 2)
				return;
			Entered.TrySetResult();
			_release.Wait();
		}
	}

	private sealed class RaisingOptionsMonitor(ElasticsearchLoggerOptions value) : IOptionsMonitor<ElasticsearchLoggerOptions>
	{
		private Action<ElasticsearchLoggerOptions, string?>? _listener;

		public ElasticsearchLoggerOptions CurrentValue => value;
		public ElasticsearchLoggerOptions Get(string? name) => value;
		public IDisposable? OnChange(Action<ElasticsearchLoggerOptions, string?> listener)
		{
			_listener = listener;
			return null;
		}

		public void Raise(ElasticsearchLoggerOptions changed) => _listener!(changed, null);
	}
}
