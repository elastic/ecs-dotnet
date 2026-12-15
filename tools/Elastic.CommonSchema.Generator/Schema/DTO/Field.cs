// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Elastic.CommonSchema.Generator.Schema.DTO
{
	public class Field
	{
		/// <summary>
		///  Name of the field.
		/// </summary>
		[JsonPropertyName("name"), JsonRequired]
		public string Name { get; set; }

		/// <summary>
		///  indicates the beta header appropriate for this field
		/// </summary>
		[JsonPropertyName("beta")]
		public string Beta { get; set; }

		/// <summary>
		///  The name of this field, separated by hyphens.
		/// </summary>
		[JsonPropertyName("dashed_name"), JsonRequired]
		public string DashedName { get; set; }

		/// <summary>
		///  The name of this field, separated by dots.
		/// </summary>
		[JsonPropertyName("flat_name"), JsonRequired]
		public string FlatName { get; set; }

		/// <summary>
		///  Description of the field (required)
		/// </summary>
		[JsonPropertyName("description"), JsonRequired]
		public string Description { get; set; }

		/// <summary>
		///  Shorter definition, for display in tight spaces (optional)
		/// </summary>
		[JsonPropertyName("short")]
		public string Short { get; set; }

		/// <summary>
		///  Type of the field (required)
		/// </summary>
		[JsonPropertyName("type"), JsonRequired]
		public FieldType Type { get; set; }

		/// <summary>
		///  Elasticsearch Type of the field.
		/// </summary>
		[JsonPropertyName("object_type")]
		public FieldType? ObjectType { get; set; }

		/// <summary>
		///  A single value example of what can be expected in this field.
		/// </summary>
		[JsonPropertyName("example")]
		public object Example { get; set; }

		/// <summary>
		///  The format for this field. e.g. "bytes"
		/// </summary>
		[JsonPropertyName("format")]
		public string Format { get; set; }

		/// <summary>
		///  Determines the input format. e.g. "nanoseconds"
		/// </summary>
		[JsonPropertyName("input_format")]
		public string InputFormat { get; set; }

		/// <summary>
		///  Is this field required?
		/// </summary>
		[JsonPropertyName("required")]
		public string IsRequired { get; set; }

		/// <summary>
		///  ECS Level of maturity of the field (required)
		/// </summary>
		[JsonPropertyName("level"), JsonRequired]
		public FieldLevel Level { get; set; }

		/// <summary>
		///  Allowed values for this field.
		/// </summary>
		[JsonPropertyName("allowed_values")]
		public List<FieldAllowedValue> AllowedValues { get; set; }

		/// <summary>
		///  Allowed values for this field.
		/// </summary>
		[JsonPropertyName("expected_values")]
		public List<string> ExpectedValues { get; set; }

		/// <summary>
		/// Describes the normalisation of this field (e.g. array)
		/// </summary>
		[JsonPropertyName("normalize")]
		public string[] Normalize { get; set; }

		/// <summary>
		///  Reference to the original fieldset used by this field.
		/// </summary>
		[JsonPropertyName("original_fieldset")]
		public string OriginalFieldset { get; set; }

		/// <summary>
		///  Output format. e.g. asMilliseconds
		/// </summary>
		[JsonPropertyName("output_format")]
		public string OutputFormat { get; set; }

		/// <summary>
		///  Output format precision
		/// </summary>
		[JsonPropertyName("output_precision")]
		public int? OutputPrecision { get; set; }

		/// <summary>
		/// https://www.elastic.co/guide/en/elasticsearch/reference/current/doc-values.html
		/// </summary>
		[JsonPropertyName("doc_values")]
		public bool? DocValues { get; set; }

		/// <summary>
		///  https://www.elastic.co/guide/en/elasticsearch/reference/current/ignore-above.html
		/// </summary>
		[JsonPropertyName("ignore_above")]
		public int? IgnoreAbove { get; set; } //

		/// <summary>
		/// https://www.elastic.co/guide/en/elasticsearch/reference/current/mapping-index.html
		/// </summary>
		[JsonPropertyName("index")]
		public bool? Indexed { get; set; }

		/// <summary>
		///  https://www.elastic.co/guide/en/elasticsearch/reference/current/multi-fields.html
		/// </summary>
		[JsonPropertyName("multi_fields")]
		public List<FieldMultiField> MultiFields { get; set; }

		/// <summary>
		///  https://www.elastic.co/guide/en/elasticsearch/reference/current/norms.html
		/// </summary>
		[JsonPropertyName("norms")]
		public bool? Norms { get; set; }

		/// <summary>
		///  If <see cref="Type"/> is set to <see cref="FieldType.ScaledFloat"/> this configures the scaling factor
		/// </summary>
		[JsonPropertyName("scaling_factor")]
		public int? ScalingFactor { get; set; }

		/// <summary>
		///  Validation (regex) pattern
		/// </summary>
		[JsonPropertyName("pattern")]
		public string Pattern { get; set; }

	}
}
