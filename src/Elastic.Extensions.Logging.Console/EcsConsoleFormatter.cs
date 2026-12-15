// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using Elastic.CommonSchema;
using Elastic.Extensions.Logging.Common;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

namespace Elastic.Extensions.Logging.Console;

/// <summary></summary>
public sealed class EcsConsoleFormatter : ConsoleFormatter, IDisposable
{
	private readonly IDisposable? _optionsReloadToken;
	private EcsConsoleFormatterOptions _options;
	private readonly EcsDocumentCreationCache? _creationCache;

	private static Agent? DefaultAgent { get; } = EcsDocument.CreateAgent(typeof(EcsConsoleFormatter));

	/// <summary></summary>
	public EcsConsoleFormatter(IOptionsMonitor<EcsConsoleFormatterOptions> options) : this(options, null) { }

	/// <summary>
	/// As <see cref="EcsConsoleFormatter(IOptionsMonitor{EcsConsoleFormatterOptions})"/>, with the environment of the host: its <see cref="IHostEnvironment.ApplicationName"/> and
	/// <see cref="IHostEnvironment.EnvironmentName"/> are the <c>service.name</c> and <c>service.environment</c> of the documents, unless OpenTelemetry or Elastic APM settings give them.
	/// The host is optional: without one the defaults apply.
	/// </summary>
	public EcsConsoleFormatter(IOptionsMonitor<EcsConsoleFormatterOptions> options, IHostEnvironment? hostEnvironment) : base("ecs")
	{
		(_optionsReloadToken, _options) = (options.OnChange(ReloadLoggerOptions), options.CurrentValue);
		_creationCache = hostEnvironment is null
			? null
			: new EcsDocumentCreationCache { HostApplicationName = hostEnvironment.ApplicationName, HostEnvironmentName = hostEnvironment.EnvironmentName };
	}

	private void ReloadLoggerOptions(EcsConsoleFormatterOptions options) =>
		_options = options;

	/// <summary></summary>
	public override void Write<TState>(in LogEntry<TState> logEntry, IExternalScopeProvider? scopeProvider, TextWriter textWriter)
	{
		var now = DateTime.UtcNow;
		var message = logEntry.Formatter?.Invoke(logEntry.State, logEntry.Exception);
		if (message is null)
			return;

		var logEvent = EcsDocument.CreateNewWithDefaults<LogEvent>(now, logEntry.Exception, _options, _creationCache);
		var logLevel = logEntry.LogLevel;
		var categoryName = logEntry.Category;
		var eventId = logEntry.EventId;

		logEvent.Message = message;
		logEvent.Log = new Log { Level = logLevel.ToEcsLogLevelString(), Logger = categoryName };
		logEvent.Event = new Event { Action = eventId.Name, Code = eventId.Id.ToString(), Severity = logLevel.ToEcsSeverity() };
		logEvent.Agent = DefaultAgent;

		if (_options.Tags is { Length: > 0 })
			logEvent.Tags = _options.Tags;

		if (_options.IncludeScopes)
			logEvent.AddScopeValues(scopeProvider, _options);

		// These will overwrite any scope values with the same name
		logEvent.AddStateValues(logEntry.State, _options);

		_options.MapCustom?.Invoke(logEvent);

		textWriter.WriteLine(logEvent.Serialize());
	}

	/// <summary></summary>
	public void Dispose() => _optionsReloadToken?.Dispose();
}
