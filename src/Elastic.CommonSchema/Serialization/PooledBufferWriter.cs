// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Buffers;

namespace Elastic.CommonSchema.Serialization;

/// <summary> A growing byte buffer that a thread keeps and reuses, for the JSON of one document at a time </summary>
internal sealed class PooledBufferWriter : IBufferWriter<byte>
{
	// a buffer that grew for one huge document is not kept
	private const int MaxRetainedCapacity = 1024 * 1024;

	[ThreadStatic]
	private static PooledBufferWriter? _cached;

	private byte[] _buffer = new byte[4 * 1024];

	public int WrittenCount { get; private set; }

	/// <summary> The bytes written: <c>[0, WrittenCount)</c> </summary>
	public byte[] Array => _buffer;

	/// <summary> The buffer of this thread. Give it back with <see cref="Return"/>; while it is out, a nested call gets a buffer of its own </summary>
	public static PooledBufferWriter Rent()
	{
		var writer = _cached;
		_cached = null;
		if (writer is null)
			return new PooledBufferWriter();
		writer.WrittenCount = 0;
		return writer;
	}

	public static void Return(PooledBufferWriter writer)
	{
		if (writer._buffer.Length <= MaxRetainedCapacity)
			_cached = writer;
	}

	public void Advance(int count) => WrittenCount += count;

	public Memory<byte> GetMemory(int sizeHint = 0)
	{
		Ensure(sizeHint);
		return _buffer.AsMemory(WrittenCount);
	}

	public Span<byte> GetSpan(int sizeHint = 0)
	{
		Ensure(sizeHint);
		return _buffer.AsSpan(WrittenCount);
	}

	private void Ensure(int sizeHint)
	{
		if (sizeHint < 1)
			sizeHint = 1;
		if (_buffer.Length - WrittenCount >= sizeHint)
			return;
		var size = Math.Max(_buffer.Length * 2, WrittenCount + sizeHint);
		System.Array.Resize(ref _buffer, size);
	}
}
