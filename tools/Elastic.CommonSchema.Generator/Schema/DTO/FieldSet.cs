// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Elastic.CommonSchema.Generator.Schema.DTO
{
	public class FieldSet
	{
		/// <summary>
		/// Description of the field set
		/// </summary>
		[JsonPropertyName("description"), JsonRequired]
		public string Description { get; set; }

		/// <summary>
		///  Indicates the beta notification appropriate for this asset
		/// </summary>
		[JsonPropertyName("beta")]
		public string Beta { get; set; }

		/// <summary>
		///  The fields within the schema
		/// </summary>
		[JsonPropertyName("fields"), JsonRequired]
		public Dictionary<string, Field> Fields { get; set; }

		/// <summary>
		///  Footnote of this schema.
		/// </summary>
		[JsonPropertyName("footnote")]
		public string Footnote { get; set; }

		/// <summary>
		///     TBD. Just set it to 2, for now ;-)
		/// </summary>
		[JsonPropertyName("group"), JsonRequired]
		public int Group { get; set; } = 2;

		/// <summary>
		///     Name of the field set (required)
		/// </summary>
		[JsonPropertyName("name"), JsonRequired]
		public string Name { get; set; }

		[JsonPropertyName("nestings")]
		public string[] Nestings { get; set; }

		[JsonPropertyName("prefix")]
		public string Prefix { get; set; }

		/// <summary>
		///     Optional
		/// </summary>
		[JsonPropertyName("reusable")]
		public YamlSchemaReusable Reusable { get; set; }

		/// <summary>
		///     Optional
		/// </summary>
		[JsonPropertyName("reused_here")]
		public List<YamlSchemaReusedHere> ReusedHere { get; set; }

		/// <summary>
		///     Whether or not the fields of this field set should be nested under the field set name. (optional)
		/// </summary>
		[JsonPropertyName("root")]
		public bool? Root { get; set; }

		/// <summary>
		///     Shorter definition, for display in tight spaces
		/// </summary>
		[JsonPropertyName("short")]
		public string Short { get; set; }

		/// <summary>
		///     Rendered name of the field set (e.g. for documentation) Must be correctly capitalized (required)
		/// </summary>
		[JsonPropertyName("title"), JsonRequired]
		public string Title { get; set; }

		/// <summary>
		///     At this level, should always be group
		/// </summary>
		[JsonPropertyName("type")]
		public string Type { get; set; }

	}
}
