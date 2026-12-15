// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Text.Json;

namespace Elastic.CommonSchema.Generator.Schema.DTO
{
	public class YamlSchemaReusable
	{
		[JsonPropertyName("expected")]
		public List<Expected> Expected { get; set; }

		[JsonPropertyName("top_level")]
		public bool? TopLevel { get; set; }
	}

	public class Expected
	{
		[JsonPropertyName("as")]
		public string As { get; set; }

		[JsonPropertyName("at")]
		public string At { get; set; }

		[JsonPropertyName("full")]
		public string Full { get; set; }

		[JsonPropertyName("beta")]
		public string Beta { get; set; }

		[JsonPropertyName("short_override")]
		public string ShortOverride { get; set; }

		/// <summary>
		/// Describes the normalisation of this field (e.g. array)
		/// </summary>
		[JsonPropertyName("normalize")]
		public string[] Normalize { get; set; }
	}

	/// <summary> An <see cref="Expected"/> is either an object or just the <c>at</c> as a string. </summary>
	public class ExpectedConverter : JsonConverter<Expected>
	{
		// the converter must not read an Expected through the options it is registered in, or it reads itself
		private static readonly JsonSerializerOptions Plain = new() { PropertyNameCaseInsensitive = true };

		public override Expected Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
			reader.TokenType switch
			{
				JsonTokenType.StartObject => JsonSerializer.Deserialize<Expected>(ref reader, Plain),
				JsonTokenType.String => new Expected { At = reader.GetString() },
				JsonTokenType.Null => null,
				_ => throw new ArgumentOutOfRangeException(nameof(reader), reader.TokenType, "An expected is an object or a string")
			};

		public override void Write(Utf8JsonWriter writer, Expected value, JsonSerializerOptions options) => throw new NotImplementedException();
	}
}
