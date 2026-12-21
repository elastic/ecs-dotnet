// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Elastic.CommonSchema.BenchmarkDotNetExporter.Domain
{
	/// <summary>
	/// JSON has no <c>NaN</c> and no <c>Infinity</c>: the System.Text.Json writer throws for them, and one such statistic
	/// (the skewness of iterations that all took the same time, say) would fail the export of every document. A statistic that
	/// is not finite is written as <c>null</c>, which Elasticsearch reads as no value, and read back as <see cref="double.NaN"/>.
	/// </summary>
	internal sealed class FiniteDoubleJsonConverter : JsonConverter<double>
	{
		public override bool HandleNull => true;

		public override double Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
		{
			switch (reader.TokenType)
			{
				case JsonTokenType.Null:
					return double.NaN;
				case JsonTokenType.String:
					// the files that older versions wrote have the string "NaN"
					var text = reader.GetString();
					return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
						? parsed
						: text switch
						{
							"NaN" => double.NaN,
							"Infinity" => double.PositiveInfinity,
							"-Infinity" => double.NegativeInfinity,
							_ => throw new JsonException($"'{text}' is not a number")
						};
				default:
					return reader.GetDouble();
			}
		}

		public override void Write(Utf8JsonWriter writer, double value, JsonSerializerOptions options)
		{
			if (double.IsNaN(value) || double.IsInfinity(value))
				writer.WriteNullValue();
			else
				writer.WriteNumberValue(value);
		}
	}
}
