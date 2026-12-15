// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Elastic.CommonSchema.Serilog
{
	/// <summary>Log a prepared <see cref="EcsDocument"/>.</summary>
	public static class PreparedEcsDocumentExtensions
	{
		/// <summary>
		/// Returns a logger whose events carry <paramref name="document"/>. The formatter, and so every sink that uses it, takes
		/// the document as the starting point of the event: a top level field that is set on the document is used as it is, and the
		/// fields that are not set are filled in as for any other event (the timestamp, the message, the log level and logger, the host,
		/// the process, the trace, ...). The properties of the event are added next to it, as they are for any other event.
		/// <para>The nested objects of the document are shared, not copied. The labels and the metadata are copied.</para>
		/// <para>
		/// Without this extension: a scalar property named <see cref="SpecialProperties.SpecialKeys.EcsDocument"/> does the same,
		/// <c>Destructure.AsScalar&lt;EcsDocument&gt;()</c> and <c>{EcsDocument}</c> in a message template for instance.
		/// </para>
		/// </summary>
		public static ILogger ForEcsDocument(this ILogger logger, EcsDocument document)
		{
			if (logger == null)
				throw new ArgumentNullException(nameof(logger));
			if (document == null)
				throw new ArgumentNullException(nameof(document));
			return logger.ForContext(new PreparedEcsDocumentEnricher(document));
		}

		private sealed class PreparedEcsDocumentEnricher(EcsDocument document) : ILogEventEnricher
		{
			public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory) =>
				logEvent.AddOrUpdateProperty(new LogEventProperty(SpecialProperties.SpecialKeys.EcsDocument, new ScalarValue(document)));
		}
	}
}
