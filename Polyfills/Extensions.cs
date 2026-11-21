// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.Numerics;
using System.Text;

namespace System.Drawing;

/// <summary>
/// The instance members of .NET that .NET Framework lacks, as extension methods with the same signatures: the code of
/// SDM calls them as on .NET.
/// </summary>
internal static class Extensions
{
	/// <summary>Returns the point as a vector (<c>PointF.ToVector2</c>).</summary>
	/// <param name="point">The point.</param>
	/// <returns>The vector.</returns>
	public static Vector2 ToVector2(this PointF point) => new(point.X, point.Y);

	/// <summary>Adds a key and value if the key is not present (<c>Dictionary.TryAdd</c>).</summary>
	/// <typeparam name="TKey">The key type.</typeparam>
	/// <typeparam name="TValue">The value type.</typeparam>
	/// <param name="dictionary">The dictionary.</param>
	/// <param name="key">The key.</param>
	/// <param name="value">The value.</param>
	/// <returns><see langword="true"/> when added.</returns>
	public static bool TryAdd<TKey, TValue>(this Dictionary<TKey, TValue> dictionary, TKey key, TValue value)
		where TKey : notnull
	{
		if (dictionary.ContainsKey(key))
		{
			return false;
		}

		dictionary.Add(key, value);
		return true;
	}

	/// <summary>Sorts the elements in ascending order (<c>Enumerable.Order</c>).</summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="source">The elements.</param>
	/// <returns>The sorted elements.</returns>
	public static IOrderedEnumerable<T> Order<T>(this IEnumerable<T> source) => source.OrderBy(static x => x);

	/// <summary>Returns the length of the common prefix of two spans.</summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="span">The first span.</param>
	/// <param name="other">The second span.</param>
	/// <returns>The number of equal leading elements.</returns>
	public static int CommonPrefixLength<T>(this ReadOnlySpan<T> span, ReadOnlySpan<T> other)
		where T : IEquatable<T>
	{
		int n = Math.Min(span.Length, other.Length);
		for (int i = 0; i < n; i++)
		{
			if (!span[i].Equals(other[i]))
			{
				return i;
			}
		}

		return n;
	}

	/// <summary>Returns the length of the common prefix of two spans.</summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="span">The first span.</param>
	/// <param name="other">The second span.</param>
	/// <returns>The number of equal leading elements.</returns>
	public static int CommonPrefixLength<T>(this Span<T> span, ReadOnlySpan<T> other)
		where T : IEquatable<T>
		=> ((ReadOnlySpan<T>)span).CommonPrefixLength(other);

	/// <summary>Returns the index of the first element that is not <paramref name="value"/>, or -1.</summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="span">The span.</param>
	/// <param name="value">The value to skip.</param>
	/// <returns>The index, or -1.</returns>
	public static int IndexOfAnyExcept<T>(this ReadOnlySpan<T> span, T value)
		where T : IEquatable<T>
	{
		for (int i = 0; i < span.Length; i++)
		{
			if (!span[i].Equals(value))
			{
				return i;
			}
		}

		return -1;
	}

	/// <summary>Returns the index of the first element that is not <paramref name="value"/>, or -1.</summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="span">The span.</param>
	/// <param name="value">The value to skip.</param>
	/// <returns>The index, or -1.</returns>
	public static int IndexOfAnyExcept<T>(this Span<T> span, T value)
		where T : IEquatable<T>
		=> ((ReadOnlySpan<T>)span).IndexOfAnyExcept(value);

	/// <summary>Returns the index of the last element that is not <paramref name="value"/>, or -1.</summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="span">The span.</param>
	/// <param name="value">The value to skip.</param>
	/// <returns>The index, or -1.</returns>
	public static int LastIndexOfAnyExcept<T>(this ReadOnlySpan<T> span, T value)
		where T : IEquatable<T>
	{
		for (int i = span.Length - 1; i >= 0; i--)
		{
			if (!span[i].Equals(value))
			{
				return i;
			}
		}

		return -1;
	}

	/// <summary>Adds bytes to the hash (<c>HashCode.AddBytes</c>), four at a time.</summary>
	/// <param name="hash">The hash.</param>
	/// <param name="value">The bytes.</param>
	public static void AddBytes(ref this HashCode hash, ReadOnlySpan<byte> value)
	{
		int i = 0;
		for (; i + 4 <= value.Length; i += 4)
		{
			hash.Add(System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(value.Slice(i)));
		}

		for (; i < value.Length; i++)
		{
			hash.Add(value[i]);
		}
	}

	/// <summary>Returns the index of <paramref name="value"/> in <paramref name="text"/>, or -1.</summary>
	/// <param name="text">The string.</param>
	/// <param name="value">The character.</param>
	/// <param name="comparison">The comparison.</param>
	/// <returns>The index, or -1.</returns>
	public static int IndexOf(this string text, char value, StringComparison comparison)
		=> comparison == StringComparison.Ordinal ? text.IndexOf(value) : text.IndexOf(value.ToString(), comparison);

	/// <summary>Decodes bytes to a string.</summary>
	/// <param name="encoding">The encoding.</param>
	/// <param name="bytes">The bytes.</param>
	/// <returns>The string.</returns>
	public static unsafe string GetString(this Encoding encoding, ReadOnlySpan<byte> bytes)
	{
		if (bytes.IsEmpty)
		{
			return string.Empty;
		}

		fixed (byte* p = bytes)
		{
			return encoding.GetString(p, bytes.Length);
		}
	}

	/// <summary>Encodes characters into a span.</summary>
	/// <param name="encoding">The encoding.</param>
	/// <param name="chars">The characters.</param>
	/// <param name="bytes">The destination.</param>
	/// <returns>The number of bytes written.</returns>
	public static unsafe int GetBytes(this Encoding encoding, ReadOnlySpan<char> chars, Span<byte> bytes)
	{
		fixed (char* c = chars)
		{
			fixed (byte* b = bytes)
			{
				// A non-null pointer for empty spans, which the pointer overload requires.
				char dummyChar = '\0';
				byte dummyByte = 0;
				return encoding.GetBytes(chars.IsEmpty ? &dummyChar : c, chars.Length, bytes.IsEmpty ? &dummyByte : b, bytes.Length);
			}
		}
	}

	/// <summary>Encodes a string into a span.</summary>
	/// <param name="encoding">The encoding.</param>
	/// <param name="chars">The string.</param>
	/// <param name="bytes">The destination.</param>
	/// <returns>The number of bytes written.</returns>
	public static int GetBytes(this Encoding encoding, string chars, Span<byte> bytes) => encoding.GetBytes(chars.AsSpan(), bytes);

	/// <summary>Decodes bytes into a span of characters.</summary>
	/// <param name="decoder">The decoder.</param>
	/// <param name="bytes">The bytes.</param>
	/// <param name="chars">The destination.</param>
	/// <param name="flush">Whether to flush the decoder state.</param>
	/// <returns>The number of characters written.</returns>
	public static unsafe int GetChars(this Decoder decoder, ReadOnlySpan<byte> bytes, Span<char> chars, bool flush)
	{
		byte dummyByte = 0;
		char dummyChar = '\0';
		fixed (byte* b = bytes)
		{
			fixed (char* c = chars)
			{
				return decoder.GetChars(bytes.IsEmpty ? &dummyByte : b, bytes.Length, chars.IsEmpty ? &dummyChar : c, chars.Length, flush);
			}
		}
	}

	/// <summary>Writes bytes to a stream.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="buffer">The bytes.</param>
	public static void Write(this Stream stream, ReadOnlySpan<byte> buffer)
	{
		if (stream is MemoryStream memory && memory.TryGetBuffer(out ArraySegment<byte> _))
		{
			// Grow the stream once, then copy into its buffer.
			long position = memory.Position;
			long end = position + buffer.Length;
			if (end > memory.Length)
			{
				memory.SetLength(end);
			}

			memory.TryGetBuffer(out ArraySegment<byte> segment);
			buffer.CopyTo(segment.Array.AsSpan(segment.Offset + (int)position));
			memory.Position = end;
			return;
		}

		byte[] array = ArrayPool<byte>.Shared.Rent(Math.Min(buffer.Length, 81920));
		try
		{
			while (!buffer.IsEmpty)
			{
				int n = Math.Min(buffer.Length, array.Length);
				buffer.Slice(0, n).CopyTo(array);
				stream.Write(array, 0, n);
				buffer = buffer.Slice(n);
			}
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(array);
		}
	}

	/// <summary>Reads bytes from a stream.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="buffer">The destination.</param>
	/// <returns>The number of bytes read, 0 at the end of the stream.</returns>
	public static int Read(this Stream stream, Span<byte> buffer)
	{
		if (buffer.IsEmpty)
		{
			return 0;
		}

		byte[] array = ArrayPool<byte>.Shared.Rent(buffer.Length);
		try
		{
			int n = stream.Read(array, 0, buffer.Length);
			array.AsSpan(0, n).CopyTo(buffer);
			return n;
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(array);
		}
	}

	/// <summary>Reads exactly <c>buffer.Length</c> bytes; throws <see cref="EndOfStreamException"/> when the stream ends first.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="buffer">The destination.</param>
	public static void ReadExactly(this Stream stream, Span<byte> buffer)
	{
		while (!buffer.IsEmpty)
		{
			int n = stream.Read(buffer);
			if (n <= 0)
			{
				throw new EndOfStreamException();
			}

			buffer = buffer.Slice(n);
		}
	}

	/// <summary>Writes bytes to a binary writer.</summary>
	/// <param name="writer">The writer.</param>
	/// <param name="buffer">The bytes.</param>
	public static void Write(this BinaryWriter writer, ReadOnlySpan<byte> buffer) => writer.Write(buffer.ToArray());
}
