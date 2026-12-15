// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Linq;
using System.Reflection;
using AwesomeAssertions;
using TUnit.Core;

namespace Elastic.CommonSchema.Tests;

public class EcsDocumentOverlayTests
{
	private static PropertyInfo[] TopLevelProperties() =>
		typeof(EcsDocument).GetProperties(BindingFlags.Public | BindingFlags.Instance)
			.Where(p => p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0)
			.ToArray();

	private static object ValueFor(Type type)
	{
		var t = Nullable.GetUnderlyingType(type) ?? type;
		if (t == typeof(string)) return "value";
		if (t.IsArray) return Array.CreateInstance(t.GetElementType()!, 1);
		if (t == typeof(DateTimeOffset)) return new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.Zero);
		return Activator.CreateInstance(t)!;
	}

	/// <summary>
	/// <c>OverlayWith</c> is generated from the ECS specification: a top level field that the specification adds
	/// is copied by it, or this test fails, so it cannot fall out of step with <see cref="EcsDocument"/>.
	/// </summary>
	[Test]
	public void OverlayCopiesEveryTopLevelFieldOfTheDocument()
	{
		var properties = TopLevelProperties();
		properties.Should().HaveCountGreaterThan(40);

		var prepared = new EcsDocument();
		foreach (var p in properties)
			p.SetValue(prepared, ValueFor(p.PropertyType));

		var target = new EcsDocument();
		target.OverlayWith(prepared);

		foreach (var p in properties)
			p.GetValue(target).Should().Be(p.GetValue(prepared), $"{p.Name} is copied by OverlayWith");
	}

	[Test]
	public void OverlayLeavesWhatThePreparedDocumentDoesNotSet()
	{
		var properties = TopLevelProperties();
		var target = new EcsDocument();
		foreach (var p in properties)
			p.SetValue(target, ValueFor(p.PropertyType));
		var before = properties.ToDictionary(p => p.Name, p => p.GetValue(target));

		target.OverlayWith(new EcsDocument());

		foreach (var p in properties)
			p.GetValue(target).Should().Be(before[p.Name], $"{p.Name} is kept when the prepared document has none");
	}
}
