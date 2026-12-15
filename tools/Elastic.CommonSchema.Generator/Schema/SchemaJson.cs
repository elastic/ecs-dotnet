// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Elastic.CommonSchema.Generator.Schema.DTO;

namespace Elastic.CommonSchema.Generator.Schema
{
	/// <summary>
	/// The JSON the specification goes through. The YAML is written as JSON in which every scalar is a string (that is what the YAML
	/// deserializer hands over), read into the DTOs, written back and compared with the original: whatever the DTOs do not model
	/// is a difference, and a difference is a warning.
	/// </summary>
	internal static class SchemaJson
	{
		/// <summary> Reads the strings of the YAML as the numbers and booleans the DTOs have, and an enum by its name. </summary>
		public static JsonSerializerOptions ReadOptions { get; } = new()
		{
			PropertyNameCaseInsensitive = true,
			NumberHandling = JsonNumberHandling.AllowReadingFromString,
			Converters = { new JsonStringEnumConverter(), new LenientBooleanConverter(), new ExpectedConverter() }
		};

		/// <summary> Writes the DTOs the way the YAML has them: no nulls, and an integer or a boolean as the text of it. </summary>
		public static JsonSerializerOptions WriteOptions { get; } = new()
		{
			DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
			Converters = { new JsonStringEnumConverter(), new FormatAsTextConverter<int>(), new FormatAsTextConverter<bool>() }
		};

		/// <summary> What the YAML deserializer made of the document: dictionaries, lists and strings, as JSON. </summary>
		public static string YamlToJson(object yaml)
		{
			using var stream = new MemoryStream();
			using (var writer = new Utf8JsonWriter(stream))
				WriteYaml(writer, yaml);
			return Encoding.UTF8.GetString(stream.ToArray());
		}

		private static void WriteYaml(Utf8JsonWriter writer, object value)
		{
			switch (value)
			{
				case null:
					writer.WriteNullValue();
					break;
				case IDictionary dictionary:
					writer.WriteStartObject();
					foreach (DictionaryEntry entry in dictionary)
					{
						writer.WritePropertyName(Convert.ToString(entry.Key, CultureInfo.InvariantCulture)!);
						WriteYaml(writer, entry.Value);
					}
					writer.WriteEndObject();
					break;
				case string text:
					writer.WriteStringValue(text);
					break;
				case IEnumerable list:
					writer.WriteStartArray();
					foreach (var item in list)
						WriteYaml(writer, item);
					writer.WriteEndArray();
					break;
				default:
					writer.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture));
					break;
			}
		}

		/// <summary> Where <paramref name="actual"/> is not <paramref name="expected"/>: the path and what is different about it. </summary>
		public static List<string> Diff(JsonNode expected, JsonNode actual)
		{
			var differences = new List<string>();
			Diff(expected, actual, "$", differences);
			return differences;
		}

		private static void Diff(JsonNode expected, JsonNode actual, string path, List<string> differences)
		{
			switch (expected, actual)
			{
				case (null, null):
					return;
				case (null, _):
					differences.Add($"{path}: added {actual.ToJsonString()}");
					return;
				case (_, null):
					differences.Add($"{path}: removed {expected.ToJsonString()}");
					return;
				case (JsonObject e, JsonObject a):
					foreach (var (key, value) in e)
						if (a.ContainsKey(key))
							Diff(value, a[key], $"{path}.{key}", differences);
						else
							differences.Add($"{path}.{key}: removed {value?.ToJsonString()}");
					foreach (var (key, value) in a)
						if (!e.ContainsKey(key))
							differences.Add($"{path}.{key}: added {value?.ToJsonString()}");
					return;
				case (JsonArray e, JsonArray a):
					for (var i = 0; i < Math.Max(e.Count, a.Count); i++)
						Diff(i < e.Count ? e[i] : null, i < a.Count ? a[i] : null, $"{path}[{i}]", differences);
					return;
				default:
					if (!JsonNode.DeepEquals(expected, actual))
						differences.Add($"{path}: {expected.ToJsonString()} became {actual.ToJsonString()}");
					return;
			}
		}

		private sealed class LenientBooleanConverter : JsonConverter<bool>
		{
			public override bool Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
				reader.TokenType switch
				{
					JsonTokenType.True => true,
					JsonTokenType.False => false,
					JsonTokenType.String when bool.TryParse(reader.GetString(), out var parsed) => parsed,
					_ => throw new JsonException($"'{reader.TokenType}' is not a boolean")
				};

			public override void Write(Utf8JsonWriter writer, bool value, JsonSerializerOptions options) => writer.WriteBooleanValue(value);
		}

		private sealed class FormatAsTextConverter<T> : JsonConverter<T> where T : struct
		{
			public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
				throw new NotSupportedException();

			public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
				writer.WriteStringValue(value.ToString()!.ToLower());
		}
	}
}
