// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text.Json.Serialization;

namespace Elastic.CommonSchema.Generator.Schema.DTO
{
	/// <summary>
	///  The Elasticsearch field type.
	/// </summary>
	public enum FieldType
	{
		[JsonStringEnumMemberName("keyword")] Keyword,
		[JsonStringEnumMemberName("constant_keyword")] ConstantKeyword,
		[JsonStringEnumMemberName("match_only_text")] MatchOnlyText,
		[JsonStringEnumMemberName("flattened")] Flattened,
		[JsonStringEnumMemberName("wildcard")] Wildcard,
		[JsonStringEnumMemberName("long")] Long,
		[JsonStringEnumMemberName("integer")] Integer,
		[JsonStringEnumMemberName("scaled_float")] ScaledFloat,
		[JsonStringEnumMemberName("date")] Date,
		[JsonStringEnumMemberName("ip")] Ip,
		[JsonStringEnumMemberName("object")] Object,
		[JsonStringEnumMemberName("nested")] Nested,
		[JsonStringEnumMemberName("text")] Text,
		[JsonStringEnumMemberName("float")] Float,
		[JsonStringEnumMemberName("geo_point")] GeoPoint,
		[JsonStringEnumMemberName("boolean")] Boolean,
		[JsonStringEnumMemberName("double")] Double,
	}
}
