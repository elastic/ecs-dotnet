// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using Elastic.Channels;
using Elastic.Channels.DiskSpooling;

namespace Elastic.Ingest.Elasticsearch.CommonSchema
{
	/// <summary>
	/// The settings of a durable disk spool for a shipper. A shipper keeps events in memory: a crash, or an Elasticsearch outage that outlasts the
	/// retries, loses them. With a spool a batch is written to <see cref="Directory"/> before it is exported, and is sent again after a restart.
	/// <para>The spool is off until <see cref="Directory"/> is set. It delivers at least once: a crash can send some documents twice. One directory
	/// belongs to one shipper in one process; a second spool on the same directory does not open: that shipper sends from memory and reports the error.</para>
	/// <para>Every other option of the spool (dead letters, a budget shared between spools, the file system) is set in code, on the
	/// <see cref="Elastic.Channels.BufferOptions.Spool"/> of the channel options.</para>
	/// </summary>
	public class SpoolSettings
	{
		/// <summary> The directory the spool keeps its files in. Empty or <c>null</c>: no spool </summary>
		public string? Directory { get; set; }

		/// <summary> The most the directory holds, in bytes. Default: 2 GiB; at least twice the segment size (64 MiB) </summary>
		public long? MaxBytes { get; set; }

		/// <summary> What a batch survives: <c>OsBuffered</c> (a crash of the process), <c>FsyncInterval</c> (default; a crash of the machine, except the last second), <c>FsyncPerBatch</c> </summary>
		public SpoolDurability? Durability { get; set; }

		/// <summary> What happens when the directory is full: <c>Wait</c> (default), <c>DropNewest</c>, <c>DropOldest</c> </summary>
		public SpoolFullMode? FullMode { get; set; }

		/// <summary> A batch that waited longer than this is not sent. Default: none </summary>
		public TimeSpan? MaxAge { get; set; }

		/// <summary> What a shutdown waits for when a spool is on and <see cref="DrainWait"/> is not set: ten seconds </summary>
		public static TimeSpan DefaultDrainWait { get; } = TimeSpan.FromSeconds(10);

		/// <summary>
		/// The longest a shutdown waits for the events in flight to reach Elasticsearch. What is on disk then is sent by the next start, so a shutdown has no reason to
		/// wait for a cluster that is down. Default: <see cref="DefaultDrainWait"/>
		/// </summary>
		public TimeSpan? DrainWait { get; set; }

		/// <summary> Whether a spool is asked for </summary>
		public bool Enabled => !string.IsNullOrWhiteSpace(Directory);

		/// <summary> The options of the spool, or <c>null</c> when there is no <see cref="Directory"/> </summary>
		public DiskSpoolOptions? ToOptions()
		{
			if (!Enabled)
				return null;
			var options = new DiskSpoolOptions { Directory = Directory!.Trim() };
			if (MaxBytes.HasValue)
				options.MaxBytes = MaxBytes.Value;
			if (Durability.HasValue)
				options.Durability = Durability.Value;
			if (FullMode.HasValue)
				options.FullMode = FullMode.Value;
			if (MaxAge.HasValue)
				options.MaxAge = MaxAge.Value;
			return options;
		}

		/// <summary>
		/// Gives <paramref name="buffer"/> a spool made from these settings, when there is a <see cref="Directory"/> and the buffer has no spool already.
		/// The channel that gets the buffer owns the spool and closes it when it is disposed.
		/// </summary>
		public void Apply(BufferOptions buffer)
		{
			if (buffer.Spool is not null)
				return;
			if (ToOptions() is { } options)
				buffer.Spool = new DiskSpool(options);
		}
	}
}
