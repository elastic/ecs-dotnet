// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;

namespace Elastic.Extensions.Logging.Console;

/// <summary> Extensions to <see cref="ILoggingBuilder"/> to ease setting up ECS formatted logs to console. </summary>
public static class LoggingBuilderExtensions
{
	/// <summary> Adds ECS output to console output</summary>
	[UnconditionalSuppressMessage("ReflectionAnalysis", "IL2026:RequiresUnreferencedCode", Justification = "Action is not bound")]
	[UnconditionalSuppressMessage("AotAnalysis", "IL3050:RequiresDynamicCode", Justification = "Action is not bound")]
	[UnconditionalSuppressMessage("AotAnalysis", "IL2092:DynamicallyAccessedMemberTypes", Justification = "More concrete then override")]
	public static ILoggingBuilder AddEcsConsole(
		this ILoggingBuilder builder,
		LogLevel stdErrorThreshold = LogLevel.Warning,
		Action<EcsConsoleFormatterOptions>? configure = null
	)
	{
		builder.AddConsole(c =>
		{
			c.FormatterName = "ecs";
			c.LogToStandardErrorThreshold = stdErrorThreshold;
		});
		builder.AddConsoleFormatter<EcsConsoleFormatter, EcsConsoleFormatterOptions>(configure ?? (_ => { }));
		return builder;
	}
}
