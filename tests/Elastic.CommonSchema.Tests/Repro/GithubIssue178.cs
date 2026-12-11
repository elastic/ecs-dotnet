// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using AwesomeAssertions;
using TUnit.Core;

namespace Elastic.CommonSchema.Tests.Repro
{
	public class GithubIssue178
	{
		[Test]
		public void Reproduce()
		{
			var x = new EcsDocument
			{
				Timestamp = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
				Organization = new Organization { Id = Guid.NewGuid().ToString() }
			};

			var serialized = x.Serialize();
			var deserialized = EcsDocument.Deserialize(serialized);

			deserialized.Should().NotBeNull();
			deserialized.Organization.Should().NotBeNull();
			deserialized.Organization.Id.Should().NotBeNullOrEmpty();
			deserialized.Agent.Should().BeNull();
		}
	}
}
