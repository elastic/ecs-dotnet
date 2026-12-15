// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using TUnit.Core;
using NLog;

namespace Elastic.CommonSchema.NLog.Tests
{
	public class MessageTests : LogTestsBase
	{
		public MessageTests() : base() { }

		[Test]
		public void SeesMessage() => TestLogger((logger, getLogEvents) =>
		{
			logger.Info("My log message!");

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Message.Should().Be("My log message!");
		});

		[Test]
		public void SeesMessageWithProp() => TestLogger((logger, getLogEvents) =>
		{
			logger.Info("Info {ValueX} {SomeY} {NotX}", "X", 2.2, 42);

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Message.Should().Be("Info X 2.2 42");
			info.Labels.Should().ContainKey("ValueX");
			info.Metadata.Should().ContainKey("SomeY");
			info.Metadata.Should().NotContainKey("NotX");
			info.Labels.Should().NotContainKey("NotX");

			var x = info.Labels["ValueX"];
			x.Should().NotBeNull().And.Be("X");

			var y = info.Metadata["SomeY"] as double?;
			y.Should().HaveValue().And.Be(2.2);
		});

		[Test]
		public void SeesMessageWithSpecialDoubles() => TestLogger((logger, getLogEvents) =>
		{
			logger.Info("Info {ValueX} {SomeY} {NotX}", double.NaN, double.NegativeInfinity, "X");

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Message.Should().Be("Info NaN -Infinity X");
			info.Metadata.Should().ContainKey("ValueX");
			info.Metadata.Should().ContainKey("SomeY");

			var x = info.Metadata["ValueX"] as string;
			x.Should().Be("NaN");
			var y = info.Metadata["SomeY"] as string;
			y.Should().Be("-Infinity");
		});

		[Test]
		public void ANamedPropertyDoesNotOverwriteTheFieldsOfTheEvent() => TestLogger((logger, getLogEvents) =>
		{
			var then = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
			logger.Info("Info {Message} {Timestamp} {LogLevel} {EcsVersion}", "X", then, "Loud", "0.1");

			var ecsEvents = ToEcsEvents(getLogEvents());

			var (_, info) = ecsEvents.Single();
			info.Message.Should().StartWith("Info X ").And.EndWith(" Loud 0.1");
			info.Timestamp.Should().NotBe(new DateTimeOffset(then));
			info.Log.Level.Should().Be("Info");
			info.Ecs.Version.Should().NotBe("0.1");
			info.Labels.Should().Contain("Message", "X").And.Contain("LogLevel", "Loud").And.Contain("EcsVersion", "0.1");
			info.Metadata.Should().ContainKey("Timestamp");
		});

		[Test]
		public void TheLayoutDoesNotSetTheAgentByDefault() => TestLogger((logger, getLogEvents) =>
		{
			logger.Info("Info");

			var (_, info) = ToEcsEvents(getLogEvents()).Single();

			// whatever collects the events adds its own agent; this library is not the agent
			info.Agent.Should().BeNull();
		});

		[Test]
		public void SeesMessageWithSafeProp() => TestLogger((logger, getLogEvents) =>
		{
			logger.Info("Info {@SafeValue}", new NiceObject { ValueX = "X", SomeY = 2.2 });

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Message.Should().Be("Info {\"ValueX\":\"X\", \"SomeY\":2.2}");
			info.Metadata.Should().ContainKey("SafeValue");

			var x = info.Metadata["SafeValue"] as Dictionary<string, object>;
			x.Should().NotBeNull().And.NotBeEmpty();
		});

		[Test]
		public void SeesMessageWithUnsafeProp() => TestLogger((logger, getLogEvents) =>
		{
			logger.Info("Info {UnsafeValue}", new NiceObject{ ValueX = "X", SomeY = 2.2 });

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Message.Should().Be("Info X=X");
			info.Metadata.Should().BeNull();
			info.Labels.Should().NotBeNull();
			info.Labels.Should().ContainKey("UnsafeValue");

			var x = info.Labels["UnsafeValue"];
			x.Should().NotBeNull().And.Be("X=X");
		});

		public class NiceObject
		{
			public string ValueX { get; set; }
			public double SomeY { get; set; }

			public override string ToString() => $"X={ValueX}";
		}

		[Test]
		public void SeesMessageWithStructuredProperty() => TestLogger((logger, getLogEvents) =>
		{
			logger.Info("Info {@SafeValue}", new NiceObject { ValueX = "X", SomeY = 2.2 });

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Message.Should().Be("Info {\"ValueX\":\"X\", \"SomeY\":2.2}");
			info.Metadata.Should().ContainKey("SafeValue");

			var x = info.Metadata["SafeValue"] as Dictionary<string, object>;
			x.Should().NotBeNull().And.NotBeEmpty();
		});

		[Test]
		public void SeesMessageWithStructuredPropAsString() => TestLogger((logger, getLogEvents) =>
		{
			logger.Info("Info {StructuredValue}", new NiceObject { ValueX = "X", SomeY = 2.2 });

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Message.Should().Be("Info X=X");
			info.Metadata.Should().BeNull();
			info.Labels.Should().NotBeNull();
			info.Labels.Should().ContainKey("StructuredValue");

			var x = info.Labels["StructuredValue"];
			x.Should().NotBeNull().And.Be("X=X");
		});

		[Test]
		public void SerializesKnownBadObject() => TestLogger((logger, getLogEvents) =>
		{
			logger.Info("Info {@EvilValue}", new BadObject());

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Message.Should().StartWith("Info {\"TypeProperty");
			info.Metadata.Should().ContainKey("EvilValue");

			var x = info.Metadata["EvilValue"] as Dictionary<string, object>;
			x.Should().NotBeNull().And.NotBeEmpty();
		});

		[Test]
		public void SerializesObjectThatThrowsOnGetter() => TestLogger((logger, getLogEvents) =>
		{
			logger.Info("Info {@EvilValue}", new BadObject(true));

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Message.Should().StartWith("Info {\"TypeProperty");
			info.Metadata.Should().NotContainKey("EvilValue");
			info.Metadata.Should().ContainKey("__failures__");

			var failures = info.Metadata["__failures__"] as List<object>;
			failures.Should().NotBeNull().And.HaveCount(1);
			var failure = failures![0] as MetadataDictionary;
			failure!["reason"].Should().NotBeNull();
			failure["key"].Should().Be("EvilValue");
		});

		private class BadObject
		{
			private readonly bool _throws;
			// public IEnumerable<object> Recursive => new List<object>(new[] { "Hello", (object)this })

			public BadObject() => _throws = false;
			public BadObject(bool @throw) => _throws = @throw;

			// ReSharper disable UnusedMember.Local
			public Type TypeProperty { get; } = typeof(BadObject);

			public System.Reflection.MethodInfo MethodInfoProperty { get; } = typeof(BadObject).GetProperty(nameof(MethodInfoProperty))?.GetMethod;

			public Action DelegateProperty { get; } = () => throw new NotSupportedException();

			public System.Collections.IEqualityComparer ComparerProperty { get; } = StringComparer.OrdinalIgnoreCase;

			public IFormatProvider CultureProperty { get; } = System.Globalization.CultureInfo.InvariantCulture;

			public string EvilProperty => _throws ? throw new NotSupportedException() : "EvilProperty";
			// ReSharper restore UnusedMember.Local
		}

		[Test]
		public void SeesMessageWithException() => TestLogger((logger, getLogEvents) =>
		{
			try
			{
				if (logger != null)
					throw new ArgumentException("Logger Exception");
			}
			catch (Exception ex)
			{
				logger?.Error(ex, "My Exception!");
			}

			var logEvents = getLogEvents();
			logEvents.Should().HaveCount(1);

			var ecsEvents = ToEcsEvents(logEvents);

			var (_, info) = ecsEvents.First();
			info.Log.OriginFunction.Should().Contain(nameof(SeesMessageWithException));
			info.Error.Message.Should().Be("Logger Exception");
			info.Error.Type.Should().Be(typeof(ArgumentException).ToString());
		});

		[Test]
		public void MetadataWithSameKeys() => TestLogger((logger, getLogEvents) =>
		{
			using (ScopeContext.PushProperty("DupKey", "Mdlc"))
			{
				logger.Info("Info {DupKey}", "LoggerArg");

				var logEvents = getLogEvents();
				logEvents.Should().HaveCount(1);

				var ecsEvents = ToEcsEvents(logEvents);

				var (json, info) = ecsEvents.First();

				info.Message.Should().Be("Info LoggerArg");
				info.Labels.Should().Contain("DupKey", "LoggerArg");
				info.Labels.Should().Contain("DupKey_1", "Mdlc");

				var x = info.Labels["DupKey"];
				x.Should().NotBeNull().And.Be("LoggerArg");

				var y = info.Labels["DupKey_1"];
				y.Should().NotBeNull().And.Be("Mdlc");
			}
		});

	}
}
