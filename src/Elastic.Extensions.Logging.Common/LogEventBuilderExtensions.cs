// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Collections;
using System.Text;
using Elastic.CommonSchema;
using Microsoft.Extensions.Logging;

namespace Elastic.Extensions.Logging.Common;

/// <summary> </summary>
public static class LogEventBuilderExtensions
{
	/// <summary> </summary>
	public static void AddScopeValues(this LogEvent logEvent, IExternalScopeProvider? scopeProvider, ILogEventCreationOptions options) =>
		// static, with the event and the options as the state: nothing is captured, so nothing is allocated for the callback
		scopeProvider?.ForEachScope(static (scope, state) => AddScopeValue(scope, state.LogEvent, state.Options), (LogEvent: logEvent, Options: options));

	private static void AddScopeValue(object? scope, LogEvent logEvent, ILogEventCreationOptions options)
	{
		if (scope is null)
			return;

		logEvent.Labels ??= new Labels();
		logEvent.Scopes ??= new List<string>();

		if (scope is IReadOnlyList<KeyValuePair<string, object>> list)
		{
			// by index: no enumerator, and no copy
			var hasTemplate = false;
			for (var i = 0; i < list.Count && !hasTemplate; i++)
				hasTemplate = list[i].Key == OriginalFormat;
			logEvent.Scopes.Add(ScopeName(scope, hasTemplate, options));

			for (var i = 0; i < list.Count; i++)
				AssignStateOrScopeLabels(logEvent, list[i], options);
			return;
		}

		// not a list: it is read once, into a copy, as it always was (an enumerable need not give the same pairs twice)
		var scopeValues = (scope as IEnumerable<KeyValuePair<string, object>>)?.ToList();
		logEvent.Scopes.Add(ScopeName(scope, scopeValues != null && HasTemplate(scopeValues), options));

		if (scopeValues == null)
			return;

		foreach (var kvp in scopeValues)
			AssignStateOrScopeLabels(logEvent, kvp, options);
	}

	private static bool HasTemplate(List<KeyValuePair<string, object>> values)
	{
		foreach (var kvp in values)
			if (kvp.Key == OriginalFormat)
				return true;
		return false;
	}

	private static string ScopeName(object scope, bool hasTemplate, ILogEventCreationOptions options) =>
		hasTemplate
			? scope.ToString() ?? string.Empty
			: FormatValue(scope, options, 0, scope.GetType().Name);

	/// <summary> </summary>
	public static void AddStateValues<TState>(this LogEvent logEvent, TState state, ILogEventCreationOptions options)
	{
		// the state of a log call is a struct that is a list of pairs: boxed once here, then read by index, without an enumerator
		if (state is IReadOnlyList<KeyValuePair<string, object>> list)
		{
			for (var i = 0; i < list.Count; i++)
				AssignStateOrScopeLabels(logEvent, list[i], options);
			return;
		}

		if (state is not IEnumerable<KeyValuePair<string, object>> stateValues)
			return;

		foreach (var kvp in stateValues)
			AssignStateOrScopeLabels(logEvent, kvp, options);
	}

	private const string OriginalFormat = "{OriginalFormat}";

	private static void AssignStateOrScopeLabels(LogEvent logEvent, KeyValuePair<string, object> kvp, ILogEventCreationOptions options)
	{
		if (kvp.Key == OriginalFormat)
		{
			// we explicitly want this to override, preferring OriginalFormat from current state over scope
			logEvent.MessageTemplate = kvp.Value.ToString();
			return;
		}

		if (IsKnownHttpKey(kvp.Key))
		{
			AssignKnownHttpKeys(logEvent, kvp.Key, FormatValue(kvp.Value, options));
			return;
		}

		// a number stays a number, in the metadata, so that it can be filtered and aggregated; labels are strings, and only these are formatted
		logEvent.AssignEventProperty(kvp.Key, IsNumber(kvp.Value) ? kvp.Value : FormatValue(kvp.Value, options));
	}

	/// <summary> A number that JSON can write as one: not a <c>byte</c>, which is written as hex, and not NaN or an infinity </summary>
	private static bool IsNumber(object? value) =>
		value switch
		{
			sbyte or short or ushort or int or uint or long or ulong or decimal => true,
			double d => !double.IsNaN(d) && !double.IsInfinity(d),
			float f => !float.IsNaN(f) && !float.IsInfinity(f),
			_ => false
		};

	/// <summary> The keys that <see cref="AssignKnownHttpKeys"/> takes: it takes all of them, whatever the value </summary>
	private static bool IsKnownHttpKey(string key) =>
		key is "RequestId" or "RequestPath" or "Protocol" or "Method" or "ContentType" or "ContentLength" or "Scheme" or "Host" or "Path" or "PathBase" or "QueryString";

	private static bool AssignKnownHttpKeys(LogEvent logEvent, string key, object value)
	{
		switch (key)
		{
			case "RequestId" when value is string requestId:
				logEvent.Http ??= new Http();
				logEvent.Http.RequestId = requestId;
				return true;
			case "RequestPath" when value is string path:
				logEvent.Url ??= new Url();
				logEvent.Url.Path = path;
				return true;
			// ReSharper disable once UnusedVariable
			case "Protocol" when value is string protocol:
				// TODO protocol
				//logEvent.Http ??= new Http();
				//logEvent.Http. = requestId;
				return true;
			case "Method" when value is string method:
				logEvent.Http ??= new Http();
				logEvent.Http.RequestMethod = method;
				return true;
			case "ContentType" when value is string contentType:
				logEvent.Http ??= new Http();
				logEvent.Http.RequestMimeType = contentType;
				return true;
			case "ContentLength" when value is string contentLength:
				logEvent.Http ??= new Http();
				logEvent.Http.RequestBytes = long.TryParse(contentLength, out var l) ? l : (long?)null;
				return true;
			case "Scheme" when value is string scheme:
				logEvent.Url ??= new Url();
				logEvent.Url.Scheme = scheme;
				return true;
			case "Host" when value is string host:
				logEvent.Url ??= new Url();
				logEvent.Url.Domain = host;
				return true;
			case "Path":
			case "PathBase":
				//covered by 'RequestPath'
				return true;
			case "QueryString" when value is string qs:
				logEvent.Url ??= new Url();
				logEvent.Url.Query = qs;
				return true;
			default:
				return false;
		}
	}

	private static string FormatValue(object value, ILogEventCreationOptions options, int depth = 0, string? defaultFallback = null)
	{
		switch (value)
		{
			case null:
				return string.Empty;
			case byte b:
				return b.ToString("X2");
			case byte[] bytes:
				var builder = StringBuilderCache.Acquire().Append("0x");
				foreach (var b in bytes)
					builder.Append(b.ToString("X2"));

				return StringBuilderCache.ToStringAndRelease(builder);
			case DateTime dateTime:
				if (dateTime.TimeOfDay.Equals(TimeSpan.Zero))
					return dateTime.ToString("yyyy'-'MM'-'dd");

				return dateTime.ToString("o");
			case DateTimeOffset dateTimeOffset:
				return dateTimeOffset.ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss.ffffffzzz");
			case string s:
				// since 'string' implements IEnumerable, special case it
				return s;
			default:
				// need to special case dictionary before IEnumerable
				if (depth < 1 && value is IDictionary<string, object> dictionary)
					return FormatStringDictionary(dictionary, depth, options);

				// if the value implements IEnumerable, build a comma separated string
				if (depth < 1 && value is IEnumerable enumerable)
					return FormatEnumerable(enumerable, depth, options);

				return defaultFallback ?? value.ToString() ?? string.Empty;
		}
	}

	private static string FormatEnumerable(IEnumerable enumerable, int depth, ILogEventCreationOptions options)
	{
		var stringBuilder = StringBuilderCache.Acquire();

		// The standard array.ToString() isn't very interesting, so render the elements
		depth = depth + 1;
		var index = 0;
		foreach (var item in enumerable)
		{
			if (index > 0)
				stringBuilder.Append(options.ListSeparator);

			var value = FormatValue(item, options, depth);
			stringBuilder.Append(value);
			index++;
		}

		return StringBuilderCache.ToStringAndRelease(stringBuilder);
	}

	private static string FormatStringDictionary(IDictionary<string, object> dictionary, int depth, ILogEventCreationOptions options)
	{
		// The standard dictionary.ToString() isn't very interesting, so render the key-value pairs
		var stringBuilder = StringBuilderCache.Acquire();
		depth = depth + 1;
		var index = 0;
		foreach (var kvp in dictionary)
		{
			if (index > 0)
				stringBuilder.Append(" ");

			WriteName(stringBuilder, kvp.Key);
			stringBuilder.Append('=');
			stringBuilder.Append('"');
			WriteValue(stringBuilder, FormatValue(kvp.Value, options, depth));
			stringBuilder.Append('"');
			index++;
		}

		return StringBuilderCache.ToStringAndRelease(stringBuilder);
	}

	private static void WriteName(StringBuilder stringBuilder, string name)
	{
		foreach (var c in name)
		{
			if (c == ' ')
				stringBuilder.Append('_');
			else if (c == '=')
				stringBuilder.AppendFormat("_x{0:X2}_", (int)c);
			else
				stringBuilder.Append(c);
		}
	}

	private static void WriteValue(StringBuilder stringBuilder, string value)
	{
		foreach (var c in value)
		{
			if (c == '"' || c == '\\')
			{
				stringBuilder.Append('\\');
				stringBuilder.Append(c);
			}
			else
				stringBuilder.Append(c);
		}
	}
}
