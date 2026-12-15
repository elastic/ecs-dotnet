// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable disable
using System;
using System.Collections.Generic;

namespace Elastic.CommonSchema;

public partial class EcsDocument
{
	/// <summary> The fields that a logging integration reads from the log event itself, by their names in ECS and in .NET </summary>
	private static readonly HashSet<string> EventFields = new(StringComparer.OrdinalIgnoreCase)
	{
		"message", "@timestamp", "Timestamp", "log.level", "LogLevel", "ecs.version", "EcsVersion"
	};

	/// <summary>
	/// Sets a named property of a log event, such as a value of a message template, a state or a scope, on the document.
	/// <para>As <see cref="AssignField"/>, which sets the ECS field of that name, except for the fields that are read from the log event itself:
	/// the message, the timestamp, the log level and the ECS version. A property that is named like one of those, <c>{Message}</c> in a template,
	/// is data of the event and must not replace what was read from it, so it is kept as a label (strings and booleans) or in the metadata.</para>
	/// </summary>
	/// <param name="name">The name of the property</param>
	/// <param name="value">The value of the property</param>
	public void AssignEventProperty(string name, object value)
	{
		if (EventFields.Contains(name))
			PropDispatch.SetMetaOrLabel(this, name, value);
		else
			AssignField(name, value);
	}
}
