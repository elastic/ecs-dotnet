// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Buffers;
using System.Linq;
using System.Threading.Tasks;
using CsCheck;
using AwesomeAssertions;
using TUnit.Core;

namespace Elastic.CommonSchema.Tests
{
	/// <summary> Properties of the serialization of an <see cref="EcsDocument"/>, over generated documents </summary>
	public class SerializationProperties
	{
		// characters that JSON has to escape, that are not ASCII, and a surrogate pair, next to the plain ones
		private static readonly Gen<char> Chars = Gen.OneOf(
			Gen.Char.AlphaNumeric,
			Gen.Const(' '), Gen.Const('"'), Gen.Const('\\'), Gen.Const('\n'), Gen.Const('\t'), Gen.Const('\0'), Gen.Const('/'),
			Gen.Const('é'), Gen.Const('日'), Gen.Const('<'), Gen.Const('&')
		);

		private static readonly Gen<string> Text = Gen.OneOf(
			Gen.String[Chars, 0, 24],
			Gen.Const("😀 emoji"),
			Gen.Const("")
		);

		private static readonly Gen<Labels> LabelsGen = Gen.Dictionary(Gen.String[Gen.Char.AlphaNumeric, 1, 8], Text)[0, 5]
			.Select(d =>
			{
				var labels = new Labels();
				foreach (var kv in d)
					labels[kv.Key] = kv.Value;
				return labels;
			});

		private static readonly Gen<DateTimeOffset> Timestamps = Gen.DateTimeOffset;

		private static readonly Gen<EcsDocument> Documents = Gen.Select(
			Timestamps,
			Text,
			Text,
			LabelsGen,
			Gen.String[Gen.Char.AlphaNumeric, 1, 8].Array[0, 4],
			Gen.Int[0, 100],
			(timestamp, message, level, labels, tags, severity) => new EcsDocument
			{
				Timestamp = timestamp,
				Message = message,
				Log = new Log { Level = level, Logger = message },
				Labels = labels,
				Tags = tags,
				Event = new Event { Severity = severity, Code = severity.ToString() },
				Error = severity % 3 == 0 ? new Error { Message = message, Type = level } : null
			}
		);

		private static byte[] Buffered(EcsDocument document)
		{
			var buffer = new ArrayBufferWriter<byte>();
			document.Serialize(buffer);
			return buffer.WrittenSpan.ToArray();
		}

		[Test]
		public void SerializingIntoABufferGivesTheBytesOfSerializeToUtf8Bytes() =>
			Documents.Sample(document => Buffered(document).SequenceEqual(document.SerializeToUtf8Bytes()));

		[Test]
		public void DocumentsInOneBufferFollowEachOtherWithoutChange() =>
			Documents.List[1, 8].Sample(documents =>
			{
				var buffer = new ArrayBufferWriter<byte>();
				foreach (var document in documents)
					document.Serialize(buffer);

				var expected = documents.SelectMany(d => d.SerializeToUtf8Bytes()).ToArray();
				return buffer.WrittenSpan.SequenceEqual(expected);
			});

		[Test]
		public void ThreadsDoNotShareTheirWriter() =>
			Documents.List[2, 16].Sample(documents =>
			{
				var results = new byte[documents.Count][];
				Parallel.For(0, documents.Count, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
				{
					// again and again, so the thread static writer is reused
					for (var round = 0; round < 20; round++)
						results[i] = Buffered(documents[i]);
				});
				return results.Zip(documents, (bytes, document) => bytes.SequenceEqual(document.SerializeToUtf8Bytes())).All(equal => equal);
			});

		[Test]
		public void AFailedWriteDoesNotBreakTheNextOne()
		{
			var document = new EcsDocument { Message = "x" };
			document.Invoking(d => d.Serialize(new ThrowingBuffer())).Should().Throw<InvalidOperationException>();

			Documents.Sample(d => Buffered(d).SequenceEqual(d.SerializeToUtf8Bytes()));
		}

		private sealed class ThrowingBuffer : IBufferWriter<byte>
		{
			public void Advance(int count) { }
			public Memory<byte> GetMemory(int sizeHint = 0) => throw new InvalidOperationException("no room");
			public Span<byte> GetSpan(int sizeHint = 0) => throw new InvalidOperationException("no room");
		}

		[Test]
		public void ADocumentSerializesTheSameAfterARoundTrip() =>
			Documents.Sample(document =>
			{
				var first = document.SerializeToUtf8Bytes();
				var second = EcsDocument.Deserialize(first)!.SerializeToUtf8Bytes();
				return first.SequenceEqual(second);
			});
	}
}
