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
