// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Elastic.CommonSchema.Serialization;
using static Elastic.CommonSchema.Serialization.EcsJsonConfiguration;

namespace Elastic.CommonSchema
{
	[JsonConverter(typeof(EcsDocumentJsonConverterFactory))]
	public partial class EcsDocument
	{
		/// <summary>
		/// If implemented in a subclass, this allows you to hook into <see cref="EcsDocumentJsonConverter"/>
		/// and make it aware of properties on a subclass of <see cref="EcsDocument"/>.
		/// If <paramref name="propertyName"/> is known, set <paramref name="type"/> to the correct type and return true.
		/// </summary>
		/// <param name="propertyName">The additional property that <see cref="EcsDocumentJsonConverter"/> encountered</param>
		/// <param name="type">Set this to the type you wish to deserialize to</param>
		/// <returns>Return true if <paramref name="propertyName"/> is handled</returns>
		// ReSharper disable once UnusedParameter.Global
		protected internal virtual bool TryRead(string propertyName, out Type? type)
		{
			type = null;
			return false;
		}

		/// <summary>
		/// If <see cref="TryRead"/> returns <c>true</c> this will be called with the deserialized <paramref name="value"/>
		/// </summary>
		/// <param name="propertyName">The additional property <see cref="EcsDocumentJsonConverter"/> encountered</param>
		/// <param name="value">The deserialized boxed value you will have to manually unbox to the type that <see cref="TryRead"/> set</param>
		/// <returns></returns>
		// ReSharper disable UnusedParameter.Global
		protected internal virtual bool ReceiveProperty(string propertyName, object value) => false;
		// ReSharper restore UnusedParameter.Global

		/// <summary>
		/// Write any additional properties in your subclass during <see cref="EcsDocumentJsonConverter"/> serialization.
		/// </summary>
		/// <param name="write">An action taking a <c>property name</c> and <c>boxed value</c> to write to the output</param>
		// ReSharper disable once UnusedParameter.Global
		protected internal virtual void WriteAdditionalProperties(Action<string, object> write) { }

		// ReSharper disable once UnusedMember.Global
		/// <summary> Deserialize json string to <see cref="EcsDocument"/> </summary>
		public static EcsDocument? Deserialize(string json) => EcsSerializerFactory<EcsDocument>.Deserialize(json);

		// ReSharper disable once UnusedMember.Global
		/// <summary> Deserialize readonly span of bytes to <see cref="EcsDocument"/> </summary>
		public static EcsDocument? Deserialize(ReadOnlySpan<byte> json) => EcsSerializerFactory<EcsDocument>.Deserialize(json);

		// ReSharper disable once UnusedMember.Global
		/// <summary> Deserialize stream to <see cref="EcsDocument"/> </summary>
		public static EcsDocument? Deserialize(Stream stream) => EcsSerializerFactory<EcsDocument>.Deserialize(stream);

		// ReSharper disable once UnusedMember.Global
		/// <summary> Asynchronously deserialize a stream to <see cref="EcsDocument"/> </summary>
		public static ValueTask<EcsDocument?> DeserializeAsync(Stream stream, CancellationToken ctx = default) =>
			EcsSerializerFactory<EcsDocument>.DeserializeAsync(stream, ctx);

		/// <summary> Serialize this <see cref="EcsDocument"/> instance to string</summary>
		[UnconditionalSuppressMessage("ReflectionAnalysis", "IL2026:RequiresUnreferencedCode", Justification = "We always provide a static JsonTypeInfoResolver")]
		[UnconditionalSuppressMessage("AotAnalysis", "IL3050:RequiresDynamicCode", Justification = "We always provide a static JsonTypeInfoResolver")]
		public string Serialize() => JsonSerializer.Serialize(this, GetType(), SerializerOptions);

		// ReSharper disable once UnusedMember.Global
		/// <summary> Serialize this <see cref="EcsDocument"/> instance to utf8 bytes</summary>
		[UnconditionalSuppressMessage("ReflectionAnalysis", "IL2026:RequiresUnreferencedCode", Justification = "We always provide a static JsonTypeInfoResolver")]
		[UnconditionalSuppressMessage("AotAnalysis", "IL3050:RequiresDynamicCode", Justification = "We always provide a static JsonTypeInfoResolver")]
		public byte[] SerializeToUtf8Bytes() => JsonSerializer.SerializeToUtf8Bytes(this, GetType(), SerializerOptions);

		private static readonly ReusableUtf8JsonWriter ReusableJsonWriter = new();

		// ReSharper disable once UnusedMethodReturnValue.Global
		/// <summary> Serialize this <see cref="EcsDocument"/> instance to a StringBuilder</summary>
		public StringBuilder Serialize(StringBuilder stringBuilder)
		{
			using var reusableWriter = ReusableJsonWriter.AllocateJsonWriter(stringBuilder);
			reusableWriter.Serialize(this);
			return stringBuilder;
		}

		// ReSharper disable once UnusedMember.Global
		/// <summary> Serialize this <see cref="EcsDocument"/> instance to a Stream</summary>
		[UnconditionalSuppressMessage("ReflectionAnalysis", "IL2026:RequiresUnreferencedCode", Justification = "We always provide a static JsonTypeInfoResolver")]
		[UnconditionalSuppressMessage("AotAnalysis", "IL3050:RequiresDynamicCode", Justification = "We always provide a static JsonTypeInfoResolver")]
		public void Serialize(Stream stream)
		{
			using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
			{
				Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
				Indented = false
			});
			JsonSerializer.Serialize(writer, this, SerializerOptions);
		}

		[UnconditionalSuppressMessage("ReflectionAnalysis", "IL2026:RequiresUnreferencedCode", Justification = "We always provide a static JsonTypeInfoResolver")]
		[UnconditionalSuppressMessage("AotAnalysis", "IL3050:RequiresDynamicCode", Justification = "We always provide a static JsonTypeInfoResolver")]
		internal void Serialize(Utf8JsonWriter writer) => JsonSerializer.Serialize(writer, this, SerializerOptions);

		private static readonly JsonWriterOptions BufferWriterOptions = new() { Encoder = SerializerOptions.Encoder, Indented = false };

		[ThreadStatic]
		private static Utf8JsonWriter? _bufferWriter;

		/// <summary>
		/// Serialize this <see cref="EcsDocument"/> instance straight into <paramref name="buffer"/>. The bytes are those of
		/// <see cref="SerializeToUtf8Bytes"/>, without the array and the copy, and the <see cref="Utf8JsonWriter"/> is reused per thread.
		/// </summary>
		[UnconditionalSuppressMessage("ReflectionAnalysis", "IL2026:RequiresUnreferencedCode", Justification = "We always provide a static JsonTypeInfoResolver")]
		[UnconditionalSuppressMessage("AotAnalysis", "IL3050:RequiresDynamicCode", Justification = "We always provide a static JsonTypeInfoResolver")]
		public void Serialize(IBufferWriter<byte> buffer)
		{
			if (buffer is null)
				throw new ArgumentNullException(nameof(buffer));

			// taken while it is in use: a serialization inside this one (a converter that writes another document) gets a writer of its own
			var writer = _bufferWriter;
			_bufferWriter = null;
			if (writer is null)
				writer = new Utf8JsonWriter(buffer, BufferWriterOptions);
			else
				writer.Reset(buffer);

			try
			{
				JsonSerializer.Serialize(writer, this, GetType(), SerializerOptions);
				writer.Flush();
			}
			finally
			{
				// a thread static must not keep the buffer of the last request alive
				writer.Reset(DiscardBuffer.Instance);
				_bufferWriter = writer;
			}
		}

		/// <summary>
		/// Serialize this <see cref="EcsDocument"/> instance to <paramref name="writer"/>: the characters of <see cref="Serialize()"/>, without the string.
		/// The JSON is written to a buffer that is kept per thread, and decoded into one pooled array for a single call to the writer.
		/// <para>It writes only the document: no new line.</para>
		/// </summary>
		public void Serialize(TextWriter writer)
		{
			if (writer is null)
				throw new ArgumentNullException(nameof(writer));

			var buffer = PooledBufferWriter.Rent();
			char[]? chars = null;
			try
			{
				Serialize(buffer);
				chars = ArrayPool<char>.Shared.Rent(Encoding.UTF8.GetMaxCharCount(buffer.WrittenCount));
				var count = Encoding.UTF8.GetChars(buffer.Array, 0, buffer.WrittenCount, chars, 0);
				writer.Write(chars, 0, count);
			}
			finally
			{
				if (chars is not null)
					ArrayPool<char>.Shared.Return(chars);
				PooledBufferWriter.Return(buffer);
			}
		}

		private sealed class DiscardBuffer : IBufferWriter<byte>
		{
			public static readonly DiscardBuffer Instance = new();
			private readonly byte[] _scratch = new byte[256];

			public void Advance(int count) { }
			public Memory<byte> GetMemory(int sizeHint = 0) => _scratch;
			public Span<byte> GetSpan(int sizeHint = 0) => _scratch;
		}

		/// <summary> Serialize this <see cref="EcsDocument"/> instance to a Stream asynchronously</summary>
		[UnconditionalSuppressMessage("ReflectionAnalysis", "IL2026:RequiresUnreferencedCode", Justification = "We always provide a static JsonTypeInfoResolver")]
		[UnconditionalSuppressMessage("AotAnalysis", "IL3050:RequiresDynamicCode", Justification = "We always provide a static JsonTypeInfoResolver")]
		public Task SerializeAsync(Stream stream, CancellationToken ctx = default) =>
			JsonSerializer.SerializeAsync(stream, this, GetType(), SerializerOptions, ctx);
	}
}
