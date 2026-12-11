// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text;
using NLog;
using NLog.Config;
using NLog.LayoutRenderers;

namespace Elastic.Apm.NLog;

/// <summary>
/// Provides ElasticApmServiceVersion as special logging variable to render the current Elastic APM Service Version
/// </summary>
[LayoutRenderer(Name)]
[ThreadAgnostic]
public class ApmServiceVersionLayoutRenderer : LayoutRenderer
{
	/// <summary>
	/// ElasticApmServiceVersion - the variable to use to inject into your logs
	/// </summary>
	public const string Name = "ElasticApmServiceVersion";

	/// <inheritdoc cref="LayoutRenderer.Append"/>
	protected override void Append(StringBuilder builder, LogEventInfo logEvent)
	{
		if (!Agent.IsConfigured)
			return;
		builder.Append(Agent.Config.ServiceVersion);
	}
}
