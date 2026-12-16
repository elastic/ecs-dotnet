// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using AwesomeAssertions;
using TUnit.Core;

namespace Elastic.CommonSchema.Tests;

/// <summary> The host and the service of a document come from a cache that every document shares: setting a field must not change the others </summary>
public class SharedDefaultsTests
{
	[Test]
	[Arguments("host.os.family")]
	[Arguments("HostOsFamily")]
	public void AssigningANestedFieldOfTheHostDoesNotLeak(string path)
	{
		var cache = new EcsDocumentCreationCache();
		var first = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: cache);
		var shared = first.Host!.Os!;

		first.AssignField(path, "leaked");
		var second = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: cache);

		first.Host!.Os!.Family.Should().Be("leaked");
		first.Host.Os.Full.Should().NotBeNull();
		shared.Family.Should().BeNull();
		second.Host!.Os!.Family.Should().BeNull();
		cache.Host!.Os!.Family.Should().BeNull();
	}

	[Test]
	public void AssigningAFieldOfTheServiceDoesNotLeak()
	{
		var cache = new EcsDocumentCreationCache { Service = new Service { Name = "svc", Version = "1" } };
		var first = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: cache);

		first.AssignEventProperty("service.version", "2");
		var second = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: cache);

		first.Service!.Version.Should().Be("2");
		first.Service.Name.Should().Be("svc");
		second.Service!.Version.Should().Be("1");
	}

	[Test]
	public void AssigningAFieldOfAGivenHostKeepsTheRestOfIt()
	{
		var cache = new EcsDocumentCreationCache { Host = new Host { Hostname = "h", Geo = new Geo { CityName = "Ghent" } } };
		var first = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: cache);

		first.AssignField("host.geo.city_name", "Paris");
		var second = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: cache);

		first.Host!.Hostname.Should().Be("h");
		first.Host.Geo!.CityName.Should().Be("Paris");
		second.Host!.Geo!.CityName.Should().Be("Ghent");
	}

	[Test]
	public void ADocumentThatIsNotWrittenToKeepsSharing()
	{
		var cache = new EcsDocumentCreationCache();
		var first = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: cache);

		first.AssignField("some.label", "x");
		var second = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: cache);

		first.Host.Should().BeSameAs(second.Host);
		first.Service.Should().BeSameAs(second.Service);
	}
}
