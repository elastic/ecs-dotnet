// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Net;
using AwesomeAssertions;
using Elastic.Serilog.Enrichers.Web.Adapters;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using TUnit.Core;

namespace Elastic.Serilog.Enrichers.Web.Tests;

/// <summary> The addresses of the client and the server in the ECS document are the addresses of the connection, whatever their family </summary>
public class ClientAddressTests
{
	private sealed class Accessor(HttpContext? context) : IHttpContextAccessor
	{
		public HttpContext? HttpContext { get; set; } = context;
	}

	private static HttpAdapter Adapter(IPAddress? remote, IPAddress? local)
	{
		var context = new DefaultHttpContext();
		context.Features.Set<IHttpConnectionFeature>(new ConnectionFeature { RemoteIpAddress = remote, LocalIpAddress = local });
		return new HttpAdapter(new Accessor(context));
	}

	private sealed class ConnectionFeature : IHttpConnectionFeature
	{
		public string ConnectionId { get; set; } = "1";
		public IPAddress? LocalIpAddress { get; set; }
		public int LocalPort { get; set; }
		public IPAddress? RemoteIpAddress { get; set; }
		public int RemotePort { get; set; }
	}

	[Test]
	[Arguments("203.0.113.7", "203.0.113.7")]
	[Arguments("::ffff:203.0.113.7", "203.0.113.7")]
	[Arguments("2001:db8::1", "2001:db8::1")]
	[Arguments("fe80::1234:5678", "fe80::1234:5678")]
	[Arguments("fe80::1%1", "fe80::1")]
	public void TheClientAddressIsTheRemoteAddress(string remote, string expected)
	{
		var client = Adapter(IPAddress.Parse(remote), null).Client;

		client!.Ip.Should().Be(expected);
		client.Address.Should().Be(expected);
	}

	[Test]
	[Arguments("10.0.0.5", "10.0.0.5")]
	[Arguments("::ffff:10.0.0.5", "10.0.0.5")]
	[Arguments("2001:db8::5", "2001:db8::5")]
	public void TheServerAddressIsTheLocalAddress(string local, string expected)
	{
		var server = Adapter(null, IPAddress.Parse(local)).Server;

		server!.Ip.Should().Be(expected);
		server.Address.Should().Be(expected);
	}
}
