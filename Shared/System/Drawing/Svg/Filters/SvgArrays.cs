// Copyright (c) Ice Tea Group LLC.

using System.Buffers;

namespace System.Drawing.Svg.Filters;

/// <summary>
/// Scratch arrays of the filters, from <see cref="ArrayPool{T}.Shared"/>.
/// </summary>
internal static class SvgArrays
{
	/// <summary>Returns a float array of at least <paramref name="length"/> elements (contents undefined).</summary>
	public static float[] RentFloats(int length)
		=> ArrayPool<float>.Shared.Rent(length);

	/// <summary>Gives back an array of <see cref="RentFloats"/>.</summary>
	public static void Return(float[] array)
	{
		if (IsShared(array.Length))
		{
			ArrayPool<float>.Shared.Return(array);
		}
	}

	/// <summary>Returns a new float array of exactly <paramref name="length"/> elements.</summary>
	public static float[] RentExactFloats(int length) => new float[length];

	/// <summary>Releases an array of <see cref="RentExactFloats"/>: nothing to do, the GC collects it.</summary>
	public static void ReturnExact(float[]? array)
	{
	}

	/// <summary>Returns an integer array of at least <paramref name="length"/> elements (contents undefined).</summary>
	public static int[] RentInts(int length)
		=> ArrayPool<int>.Shared.Rent(length);

	/// <summary>Gives back an array of <see cref="RentInts"/>.</summary>
	public static void Return(int[] array)
	{
		if (IsShared(array.Length))
		{
			ArrayPool<int>.Shared.Return(array);
		}
	}

	// The shared pool hands out power-of-two lengths (from 16) and refuses other arrays.
	private static bool IsShared(int length) => length >= 16 && (length & (length - 1)) == 0;
}
