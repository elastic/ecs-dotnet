// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using AwesomeAssertions;
using TUnit.Core;

namespace Elastic.CommonSchema.Tests;

public class EcsServiceTests
{
	private class Env : IDisposable
	{
		private readonly string _key;

		public Env(string key, string value)
		{
			_key = key;
			Environment.SetEnvironmentVariable(key, value);
		}

		public void Dispose() => Environment.SetEnvironmentVariable(_key, null);
	}

	[Test] public void Defaults()
	{
		var b = EcsDocument.CreateNewWithDefaults<EcsDocument>();
		b.Service.Should().NotBeNull();
		b.Service.Name.Should().NotBeNull();
		b.Service.Version.Should().NotBeNull(b.Service.Name);
	}

	[Test] public void UsesApmServiceEnvVar()
	{
		using var env1 = new Env("ELASTIC_APM_SERVICE_NAME", "test-service");
		using var env2 = new Env("ELASTIC_APM_SERVICE_VERSION", "0.0.2");
		var b = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: new EcsDocumentCreationCache());
		b.Service.Should().NotBeNull();
		b.Service.Name.Should().Be("test-service");
		b.Service.Version.Should().NotBeNull("0.0.2");
	}
	[Test] public void OtelEnvHasPrecedence()
	{
		using var env1 = new Env("OTEL_SERVICE_NAME", "test-service-otel");
		using var env2 = new Env("ELASTIC_APM_SERVICE_NAME", "test-service");
		using var env3 = new Env("ELASTIC_APM_SERVICE_VERSION", "0.0.2");
		var b = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: new EcsDocumentCreationCache());
		b.Service.Should().NotBeNull();
		b.Service.Name.Should().Be("test-service-otel");
		b.Service.Version.Should().NotBeNull("0.0.2");
	}
	[Test] public void OtelResourceAttrEnvHasPrecedence()
	{
		using var env1 = new Env("OTEL_RESOURCE_ATTRIBUTES", "service.name=test-service-otel-attr,some-other=x,y");
		using var env2 = new Env("ELASTIC_APM_SERVICE_NAME", "test-service");
		using var env3 = new Env("ELASTIC_APM_SERVICE_VERSION", "0.0.2");
		var b = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: new EcsDocumentCreationCache());
		b.Service.Should().NotBeNull();
		b.Service.Name.Should().Be("test-service-otel-attr");
		b.Service.Version.Should().NotBeNull("0.0.2");
	}
	[Test] public void OtelServiceEnvHasPrecedenceOverAttributes()
	{
		using var env1 = new Env("OTEL_RESOURCE_ATTRIBUTES", "service.name=otel-attr,some-other=x,y");
		using var env2 = new Env("OTEL_SERVICE_NAME", "otel-service");
		using var env3 = new Env("ELASTIC_APM_SERVICE_VERSION", "0.0.2");
		var b = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: new EcsDocumentCreationCache());
		b.Service.Should().NotBeNull();
		b.Service.Name.Should().Be("otel-service");
		b.Service.Version.Should().NotBeNull("0.0.2");
	}
	[Test] public void ApmServiceEnvironment()
	{
		using var env1 = new Env("ELASTIC_APM_ENVIRONMENT", "staging");
		var b = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: new EcsDocumentCreationCache());
		b.Service.Should().NotBeNull();
		b.Service.Environment.Should().Be("staging");
	}
	[Test] public void OtelAttributePrecedenceOverApmServiceEnvironment()
	{
		using var env1 = new Env("ELASTIC_APM_ENVIRONMENT", "staging");
		using var env2 = new Env("OTEL_RESOURCE_ATTRIBUTES", "deployment.environment=production");
		var b = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: new EcsDocumentCreationCache());
		b.Service.Should().NotBeNull();
		b.Service.Environment.Should().Be("production");
	}

	[Test] public void DotnetEnvironmentIsTheServiceEnvironment()
	{
		using var env1 = new Env("DOTNET_ENVIRONMENT", "Testing");
		var b = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: new EcsDocumentCreationCache());
		b.Service.Environment.Should().Be("Testing");
	}
	[Test] public void AspNetCoreEnvironmentHasPrecedenceOverDotnetEnvironment()
	{
		using var env1 = new Env("DOTNET_ENVIRONMENT", "Testing");
		using var env2 = new Env("ASPNETCORE_ENVIRONMENT", "Staging");
		var b = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: new EcsDocumentCreationCache());
		b.Service.Environment.Should().Be("Staging");
	}
	[Test] public void ApmAndOtelEnvironmentHavePrecedenceOverTheHostEnvironment()
	{
		using var env1 = new Env("ASPNETCORE_ENVIRONMENT", "Staging");
		using var env2 = new Env("ELASTIC_APM_ENVIRONMENT", "apm");
		var apm = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: new EcsDocumentCreationCache());
		using var env3 = new Env("OTEL_RESOURCE_ATTRIBUTES", "deployment.environment=otel");
		var otel = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: new EcsDocumentCreationCache());

		apm.Service.Environment.Should().Be("apm");
		otel.Service.Environment.Should().Be("otel");
	}
	[Test] public void ABlankHostEnvironmentIsNoEnvironment()
	{
		using var env1 = new Env("DOTNET_ENVIRONMENT", " ");
		var b = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: new EcsDocumentCreationCache());
		b.Service.Environment.Should().NotBe(" ");
	}

	[Test] public void TheHostNamesAreTheServiceNameAndEnvironment()
	{
		var b = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: new EcsDocumentCreationCache { HostApplicationName = "My.App", HostEnvironmentName = "Hosted" });
		b.Service.Name.Should().Be("My.App");
		b.Service.Environment.Should().Be("Hosted");
	}
	[Test] public void TheHostEnvironmentHasPrecedenceOverTheEnvironmentVariables()
	{
		using var env1 = new Env("ASPNETCORE_ENVIRONMENT", "Staging");
		var b = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: new EcsDocumentCreationCache { HostEnvironmentName = "Hosted" });
		b.Service.Environment.Should().Be("Hosted");
	}
	[Test] public void OtelAndApmHavePrecedenceOverTheHostNames()
	{
		using var env1 = new Env("OTEL_SERVICE_NAME", "otel-service");
		using var env2 = new Env("ELASTIC_APM_ENVIRONMENT", "apm");
		var b = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: new EcsDocumentCreationCache { HostApplicationName = "My.App", HostEnvironmentName = "Hosted" });
		b.Service.Name.Should().Be("otel-service");
		b.Service.Environment.Should().Be("apm");
	}
	[Test] public void BlankHostNamesAreNoNames()
	{
		var b = EcsDocument.CreateNewWithDefaults<EcsDocument>(initialCache: new EcsDocumentCreationCache { HostApplicationName = " ", HostEnvironmentName = "" });
		b.Service.Name.Should().NotBeNullOrWhiteSpace();
		b.Service.Environment.Should().NotBe("");
	}
}
