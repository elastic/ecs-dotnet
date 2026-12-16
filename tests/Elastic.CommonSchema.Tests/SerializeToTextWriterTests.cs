// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Text.Json.Serialization;
using AwesomeAssertions;
using Elastic.CommonSchema.Serialization;
using TUnit.Core;

namespace Elastic.CommonSchema.Tests;

/// <summary>
/// <c>Serialize(TextWriter)</c> writes the characters of <c>Serialize()</c>, without the string: the formatters of the shippers use it.
/// </summary>
public class SerializeToTextWriterTests
{
	private static string Written(EcsDocument document)
	{
		var writer = new StringWriter();
		document.Serialize(writer);
		return writer.ToString();
	}

	private static EcsDocument Typical(string message = "hello world") => new()
	{
		Timestamp = new DateTimeOffset(2026, 12, 16, 10, 11, 12, TimeSpan.Zero),
		Message = message,
		Log = new Log { Level = "Information", Logger = "tests" },
		Host = new Host { Name = "h" },
		Labels = new Labels { ["a"] = "b" },
		Metadata = new MetadataDictionary { ["n"] = 42L, ["s"] = "x" },
		Tags = ["t1", "t2"]
	};

	[Test]
	public void ItIsTheStringOfSerialize()
	{
		foreach (var document in new[] { new EcsDocument(), Typical(), Typical("\"quoted\" \\ \n\t tab") })
			Written(document).Should().Be(document.Serialize());
	}

	[Test]
	public void CharactersOfMoreThanOneByteAreWrittenAsTheyAre()
	{
		// two, three and four bytes per character, the last as a surrogate pair
		var document = Typical("wörld ✓ 日本語 🎉 é́");

		var written = Written(document);

		written.Should().Be(document.Serialize()).And.Contain("日本語", "it is not escaped").And.Contain("\\uD83C\\uDF89", "a surrogate pair is");
	}

	[Test]
	public void ADocumentOfMoreThanTheStartingBufferIsWrittenWhole()
	{
		var document = Typical(string.Concat(Enumerable.Repeat("wörld 🎉 ", 20_000)));
		document.Metadata = new MetadataDictionary();
		for (var i = 0; i < 2_000; i++)
			document.Metadata["key" + i] = new string('é', 50);

		var written = Written(document);

		written.Length.Should().BeGreaterThan(300_000);
		written.Should().Be(document.Serialize());
	}

	[Test]
	public void WhatTheBufferHeldBeforeDoesNotLeak()
	{
		var big = Typical(new string('x', 100_000));
		var small = new EcsDocument { Message = "small" };

		Written(big);

		Written(small).Should().Be(small.Serialize());
		Written(Typical()).Should().Be(Typical().Serialize());
	}

	/// <summary> A writer that serializes another document while it is written to: a thread has one buffer, a nested call must not use it </summary>
	private sealed class ReentrantWriter(EcsDocument inner) : StringWriter
	{
		public string Inner { get; private set; } = "";

		public override void Write(char[] buffer, int index, int count)
		{
			Inner = Written(inner);
			base.Write(buffer, index, count);
		}
	}

	[Test]
	public void ASerializeWhileWritingDoesNotShareTheBuffer()
	{
		var outer = Typical("outer");
		var inner = Typical("inner and longer than the outer " + new string('i', 10_000));
		var writer = new ReentrantWriter(inner);

		outer.Serialize(writer);

		writer.ToString().Should().Be(outer.Serialize());
		writer.Inner.Should().Be(inner.Serialize());
	}

	/// <summary> A document that serializes another one while it is serialized: a converter that writes a document, or logs from a property </summary>
	[JsonConverter(typeof(EcsDocumentJsonConverterFactory))]
	private sealed class NestingDocument : EcsDocument
	{
		public EcsDocument Inner { get; init; } = new();
		public string InnerText { get; private set; } = "";
		public byte[] InnerBytes { get; private set; } = [];

		protected override void WriteAdditionalProperties(Action<string, object> write)
		{
			InnerText = Written(Inner);
			var buffer = new System.Buffers.ArrayBufferWriter<byte>();
			Inner.Serialize(buffer);
			InnerBytes = buffer.WrittenSpan.ToArray();
			write("extra", "value");
		}
	}

	[Test]
	public void ASerializeInsideASerializeDoesNotShareTheBuffers()
	{
		var inner = Typical("inner and longer than the outer " + new string('i', 10_000));
		var outer = new NestingDocument { Inner = inner, Message = "outer", Host = new Host { Name = "h" } };
		var expectedOuter = outer.Serialize();
		var expectedInner = inner.Serialize();

		var text = Written(outer);
		var buffer = new System.Buffers.ArrayBufferWriter<byte>();
		outer.Serialize(buffer);

		text.Should().Be(expectedOuter);
		Encoding.UTF8.GetString(buffer.WrittenSpan.ToArray()).Should().Be(expectedOuter);
		outer.InnerText.Should().Be(expectedInner);
		Encoding.UTF8.GetString(outer.InnerBytes).Should().Be(expectedInner);
	}

	[Test]
	public async Task ThreadsDoNotShareTheBuffer()
	{
		var documents = Enumerable.Range(0, 8).Select(i => Typical(new string((char)('a' + i), 500 + i * 300))).ToArray();

		var results = await Task.WhenAll(documents.Select(d => Task.Run(() =>
		{
			var failures = new List<string>();
			for (var i = 0; i < 2_000; i++)
				if (Written(d) != d.Serialize())
					failures.Add("different");
			return failures.Count;
		})));

		results.Should().OnlyContain(f => f == 0);
	}

	[Test]
	public void ItWritesNoNewLine()
	{
		Written(Typical()).Should().NotEndWith("\n");
	}

	[Test]
	public void AWriterThatIsNullIsRefused()
	{
		var act = () => Typical().Serialize((TextWriter)null);
		act.Should().Throw<ArgumentNullException>();
	}
}
