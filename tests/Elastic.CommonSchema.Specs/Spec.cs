// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.IO;
using System.Linq;
using System.Text;
using AwesomeAssertions;
using System.Collections.Generic;
using System.Text.Json;

namespace Elastic.CommonSchema.Tests.Specs
{
	public static class Spec
	{
		static Spec()
		{
			using var stream = typeof(Spec).Assembly
				.GetManifestResourceStream($"Elastic.CommonSchema.Tests.Specs.spec.json");

			using var memoryStream = new MemoryStream();
			// ReSharper disable once PossibleNullReferenceException
			stream.CopyTo(memoryStream);
			var json = Encoding.UTF8.GetString(memoryStream.ToArray());
			Specification = JsonDocument.Parse(json);
		}

		// lives as long as the process
		private static JsonDocument Specification { get; }

		/// <summary> A property of the log event. </summary>
		private sealed record Found(string Name, JsonElement Value);

		/// <summary>
		/// Validates a log event against the spec
		/// </summary>
		/// <param name="logEvent"></param>
		public static void Validate(string logEvent)
		{
			using var parsed = JsonDocument.Parse(logEvent);
			var log = parsed.RootElement;
			var specFields = Specification.RootElement.GetProperty("fields").EnumerateObject();

			foreach (var specField in specFields)
			{
				var property = GetProperty(specField, log);
				ValidateRequiredField(property, specField);
				if (property != null)
				{
					ValidateIndex(property, log, specField.Value);
					try { ValidateType(property, specField); }
					catch (Exception e)
					{
						throw new Exception(logEvent, e);
					}
				}
			}
		}

		/// <summary>
		/// Validates that if the field has an "index" in the spec, that the property
		/// appears at this index in the log
		/// </summary>
		private static void ValidateIndex(Found property, JsonElement log, JsonElement specFieldValue)
		{
			if (!specFieldValue.TryGetProperty("index", out var index))
				return;

			// the same element of the same document, not one that has the same name
			log.EnumerateObject().ElementAt(index.GetInt32()).Value.Should().Be(property.Value, $"{property.Name} is expected at index {index}");
		}

		/// <summary>
		/// Validates that the property value matches the type expected according to the spec.
		/// </summary>
		private static void ValidateType(Found property, JsonProperty specField)
		{
			if (specField.Value.TryGetProperty("type", out var typeElement))
			{
				var type = typeElement.GetString();
				switch (type)
				{
					case "datetime":
						// the JSON has no date: it is a string that is an ISO 8601 date
						property.Value.ValueKind.Should().Be(JsonValueKind.String);
						property.Value.TryGetDateTimeOffset(out _).Should().BeTrue($"'{property.Value}' is not a date");
						break;
					case "string":
						property.Value.ValueKind.Should().Be(JsonValueKind.String);
						break;
					case "object" when specField.Name == "labels":
						property.Value.ValueKind.Should().Be(JsonValueKind.Object);
						foreach (var prop in property.Value.EnumerateObject())
							prop.Value.ValueKind.Should().Be(JsonValueKind.String, $"label {prop.Name} holds {prop.Value.ValueKind} but may only hold string");
						break;
					default:
						throw new InvalidOperationException($"Cannot yet assert on {type}. Add assertion for this type: {specField.Name}");
				}
			}
		}

		/// <summary>
		/// Gets the property from the JSON log object, taking into account dotted notation.
		/// </summary>
		private static Found GetProperty(JsonProperty specField, JsonElement log)
		{
			if (specField.Value.TryGetProperty("top_level_field", out var topLevel) && topLevel.GetBoolean())
				return log.TryGetProperty(specField.Name, out var value) ? new Found(specField.Name, value) : null;

			var parts = specField.Name.Split(".", StringSplitOptions.RemoveEmptyEntries);
			var current = log;
			Found found = null;
			foreach (var part in parts)
			{
				// only an object has properties: anything else on the way means the property is not there
				if (current.ValueKind != JsonValueKind.Object)
					return null;

				var matches = current.EnumerateObject().Where(c => c.Name == part).ToList();
				if (matches.Count == 0)
					return null;

				var property = matches.Single();
				found = new Found(property.Name, property.Value);
				current = property.Value;
			}

			return found;
		}

		private static void ValidateRequiredField(Found property, JsonProperty specField)
		{
			if (specField.Value.TryGetProperty("required", out var required) && required.GetBoolean())
			{
				property.Should().NotBeNull($"{specField.Name} is required");
				if (property != null)
					property.Value.ValueKind.Should().NotBe(JsonValueKind.Null, $"{specField.Name} is not a null token");
			}
		}
	}
}
