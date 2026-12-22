// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Globalization;
using System.Text.Json;
using AwesomeAssertions;
using CsCheck;
using TUnit.Core;

namespace Elastic.CommonSchema.Tests
{
	/// <summary>
	/// What <c>MetadataDictionaryConverter</c> writes for a value, for any value of the types it writes directly instead of through
	/// the serializer: the document is valid JSON, the value comes back out of it as the same value, and as the same kind of JSON token.
	/// </summary>
	public class MetadataSerializationProperties
	{
		private static int Iterations => int.TryParse(Environment.GetEnvironmentVariable("CSCHECK_ITERATIONS"), out var n) ? n : 200;

		// Not surrogate halves: a lone one is not text, and the writer rightly refuses to write it.
		private static readonly Gen<string> Strings =
			Gen.Char[' ', '퟿'].List[0, 40].Select(chars => new string(chars.ToArray()));

		private static readonly Gen<char> Chars = Gen.Char[' ', '퟿'];

		/// <summary> Serializes <paramref name="value"/> as the one metadata entry <c>x</c> and hands the written element to <paramref name="assert"/>. </summary>
		private static void Written(object value, Action<JsonElement, string> assert)
		{
			var json = new EcsDocument { Metadata = new MetadataDictionary { ["x"] = value } }.Serialize();

			// every document is valid JSON, whatever is in it
			using var parsed = JsonDocument.Parse(json);
			var root = parsed.RootElement;
			var element = root.TryGetProperty("x", out var top) ? top
				: root.TryGetProperty("metadata", out var metadata) && metadata.TryGetProperty("x", out var nested) ? nested
				: throw new InvalidOperationException($"no metadata entry 'x' in {json}");

			assert(element, element.GetRawText());
		}

		[Test]
		public void IntegersStayIntegers()
		{
			Gen.Int.Sample(v => Written(v, (e, raw) => raw.Should().Be(v.ToString(CultureInfo.InvariantCulture))), iter: Iterations);
			Gen.UInt.Sample(v => Written(v, (e, raw) => raw.Should().Be(v.ToString(CultureInfo.InvariantCulture))), iter: Iterations);
			Gen.Long.Sample(v => Written(v, (e, raw) => raw.Should().Be(v.ToString(CultureInfo.InvariantCulture))), iter: Iterations);
			Gen.ULong.Sample(v => Written(v, (e, raw) => raw.Should().Be(v.ToString(CultureInfo.InvariantCulture))), iter: Iterations);
		}

		[Test]
		public void BooleansAreBooleans() =>
			Gen.Bool.Sample(v => Written(v, (e, _) => e.ValueKind.Should().Be(v ? JsonValueKind.True : JsonValueKind.False)), iter: Iterations);

		[Test]
		public void StringsComeBackUnchanged() =>
			Strings.Sample(v => Written(v, (e, _) => e.GetString().Should().Be(v)), iter: Iterations);

		[Test]
		public void CharactersAreOneCharacterStrings() =>
			Chars.Sample(v => Written(v, (e, _) => e.GetString().Should().Be(v.ToString())), iter: Iterations);

		[Test]
		public void GuidsAreStrings() =>
			Gen.Guid.Sample(v => Written(v, (e, _) => e.GetGuid().Should().Be(v)), iter: Iterations);

		[Test]
		public void DatesComeBackAsTheSameInstant()
		{
			Gen.DateTimeOffset.Sample(v => Written(v, (e, _) => e.GetDateTimeOffset().Should().Be(v)), iter: Iterations);
			// UTC only: a local or unspecified date reads back in the reader's zone
			Gen.DateTime.Select(d => DateTime.SpecifyKind(d, DateTimeKind.Utc))
				.Sample(v => Written(v, (e, _) => e.GetDateTime().ToUniversalTime().Should().Be(v)), iter: Iterations);
		}

		/// <summary>
		/// A whole floating point number keeps its decimal point (or exponent): Elasticsearch maps a field it first sees as
		/// <c>1</c> to <c>long</c> and rejects the next document with <c>0.5</c> in it.
		/// </summary>
		[Test]
		public void FloatingPointNumbersKeepADecimalPointAndTheirValue()
		{
			Gen.Double[-1e300, 1e300].Sample(v => Written(v, (e, raw) =>
			{
				e.ValueKind.Should().Be(JsonValueKind.Number);
				raw.IndexOfAny(['.', 'E', 'e']).Should().BeGreaterThanOrEqualTo(0, "'{0}' must not read as an integer", raw);
				e.GetDouble().Should().Be(v);
			}), iter: Iterations);

			Gen.Double[-1000, 1000].Select(d => Math.Round(d)).Sample(v => Written(v, (e, raw) =>
			{
				raw.Should().Contain(".", "a whole double '{0}' keeps its decimal point", raw);
				e.GetDouble().Should().Be(v);
			}), iter: Iterations);

			Gen.Float[-1e30f, 1e30f].Sample(v => Written(v, (e, raw) =>
			{
				e.ValueKind.Should().Be(JsonValueKind.Number);
				raw.IndexOfAny(['.', 'E', 'e']).Should().BeGreaterThanOrEqualTo(0, "'{0}' must not read as an integer", raw);
				e.GetSingle().Should().Be(v);
			}), iter: Iterations);

			Gen.Int[-100000, 100000].Select(i => (decimal)i).Sample(v => Written(v, (e, raw) =>
			{
				raw.Should().Contain(".", "a whole decimal '{0}' keeps its decimal point", raw);
				e.GetDecimal().Should().Be(v);
			}), iter: Iterations);
		}

		[Test]
		[Arguments(double.NaN, "NaN")]
		[Arguments(double.PositiveInfinity, "Infinity")]
		[Arguments(double.NegativeInfinity, "-Infinity")]
		public void NotANumberIsAStringSoTheDocumentIsStillWritten(double value, string expected)
		{
			Written(value, (e, _) => e.GetString().Should().Be(expected));
			Written((float)value, (e, _) => e.GetString().Should().Be(expected));
		}

		[Test]
		public void EnumsAreWrittenByName() =>
			Gen.Enum<DayOfWeek>().Sample(v => Written(v, (e, _) => e.GetString().Should().Be(v.ToString())), iter: Iterations);

		[Test]
		public void NullIsNull() => Written(null, (e, _) => e.ValueKind.Should().Be(JsonValueKind.Null));
	}
}
