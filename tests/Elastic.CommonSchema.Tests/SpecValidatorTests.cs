// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using AwesomeAssertions;
using TUnit.Core;
using SpecCheck = Elastic.CommonSchema.Tests.Specs.Spec;

namespace Elastic.CommonSchema.Tests
{
	/// <summary>
	/// The check the shippers' tests run on every log event they write. It must accept a document that conforms to the ecs-logging
	/// spec and reject each way of not conforming: a check that accepts everything makes the shippers' tests pass vacuously.
	/// </summary>
	public class SpecValidatorTests
	{
		private const string Valid = """{"@timestamp":"2016-05-23T08:05:34.853Z","log.level":"info","message":"hello","ecs.version":"1.6.0"}""";

		private static void Rejects(string json) => ((Action)(() => SpecCheck.Validate(json))).Should().Throw<Exception>();

		[Test]
		public void AcceptsAConformingDocument() => SpecCheck.Validate(Valid);

		[Test]
		public void AcceptsTheOptionalFields() => SpecCheck.Validate(
			"""{"@timestamp":"2016-05-23T08:05:34.853Z","log.level":"info","message":"hello","ecs.version":"1.6.0","labels":{"a":"b"},"service":{"name":"svc"},"error":{"message":"m"}}""");

		[Test]
		public void AStringThatLooksLikeADateIsStillAString() => SpecCheck.Validate(
			"""{"@timestamp":"2016-05-23T08:05:34.853Z","log.level":"info","message":"2016-05-23T08:05:34.853Z","ecs.version":"1.6.0","labels":{"when":"2016-05-23T08:05:34.853Z"}}""");

		[Test]
		[Arguments("""{"log.level":"info","message":"hello","ecs.version":"1.6.0"}""")] // no @timestamp
		[Arguments("""{"@timestamp":null,"log.level":"info","message":"hello","ecs.version":"1.6.0"}""")] // a null is not a timestamp
		[Arguments("""{"@timestamp":"yesterday","log.level":"info","message":"hello","ecs.version":"1.6.0"}""")] // not a date
		[Arguments("""{"@timestamp":1464014734853,"log.level":"info","message":"hello","ecs.version":"1.6.0"}""")] // a number is not a datetime
		[Arguments("""{"@timestamp":"2016-05-23T08:05:34.853Z","message":"hello","ecs.version":"1.6.0"}""")] // no log.level
		[Arguments("""{"@timestamp":"2016-05-23T08:05:34.853Z","log":{"level":"info"},"message":"hello","ecs.version":"1.6.0"}""")] // log.level must be a top level property
		[Arguments("""{"@timestamp":"2016-05-23T08:05:34.853Z","log.level":"info","message":"hello"}""")] // no ecs.version
		[Arguments("""{"@timestamp":"2016-05-23T08:05:34.853Z","log.level":5,"message":"hello","ecs.version":"1.6.0"}""")] // log.level is a string
		[Arguments("""{"@timestamp":"2016-05-23T08:05:34.853Z","log.level":"info","message":5,"ecs.version":"1.6.0"}""")] // message is a string
		[Arguments("""{"@timestamp":"2016-05-23T08:05:34.853Z","log.level":"info","message":"hello","ecs.version":"1.6.0","labels":{"a":1}}""")] // labels hold strings
		[Arguments("""{"@timestamp":"2016-05-23T08:05:34.853Z","log.level":"info","message":"hello","ecs.version":"1.6.0","labels":"a"}""")] // labels is an object
		public void RejectsADocumentThatDoesNotConform(string json) => Rejects(json);

		[Test]
		[Arguments("""{"log.level":"info","@timestamp":"2016-05-23T08:05:34.853Z","message":"hello","ecs.version":"1.6.0"}""")] // @timestamp is first
		[Arguments("""{"@timestamp":"2016-05-23T08:05:34.853Z","message":"hello","log.level":"info","ecs.version":"1.6.0"}""")] // log.level is second
		public void RejectsAFieldThatIsNotAtItsIndex(string json) => Rejects(json);

		[Test]
		public void RejectsJsonThatIsNotJson() => Rejects("""{"@timestamp":""");
	}
}
