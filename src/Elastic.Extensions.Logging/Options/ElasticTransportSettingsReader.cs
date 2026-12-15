// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using Elastic.Ingest.Elasticsearch.CommonSchema;
using Microsoft.Extensions.Configuration;

namespace Elastic.Extensions.Logging.Options
{
	/// <summary>
	/// Reads <see cref="ElasticTransportSettings"/> from an <see cref="IConfiguration"/> section by hand, key by key, with the keys and
	/// the errors of <c>Elastic.Transport.Extensions.DependencyInjection</c>, so one section reads the same in both, and an unknown key is an error.
	/// This is <see cref="TransportSettingsConfiguration"/>, which Elastic.Serilog.Sinks reads its settings section with too.
	/// <para>
	/// The binder, as <see cref="ElasticsearchLoggerOptions.ShipTo"/> uses it, stays lenient: configurations written for earlier versions bind as before.
	/// </para>
	/// </summary>
	public static class ElasticTransportSettingsReader
	{
		/// <inheritdoc cref="TransportSettingsConfiguration.Read(IConfiguration)"/>
		public static ElasticTransportSettings Read(IConfiguration section) => TransportSettingsConfiguration.Read(section);
	}
}
