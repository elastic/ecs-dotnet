// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Net;
using System.Net.Sockets;
using System.Security.Claims;
using Elastic.CommonSchema;
using Elastic.CommonSchema.Serilog.Adapters;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Http.Features;
using UAParser;
using UserAgent = Elastic.CommonSchema.UserAgent;

namespace Elastic.Serilog.Enrichers.Web.Adapters
{
	/// <inheritdoc cref="IHttpAdapter"/>
	public class HttpAdapter : IHttpAdapter
	{
		private static readonly Parser UAParser = Parser.GetDefault();

		private readonly IHttpContextAccessor? _httpContextAccessor;

		/// <inheritdoc cref="IHttpAdapter"/>
		public HttpAdapter(IHttpContextAccessor? httpContextAccessor) =>
			_httpContextAccessor = httpContextAccessor;

		/// <inheritdoc cref="IHttpAdapter.HasContext"/>
		public bool HasContext => _httpContextAccessor?.HttpContext != null;

		/// <inheritdoc cref="IHttpAdapter.UserAgent"/>
		public UserAgent? UserAgent
		{
			get
			{
				if (_httpContextAccessor?.HttpContext == null)
					return null;

				var userAgent = _httpContextAccessor.HttpContext.Request.Headers["User-Agent"];

				if (string.IsNullOrEmpty(userAgent))
					return null;

				var clientInfo = UAParser.Parse(userAgent);

				return new UserAgent
				{
					Name = clientInfo.UA.Family,
					Original = userAgent,
					DeviceName = clientInfo.Device.ToString(),
					Os = new Os
					{
						Family = clientInfo.OS.Family,
						Full = clientInfo.OS.ToString(),
						Version = VersionString.Format(clientInfo.OS.Major, clientInfo.OS.Minor, clientInfo.OS.Patch, clientInfo.OS.PatchMinor),
					},
					Version = VersionString.Format(clientInfo.UA.Major, clientInfo.UA.Minor, clientInfo.UA.Patch)
				};
			}
		}

		/// <inheritdoc cref="IHttpAdapter.Http"/>
		public Http? Http
		{
			get
			{
				if (_httpContextAccessor?.HttpContext == null)
					return null;

				var http = new Http
				{
					RequestMethod = _httpContextAccessor.HttpContext.Request.Method,
					RequestBytes = _httpContextAccessor.HttpContext.Request.ContentLength,
					RequestReferrer = _httpContextAccessor.HttpContext.Request.Headers["Referer"],
					ResponseStatusCode = _httpContextAccessor.HttpContext.Response.StatusCode,
				};
				SetResponseBody(http);
				SetRequestBody(http);
				return http;
			}
		}

		// ReSharper disable once UnusedParameter.Local
		private void SetResponseBody(Http http)
		{
			// if (!HasContext) return;

			// TODO!
			// http.ResponseBodyBytes = 0, //response?.OutputStream.Length ?? 0,
			// http.ResponseBodyContent  = _httpContextAccessor.HttpContext.Response.Body
		}

		private void SetRequestBody(Http http)
		{
			if (_httpContextAccessor?.HttpContext?.Request.ContentLength == null)
				return;

			http.RequestBodyBytes = _httpContextAccessor.HttpContext.Request.ContentLength;
			//TODO!
			// http.RequestBodyContent = _httpContextAccessor.HttpContext.Request.Body
		}

		/// <inheritdoc cref="IHttpAdapter.Url"/>
		public Url? Url
		{
			get
			{
				if (_httpContextAccessor?.HttpContext == null)
					return null;

				var request = _httpContextAccessor.HttpContext.Request;

				return new Url
				{
					Path = request.Path,
					Original = request.GetDisplayUrl(),
					Full = request.GetDisplayUrl(),
					Scheme = request.Scheme,
					Query = request.QueryString.HasValue ? request.QueryString.Value?.TrimStart('?') : null,
					Domain = request.Host.HasValue ? request.Host.Host : null,
					Port = request.Host.HasValue ? request.Host.Port : null
				};
			}
		}

		/// <summary>
		/// An IPv4 address, also when it came in mapped into IPv6 (what a dual-stack listener reports), as is; an IPv6 address as IPv6,
		/// without its zone (<c>%eth0</c>), which is not part of an ECS <c>ip</c>.
		/// <para><see cref="IPAddress.MapToIPv4"/> alone would turn every real IPv6 address into the IPv4 address of its last four bytes.</para>
		/// </summary>
		private static string? ToIp(IPAddress? address)
		{
			if (address == null)
				return null;
			if (address.AddressFamily != AddressFamily.InterNetworkV6)
				return address.ToString();
			return address.IsIPv4MappedToIPv6 ? address.MapToIPv4().ToString() : new IPAddress(address.GetAddressBytes()).ToString();
		}

		/// <inheritdoc cref="IHttpAdapter.Server"/>
		public Server? Server
		{
			get
			{
				if (_httpContextAccessor?.HttpContext == null)
					return null;

				var ip = ToIp(_httpContextAccessor.HttpContext.Connection.LocalIpAddress);

				var request = _httpContextAccessor.HttpContext.Request;

				return new Server
				{
					Address = ip,
					Ip = ip,
					Domain = request.Host.HasValue ? request.Host.Host : null
				};
			}
		}

		/// <inheritdoc cref="IHttpAdapter.Client"/>
		public Client? Client
		{
			get
			{
				if (_httpContextAccessor?.HttpContext == null)
					return null;

				var ip = ToIp(_httpContextAccessor.HttpContext.Features.Get<IHttpConnectionFeature>()?.RemoteIpAddress);

				return new Client
				{
					Address = ip,
					Ip = ip,
					Bytes = _httpContextAccessor.HttpContext.Request.ContentLength,
					User = User
				};
			}
		}

		/// <inheritdoc cref="IHttpAdapter.User"/>
		public User? User
		{
			get
			{
				if (_httpContextAccessor?.HttpContext == null)
					return null;

				var idClaims = _httpContextAccessor.HttpContext.User.FindAll(ClaimTypes.NameIdentifier);
				var nameClaims = _httpContextAccessor.HttpContext.User.FindAll(ClaimTypes.Name);
				var hashClaims = _httpContextAccessor.HttpContext.User.FindAll(ClaimTypes.Hash);
				var emailClaims = _httpContextAccessor.HttpContext.User.FindAll(ClaimTypes.Email);
				var groupClaims = _httpContextAccessor.HttpContext.User.FindAll(ClaimTypes.GroupSid);

				var groupId = groupClaims?.FirstOrDefault()?.Value;
				var idClaim = idClaims?.FirstOrDefault()?.Value;
				var nameClaim = nameClaims?.FirstOrDefault()?.Value;
				var emailClaim = emailClaims?.FirstOrDefault()?.Value;
				var hashClaim = hashClaims?.FirstOrDefault()?.Value;

				if (groupId == null && nameClaim == null && emailClaim == null && hashClaim == null && idClaim == null)
					return null;

				return new User
				{
					Id = idClaim,
					Name = nameClaim,
					Email = emailClaim,
					Hash = hashClaim,
					Group = groupId != null ? new Group { Id = groupId } : null
				};
			}
		}
	}
}
