// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using Elastic.Ingest.Elasticsearch;

namespace Elastic.Ingest.Elasticsearch.CommonSchema
{
	/// <summary> The way the shippers (the Serilog sink, the NLog target, the Microsoft.Extensions.Logging provider) shut a channel down </summary>
	public static class ChannelShutdown
	{
		/// <summary>
		/// Waits, bounded, for what the channel accepted to be exported (the bootstrap included), disposes the channel, and then the
		/// configuration of the transport it shipped through. Disposing a channel is not a flush, hence the wait.
		/// </summary>
		/// <param name="channel">The channel to shut down: it can still be exporting through the transport, so it goes first</param>
		/// <param name="ownedConfiguration">The configuration of a transport the shipper created, <c>null</c> for a transport that belongs to the application</param>
		/// <param name="drainMaxWait">
		/// The longest to wait. <c>null</c>: the estimate of the channel, which for a channel without a spool is short, because a request that fails ends its events when
		/// the retries are over. With a spool a failed request ends nothing, the batch stays on disk for the next start, and the estimate is the request timeout times the
		/// exports to run, many minutes while the cluster is down: a channel with a spool waits <see cref="SpoolSettings.DefaultDrainWait"/> instead
		/// </param>
		/// <param name="reportDrainFailure">Called when the wait throws; the channel is disposed regardless. The shipper reports it where it reports its own diagnostics</param>
		public static void DrainAndDispose<TDocument>(IngestChannel<TDocument> channel, IDisposable? ownedConfiguration, Action<Exception> reportDrainFailure,
			TimeSpan? drainMaxWait = null)
			where TDocument : class
		{
			try
			{
				try
				{ channel.WaitForDrainAsync(drainMaxWait ?? (channel.Options.BufferOptions.Spool is null ? null : SpoolSettings.DefaultDrainWait)).AsTask().GetAwaiter().GetResult(); }
				catch (Exception e) when (e is not OutOfMemoryException)
				{ reportDrainFailure(e); }
				channel.Dispose();
			}
			finally { ownedConfiguration?.Dispose(); }
		}
	}
}
