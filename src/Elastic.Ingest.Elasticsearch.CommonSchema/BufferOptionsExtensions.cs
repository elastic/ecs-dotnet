// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using System.Threading.Channels;
using Elastic.Channels;

namespace Elastic.Ingest.Elasticsearch.CommonSchema
{
	/// <summary> Sets the buffer options a shipper's own settings give, and leaves the rest at their defaults </summary>
	public static class BufferOptionsExtensions
	{
		/// <summary> Sets each value that is not <c>null</c> </summary>
		public static void Apply(this BufferOptions options, int? exportMaxRetries = null, int? exportMaxConcurrency = null, int? inboundBufferMaxSize = null,
			int? outboundBufferMaxSize = null, TimeSpan? outboundBufferMaxLifetime = null, BoundedChannelFullMode? fullMode = null)
		{
			if (exportMaxRetries.HasValue)
				options.ExportMaxRetries = exportMaxRetries.Value;
			if (exportMaxConcurrency.HasValue)
				options.ExportMaxConcurrency = exportMaxConcurrency.Value;
			if (inboundBufferMaxSize.HasValue)
				options.InboundBufferMaxSize = inboundBufferMaxSize.Value;
			if (outboundBufferMaxSize.HasValue)
				options.OutboundBufferMaxSize = outboundBufferMaxSize.Value;
			if (outboundBufferMaxLifetime.HasValue)
				options.OutboundBufferMaxLifetime = outboundBufferMaxLifetime.Value;
			if (fullMode.HasValue)
				options.BoundedChannelFullMode = fullMode.Value;
		}
	}
}
