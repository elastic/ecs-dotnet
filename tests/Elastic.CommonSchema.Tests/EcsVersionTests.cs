// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using AwesomeAssertions;
using TUnit.Core;

namespace Elastic.CommonSchema.Tests
{
	public class EcsVersionTests
	{
		[Test] public void EcsVersionCanBeOverriden()
		{
			var b = new EcsDocument { Ecs = new Ecs { Version = "x"} };

			var serialized = b.Serialize();
			Console.WriteLine(serialized);
			serialized.Should().NotBeNullOrWhiteSpace();
			serialized.Should().Be(@$"{{""ecs.version"":""x""}}");

			var deserialized = EcsDocument.Deserialize(serialized);
			deserialized.Ecs.Should().NotBeNull();
			deserialized.Ecs.Version.Should().Be("x");
		}

		[Test] public void DeserializesFromNestedLevel()
		{
			var json = "{\"ecs\": { \"version\":\"1.2.9\"} }";

			var deserialized = EcsDocument.Deserialize(json);
			deserialized.Ecs.Should().NotBeNull();
			deserialized.Ecs.Version.Should().Be("1.2.9");
		}
		[Test] public void DeserializesFromBoth()
		{
			var json = "{\"ecs.version\": \"1.2.8\", \"ecs\": { \"version\":\"1.2.9\"} }";

			var deserialized = EcsDocument.Deserialize(json);
			deserialized.Ecs.Should().NotBeNull();
			deserialized.Ecs.Version.Should().Be("1.2.8");
		}
	}
}
