// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// Bounds-checked big-endian reads used by every table parser. Each read verifies the offset against the span and
/// throws <see cref="InvalidDataException"/> instead of reading out of range.
/// </summary>
internal static class BigEndian
{
	/// <summary>Reads an unsigned byte.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static byte U8(ReadOnlySpan<byte> data, int offset)
	{
		if ((uint)offset >= (uint)data.Length)
		{
			throw Truncated();
		}

		return data[offset];
	}

	/// <summary>Reads an unsigned 16-bit integer.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static ushort U16(ReadOnlySpan<byte> data, int offset)
	{
		if (offset < 0 || offset > data.Length - 2)
		{
			throw Truncated();
		}

		return BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset));
	}

	/// <summary>Reads a signed 16-bit integer.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static short I16(ReadOnlySpan<byte> data, int offset) => (short)U16(data, offset);

	/// <summary>Reads an unsigned 24-bit integer.</summary>
	public static int U24(ReadOnlySpan<byte> data, int offset)
	{
		if (offset < 0 || offset > data.Length - 3)
		{
			throw Truncated();
		}

		return (data[offset] << 16) | (data[offset + 1] << 8) | data[offset + 2];
	}

	/// <summary>Reads an unsigned 32-bit integer.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint U32(ReadOnlySpan<byte> data, int offset)
	{
		if (offset < 0 || offset > data.Length - 4)
		{
			throw Truncated();
		}

		return BinaryPrimitives.ReadUInt32BigEndian(data.Slice(offset));
	}

	/// <summary>Reads a signed 32-bit integer.</summary>
	public static int I32(ReadOnlySpan<byte> data, int offset) => (int)U32(data, offset);

	/// <summary>Reads a 32-bit offset and returns it as a non-negative <see cref="int"/>, or throws.</summary>
	public static int Offset32(ReadOnlySpan<byte> data, int offset)
	{
		uint value = U32(data, offset);
		if (value > int.MaxValue)
		{
			throw Invalid("Offset out of range.");
		}

		return (int)value;
	}

	/// <summary>Reads a 16.16 fixed-point number.</summary>
	public static float Fixed(ReadOnlySpan<byte> data, int offset) => I32(data, offset) / 65536F;

	/// <summary>Reads a 2.14 fixed-point number.</summary>
	public static float F2Dot14(ReadOnlySpan<byte> data, int offset) => I16(data, offset) / 16384F;

	/// <summary>Returns the bytes at <paramref name="offset"/> of length <paramref name="length"/>, or throws.</summary>
	public static ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> data, int offset, int length)
	{
		if (offset < 0 || length < 0 || offset > data.Length - length)
		{
			throw Truncated();
		}

		return data.Slice(offset, length);
	}

	/// <summary>Returns the bytes from <paramref name="offset"/> to the end, or throws.</summary>
	public static ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> data, int offset)
	{
		if ((uint)offset > (uint)data.Length)
		{
			throw Truncated();
		}

		return data.Slice(offset);
	}

	/// <summary>Returns whether <paramref name="length"/> bytes at <paramref name="offset"/> lie inside the span.</summary>
	public static bool InRange(ReadOnlySpan<byte> data, long offset, long length)
		=> offset >= 0 && length >= 0 && offset <= data.Length - length;

	/// <summary>Creates the exception thrown for data that ends early or points outside its table.</summary>
	public static InvalidDataException Truncated() => new("Font data is truncated or an offset is out of range.");

	/// <summary>Creates the exception thrown for malformed font data.</summary>
	public static InvalidDataException Invalid(string message) => new(message);
}
