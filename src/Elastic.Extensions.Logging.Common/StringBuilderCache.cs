// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text;

namespace Elastic.Extensions.Logging.Common;

/// <summary>
/// A <see cref="StringBuilder"/> that a thread keeps for the next string it builds (#506). One is taken while it is in use, so a use inside a use gets a builder of its own.
/// </summary>
internal static class StringBuilderCache
{
	private const int MaxRetainedCapacity = 1024;

	[ThreadStatic]
	private static StringBuilder? _cached;

	public static StringBuilder Acquire()
	{
		var builder = _cached;
		if (builder is null)
			return new StringBuilder();
		_cached = null;
		builder.Clear();
		return builder;
	}

	/// <summary> The string of the builder, which goes back to the thread unless it grew large </summary>
	public static string ToStringAndRelease(StringBuilder builder)
	{
		var result = builder.ToString();
		if (builder.Capacity <= MaxRetainedCapacity)
			_cached = builder;
		return result;
	}
}
