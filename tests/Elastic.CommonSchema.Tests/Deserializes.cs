// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using AwesomeAssertions;
using TUnit.Core;

namespace Elastic.CommonSchema.Tests
{
	public class Deserializes
	{

		[Test]
		public void DeserializeEmptyObject()
		{
			var serialized = @$"{{}}";
			var deserialized = EcsDocument.Deserialize(serialized);
			deserialized.Should().NotBeNull();
		}

		[Test]
		public void DeserializeNullTimestamp()
		{
			var serialized = @$"{{ ""timestamp"": null }}";
			var deserialized = EcsDocument.Deserialize(serialized);
			deserialized.Should().NotBeNull();
		}

		[Test]
		public void DeserializesNullAgent()
		{
			var serialized = @$"{{ ""agent"": null }}";
			var deserialized = EcsDocument.Deserialize(serialized);
			deserialized.Should().NotBeNull();
		}

		[Test]
		public void DeserializesAgentWithUnknownKeys()
		{
			var serialized = @$"{{ ""agent"": {{ ""unknown"": ""value"" }} }}";
			var deserialized = EcsDocument.Deserialize(serialized);
			deserialized.Should().NotBeNull();
			deserialized.Agent.Should().NotBeNull();
		}

		[Test]
		public void DeserializesAgentWithUnknownArray()
		{
			var serialized = @$"{{ ""agent"": {{ ""unknown"": [""value""] }} }}";
			var deserialized = EcsDocument.Deserialize(serialized);
			deserialized.Should().NotBeNull();
			deserialized.Agent.Should().NotBeNull();
		}

		[Test]
		public void DeserializesWithUnknownKeys()
		{
			var serialized = @$"{{ ""unknown"": ""value"" }}";
			var deserialized = EcsDocument.Deserialize(serialized);
			deserialized.Should().NotBeNull();
		}

		[Test]
		public void DeserializesWithUnknownObject()
		{
			var serialized = @$"{{ ""unknown"": {{ ""prop"": ""value"" }} }}";
			var deserialized = EcsDocument.Deserialize(serialized);
			deserialized.Should().NotBeNull();
		}

		[Test]
		public void DeserializesWithUnknownObjectBeforeAgent()
		{
			var serialized = @$"{{ ""unknown"": {{ ""prop"": ""value"" }}, ""agent"" : {{}} }}";
			var deserialized = EcsDocument.Deserialize(serialized);
			deserialized.Should().NotBeNull();
			deserialized.Agent.Should().NotBeNull();
		}

		[Test]
		public void DeserializesWithUnknownObjectAfterAgent()
		{
			var serialized = @$"{{ ""agent"" : {{}}, ""unknown"": {{ ""prop"": ""value"" }} }}";
			var deserialized = EcsDocument.Deserialize(serialized);
			deserialized.Should().NotBeNull();
			deserialized.Agent.Should().NotBeNull();
		}
	}
}
