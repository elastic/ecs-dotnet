// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using AwesomeAssertions;
using TUnit.Core;

namespace Elastic.CommonSchema.Tests.Repro
{
	public class GithubIssue29
	{
		[Test]
		public void Reproduce()
		{
			// Metadata properties with null values should be serialised
			var uniqueName = Guid.NewGuid().ToString();
			var root = new EcsDocument
			{
				Metadata = new MetadataDictionary
				{
					{ uniqueName, null }
				}
			};

			var serialised = root.Serialize();
			serialised.Should().Contain($"\"{uniqueName}\":null");
		}
	}
}
