// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text.Json.Serialization;

namespace Elastic.CommonSchema.Generator.Schema.DTO
{
	public class FieldMultiField
	{
		/// <summary>
		///  Name of the field, defaults to multi_fields type (optional)
		/// </summary>
		[JsonPropertyName("name")]
		public string Name { get; set; }

		/// <summary>
		///  Type of the multi_fields (required)
		/// </summary>
		[JsonPropertyName("type"), JsonRequired]
		public string Type { get; set; }

		/// <summary>
		///  The name of this field, separated by dots.
		/// </summary>
		[JsonPropertyName("flat_name")]
		public string FlatName { get; set; }

		/// <summary>
		///  https://www.elastic.co/guide/en/elasticsearch/reference/current/norms.html
		/// </summary>
		[JsonPropertyName("norms")]
		public bool? Norms { get; set; }
	}
}
