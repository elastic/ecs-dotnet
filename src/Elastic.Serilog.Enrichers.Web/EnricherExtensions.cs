// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using Microsoft.AspNetCore.Http;
using Serilog;
using Serilog.Configuration;

namespace Elastic.Serilog.Enrichers.Web;

/// <summary>
/// <see cref="LoggerEnrichmentConfiguration"/> Extensions to register ECS enrichers
/// </summary>
public static class EnricherExtensions
{
	/// <summary>Include current HTTP context data on any ECS document created</summary>
	/// <param name="enrichmentConfiguration">Logger enrichment configuration.</param>
	/// <param name="httpContextAccessor"></param>
	/// <returns>Configuration object allowing method chaining.</returns>
	public static LoggerConfiguration WithEcsHttpContext(this LoggerEnrichmentConfiguration enrichmentConfiguration, IHttpContextAccessor httpContextAccessor)
	{
		if (enrichmentConfiguration == null)
			throw new ArgumentNullException(nameof(enrichmentConfiguration));
		return enrichmentConfiguration.With(new HttpContextEnricher(httpContextAccessor));
	}
}
