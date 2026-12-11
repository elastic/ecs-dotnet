// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using AwesomeAssertions;
using CsCheck;
using Elastic.Transport;
using NLog;
using NLog.Config;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// The lifecycle of the NLog target against a model, over every sequence of operations: NLog initializes a target when a
/// configuration is loaded and closes it when the configuration is replaced or the factory shut down, and then initializes the same
/// instance again for the next one. Each initialization creates a transport and each close disposes it, no matter how often that
/// repeats, and a log call in between never throws.
/// </summary>
public class NLogTargetLifecycleProperties
{
	private enum Op { Log, Reload, Shutdown }

	private static int Iterations => int.TryParse(System.Environment.GetEnvironmentVariable("CSCHECK_ITERATIONS"), out var n) ? n : 60;

	[Test, Timeout(120_000)]
	public void EveryTransportTheTargetCreatesIsDisposedOnceItIsClosed(CancellationToken cancellationToken) =>
		Gen.Enum<Op>().Array[0, 12].Sample(ops =>
		{
			var invoker = new CountingInvoker();
			var target = new global::NLog.Targets.ElasticsearchTarget { RequestInvoker = invoker, Name = "elastic" };
			var factory = new LogFactory();
			var logger = factory.GetLogger("test");
			var initialized = 0;
			var open = false;

			void Load()
			{
				var config = new LoggingConfiguration(factory);
				config.AddRule(global::NLog.LogLevel.Trace, global::NLog.LogLevel.Fatal, target);
				factory.Configuration = config; // replaces, and so closes, the configuration that was loaded
			}

			foreach (var op in ops)
			{
				switch (op)
				{
					case Op.Log:
						logger.Info("hello"); // reaches the target only while it is open: it must not throw either way
						break;
					case Op.Reload:
						if (open)
							invoker.DisposedCount.Should().Be(initialized - 1, "replacing the configuration closes the open target first");
						Load();
						initialized++;
						open = true;
						break;
					case Op.Shutdown:
						factory.Shutdown();
						open = false;
						break;
				}

				invoker.DisposedCount.Should().Be(open ? initialized - 1 : initialized, "a transport is disposed when its target is closed, and only then");
			}

			factory.Shutdown();
			invoker.DisposedCount.Should().Be(initialized, "every transport that was created is disposed");
		}, iter: Iterations);

	private sealed class CountingInvoker : InMemoryRequestInvoker, IDisposable
	{
		private int _disposed;

		public int DisposedCount => Volatile.Read(ref _disposed);

		void IDisposable.Dispose() => Interlocked.Increment(ref _disposed);
	}
}
