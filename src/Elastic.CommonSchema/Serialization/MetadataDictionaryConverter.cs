// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Serialization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Elastic.CommonSchema.Serialization;

/// Deserialize a dictionary of metadata
public class MetadataDictionaryConverter : JsonConverter<MetadataDictionary>
{
	internal class MetaDataSerializationFailure
	{
		[JsonPropertyName("reason"), DataMember(Name = "reason")]
		public string? SerializationFailure { get; set; }

		[JsonPropertyName("key"), DataMember(Name = "key")]
		public string? Property { get; set; }
	}

	/// <inheritdoc/>
	public override MetadataDictionary? Read(ref Utf8JsonReader reader, Type? typeToConvert, JsonSerializerOptions options)
	{
		if (reader.TokenType != JsonTokenType.StartObject)
			throw new JsonException($"JsonTokenType was of type {reader.TokenType}, only objects are supported");

		var dictionary = new MetadataDictionary();
		var originalDepth = reader.CurrentDepth;
		while (reader.Read())
		{
			if (reader.TokenType == JsonTokenType.EndObject)
			{
				if (reader.CurrentDepth <= originalDepth)
					break;
				continue;
			}

			if (reader.TokenType != JsonTokenType.PropertyName)
				throw new JsonException("JsonTokenType was not PropertyName");

			var propertyName = reader.GetString();

			if (propertyName.IsNullOrEmpty())
				throw new JsonException("Failed to get property name");

			reader.Read();
			var value = ExtractValue(ref reader, options);
			dictionary.Add(propertyName, value);
		}

		return dictionary.Count > 0 ? dictionary : null;
	}

	/// <inheritdoc/>
	[UnconditionalSuppressMessage("ReflectionAnalysis", "IL2026:RequiresUnreferencedCode", Justification = "We always provide a static JsonTypeInfoResolver")]
	[UnconditionalSuppressMessage("AotAnalysis", "IL3050:RequiresDynamicCode", Justification = "We always provide a static JsonTypeInfoResolver")]
	public override void Write(Utf8JsonWriter writer, MetadataDictionary value, JsonSerializerOptions options)
	{
		writer.WriteStartObject();

		List<MetaDataSerializationFailure>? failures = null;

		foreach (var kvp in value)
		{
			var propertyName = kvp.Key;

			if (kvp.Value == null)
			{
				writer.WritePropertyName(propertyName);
				writer.WriteNullValue();
			}
			else
			{
				try
				{
					// The following is not safe
					// JsonSerializer.Serialize(writer, kvp.Value, inputType, options);
					// If a getter throws an exception we risk not logging anything

					var bytes = JsonSerializer.SerializeToUtf8Bytes(kvp.Value, options);
					if (kvp.Value is double or float or decimal)
						bytes = WithDecimalPoint(bytes);
					writer.WritePropertyName(propertyName);
					writer.WriteRawValue(bytes);
				}
				catch (Exception e)
				{
					failures ??= new List<MetaDataSerializationFailure>();
					failures.Add(new MetaDataSerializationFailure { Property = propertyName, SerializationFailure = e.Message });
				}
			}
		}
		if (failures != null)
		{
			writer.WritePropertyName("__failures__");
			JsonSerializer.Serialize(writer, failures, typeof(List<MetaDataSerializationFailure>), options);
		}
		writer.WriteEndObject();
	}

	/// <summary>
	/// The serializer writes a floating point number that is whole as <c>1</c>, and Elasticsearch maps a field it first sees as <c>1</c> to
	/// <c>long</c> and then rejects <c>0.5</c>. A number without a fraction or an exponent gets a <c>.0</c>.
	/// </summary>
	private static byte[] WithDecimalPoint(byte[] json)
	{
		foreach (var b in json)
			if (b != (byte)'-' && (b < (byte)'0' || b > (byte)'9'))
				return json;

		var result = new byte[json.Length + 2];
		json.CopyTo(result, 0);
		result[json.Length] = (byte)'.';
		result[json.Length + 1] = (byte)'0';
		return result;
	}

	private object? ExtractValue(ref Utf8JsonReader reader, JsonSerializerOptions options)
	{
		switch (reader.TokenType)
		{
			case JsonTokenType.String when reader.TryGetDateTime(out var date):
				return date;
			case JsonTokenType.String:
				return reader.GetString();
			case JsonTokenType.False:
				return false;
			case JsonTokenType.True:
				return true;
			case JsonTokenType.Null:
				return null;
			case JsonTokenType.Number:
				return reader.TryGetInt64(out var result) ? result : reader.TryGetDouble(out var d) ? d : reader.GetDecimal();
			case JsonTokenType.StartObject:
				return Read(ref reader, null, options);
			case JsonTokenType.StartArray:
				var list = new List<object?>();
				while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
					list.Add(ExtractValue(ref reader, options));
				return list;
			case JsonTokenType.None:
			case JsonTokenType.EndObject:
			case JsonTokenType.EndArray:
			case JsonTokenType.PropertyName:
			case JsonTokenType.Comment:
			default:
				throw new JsonException($"'{reader.TokenType}' is not supported");
		}
	}
}
