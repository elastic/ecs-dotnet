// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
namespace Elastic.Ingest.Elasticsearch.CommonSchema
{
	internal static class IngestChannelDefaults
	{
		/// <summary> What <c>Elastic.Ingest.Elasticsearch</c> asks of a bulk request by default, and keeps internal </summary>
		public const string BulkPathAndQuery = "_bulk?filter_path=errors,error,items.*.status,items.*.error,items.*.result,items.*._version";
	}
}
