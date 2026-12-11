// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using AwesomeAssertions;
using CsCheck;
using TUnit.Core;

namespace Elastic.CommonSchema.Tests
{
	/// <summary>
	/// <see cref="EcsDocument.Serialize(StringBuilder)"/> against the document it was given, for messages of any length: the JSON is
	/// decoded in chunks, and a character that is split between two chunks must not come out as a replacement character.
	/// </summary>
	public class StringBuilderSerializationProperties
	{
		// every width of UTF-8: one, two, three and four bytes (the last is a surrogate pair in a string)
		private static readonly Gen<string> Unit = Gen.OneOf(Gen.Const("a"), Gen.Const("é"), Gen.Const("日"), Gen.Const("😀"));

		private static readonly Gen<string> Messages = Gen.Int[0, 3000].SelectMany(n => Unit.List[0, n / 2].Select(units => string.Concat(units)));

		private static int Iterations => int.TryParse(System.Environment.GetEnvironmentVariable("CSCHECK_ITERATIONS"), out var n) ? n : 200;

		/// <summary>
		/// The writer behind <see cref="EcsDocument.Serialize(StringBuilder)"/> is cached and handed to one caller at a time; the
		/// others serialize without it. Whatever the interleaving, every thread gets its own message back and no other's.
		/// </summary>
		[Test, Timeout(120_000)]
		public void ThreadsDoNotSeeEachOthersMessages(CancellationToken cancellationToken) =>
			Messages.Array[4].Sample(all =>
			{
				using var start = new Barrier(all.Length);
				var tasks = all.Select(message => Task.Run(() =>
				{
					var document = new EcsDocument { Message = message };
					start.SignalAndWait();
					for (var i = 0; i < 20; i++)
					{
						using var parsed = JsonDocument.Parse(document.Serialize(new StringBuilder()).ToString());
						var written = parsed.RootElement.TryGetProperty("message", out var element) ? element.GetString() : "";
						if (written != message)
							throw new InvalidOperationException($"a thread got another message back: expected {message.Length} characters, got {written?.Length}");
					}
				}, cancellationToken)).ToArray();

				Task.WaitAll(tasks, cancellationToken);
			}, iter: Iterations / 4);

		[Test]
		public void TheMessageSurvivesTheStringBuilder() =>
			Messages.Sample(message =>
			{
				var document = new EcsDocument { Message = message };

				var json = document.Serialize(new StringBuilder()).ToString();

				using var parsed = JsonDocument.Parse(json);
				// an empty message is not written
				var written = parsed.RootElement.TryGetProperty("message", out var element) ? element.GetString() : "";
				written.Should().Be(message);
			}, iter: Iterations);
	}
}
