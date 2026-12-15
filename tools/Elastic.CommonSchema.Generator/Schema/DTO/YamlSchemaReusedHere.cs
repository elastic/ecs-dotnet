// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text.Json.Serialization;

namespace Elastic.CommonSchema.Generator.Schema.DTO
{
	public class YamlSchemaReusedHere
	{
		[JsonPropertyName("full")]
		public string Full { get; set; }

		[JsonPropertyName("schema_name")]
		public string SchemaName { get; set; }

		[JsonPropertyName("short")]
		public string Short { get; set; }

		[JsonPropertyName("beta")]
		public string Beta { get; set; }

		[JsonPropertyName("normalize")]
		public string[] Normalize { get; set; }
	}
}
