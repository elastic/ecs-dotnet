// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using AwesomeAssertions;
using Elastic.Serilog.Enrichers.Web.Adapters;
using Microsoft.AspNetCore.Http;
using TUnit.Core;

namespace Elastic.Serilog.Enrichers.Web.Tests;

/// <summary> The user agent is parsed with the rules embedded in the assembly: a wrong name of the embedded resource shows as a failure of the first request (#451) </summary>
public class UserAgentTests
{
	private sealed class Accessor(HttpContext? context) : IHttpContextAccessor
	{
		public HttpContext? HttpContext { get; set; } = context;
	}

	[Test]
	public void TheEmbeddedRulesParseABrowser()
	{
		var context = new DefaultHttpContext();
		context.Request.Headers["User-Agent"] =
			"Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";

		var userAgent = new HttpAdapter(new Accessor(context)).UserAgent;

		userAgent.Should().NotBeNull();
		userAgent!.Name.Should().Be("Chrome");
		userAgent.Version.Should().Be("120.0.0");
		userAgent.Os!.Family.Should().Be("Windows");
	}

	[Test]
	public void WithoutAHeaderThereIsNoUserAgent() =>
		new HttpAdapter(new Accessor(new DefaultHttpContext())).UserAgent.Should().BeNull();
}
