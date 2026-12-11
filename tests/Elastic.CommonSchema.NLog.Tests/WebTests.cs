// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Reflection;
using AwesomeAssertions;
using NLog;
using NLog.Config;
using TUnit.Core;

namespace Elastic.CommonSchema.NLog.Tests
{
	public class WebTests : LogTestsBase
	{
		public WebTests() : base() { }

		private void TestLayout(bool withNLogWeb, Action<EcsLayout> setup, Action<EcsLayout> act)
		{
			if (withNLogWeb)
			{
				var nlogWebAssemblyName = new AssemblyName("NLog.Web.AspNetCore");
				var nlogWebAssembly = System.Reflection.Assembly.Load(nlogWebAssemblyName);
#pragma warning disable CS0618 // Type or member is obsolete
				ConfigurationItemFactory.Default.RegisterItemsFromAssembly(nlogWebAssembly);
#pragma warning restore CS0618 // Type or member is obsolete
			}

			TestLoggerAndLayout(setup, (layout, logger, events) => act(layout));
		}

		[Test]
		[Arguments(false)]
		[Arguments(true)]
		public void IncludeAspNetPropertiesIsTrueByDefault(bool withNLogWeb) =>
			TestLayout(withNLogWeb, null, layout =>
			{
				layout.IncludeAspNetProperties.Should().BeTrue();
			});

		[Test]

		[Skip("Flakey On CI")]
		[Arguments(false)]
		[Arguments(true)]
		public void CanIncludeAspNetPropertiesRequiresNLogWebAspNet(bool withNLogWeb) =>
			TestLayout(withNLogWeb, null, layout =>
			{
				if (withNLogWeb)
				{
					layout.CanIncludeAspNetProperties().Should().BeTrue();
					layout.HttpRequestMethod.Should().NotBeNull();
				}
				else
				{
					layout.CanIncludeAspNetProperties().Should().BeFalse();
					layout.HttpRequestMethod.Should().BeNull();
				}
			});

		[Test]
		[Arguments(false)]
		[Arguments(true)]
		public void CannotIncludeAspNetPropertiesWhenDisabled(bool withNLogWeb) =>
			TestLayout(withNLogWeb,
				layout =>
				{
					layout.IncludeAspNetProperties = false;
				},
				layout =>
				{
					layout.IncludeAspNetProperties.Should().BeFalse();
					layout.HttpRequestMethod.Should().BeNull();
				});
	}
}
