// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using AwesomeAssertions;
using TUnit.Core;

namespace Elastic.CommonSchema.Tests
{
	/// <summary>
	/// A floating point value that is whole must keep its decimal point: Elasticsearch maps a field it first sees as <c>1</c> to
	/// <c>long</c>, and rejects the next document that has <c>0.5</c> in it.
	/// </summary>
	public class WholeNumberMetadataTests
	{
		private static string Json(object value) => new EcsDocument { Metadata = new MetadataDictionary { ["x"] = value } }.Serialize();

		[Test]
		[Arguments(1.0, "\"x\":1.0")]
		[Arguments(-2.0, "\"x\":-2.0")]
		[Arguments(0.0, "\"x\":0.0")]
		[Arguments(0.5, "\"x\":0.5")]
		[Arguments(1e20, "\"x\":1E+20")]
		public void ADoubleKeepsItsDecimalPoint(double value, string expected) => Json(value).Should().Contain(expected);

		[Test]
		public void AFloatKeepsItsDecimalPoint() => Json(1f).Should().Contain("\"x\":1.0");

		[Test]
		public void ADecimalKeepsItsDecimalPoint()
		{
			Json(1m).Should().Contain("\"x\":1.0");
			Json(1.50m).Should().Contain("\"x\":1.50");
		}

		[Test]
		public void AnIntegerStaysAnInteger()
		{
			Json(3).Should().Contain("\"x\":3}").And.NotContain("\"x\":3.0");
			Json(3L).Should().Contain("\"x\":3}").And.NotContain("\"x\":3.0");
		}

		[Test]
		public void AStringThatLooksLikeANumberIsLeftAlone() => Json("1").Should().Contain("\"x\":\"1\"");
	}
}
