// Copyright (c) Ice Tea Group LLC.

using System.Buffers;

namespace System.Drawing.Svg.Filters;

/// <summary>
/// Scratch arrays of the filters. Small arrays come from <see cref="ArrayPool{T}.Shared"/>; large ones (1 MB and more)
/// from the bounded <see cref="BufferPool"/> (floats) or the GC (integers), because the shared pool keeps arrays per
/// thread and per core, which can hold a lot of memory when many threads run filters (a web server).
/// </summary>
internal static class SvgArrays
{
	/// <summary>The size (in 4-byte elements) from which arrays bypass <see cref="ArrayPool{T}.Shared"/>.</summary>
	private const int LargeLength = 1 << 18;

	/// <summary>Returns a float array of at least <paramref name="length"/> elements (contents undefined).</summary>
	public static float[] RentFloats(int length)
		=> length < LargeLength ? ArrayPool<float>.Shared.Rent(length) : BufferPool.Take(length) ?? new float[length];

	/// <summary>Gives back an array of <see cref="RentFloats"/>.</summary>
	public static void Return(float[] array)
	{
		if (array.Length < LargeLength)
		{
			ArrayPool<float>.Shared.Return(array);
		}
		else
		{
			BufferPool.Give(array);
		}
	}

	/// <summary>
	/// Returns a float array of exactly <paramref name="length"/> elements (contents undefined): from the bounded
	/// <see cref="BufferPool"/> when it is large enough to be pooled (4096 elements and more), else a new array.
	/// </summary>
	public static float[] RentExactFloats(int length) => BufferPool.Take(length) ?? new float[length];

	/// <summary>Gives back an array of <see cref="RentExactFloats"/> (null is ignored); it must not be used afterwards.</summary>
	public static void ReturnExact(float[]? array)
	{
		if (array != null)
		{
			BufferPool.Give(array);
		}
	}

	/// <summary>
	/// Returns an integer array of at least <paramref name="length"/> elements (contents undefined). On .NET large
	/// ones come from the engine's bounded large-array pool (the blur's quantized planes, several MB per filter run).
	/// </summary>
	public static int[] RentInts(int length)
#if NET
		=> System.Drawing.Engine.Memory.LargeArrayPool<int>.Rent(length);
#else
		=> length < LargeLength ? ArrayPool<int>.Shared.Rent(length) : new int[length];
#endif

	/// <summary>Gives back an array of <see cref="RentInts"/>.</summary>
	public static void Return(int[] array)
	{
#if NET
		System.Drawing.Engine.Memory.LargeArrayPool<int>.Return(array);
#else
		if (array.Length < LargeLength)
		{
			ArrayPool<int>.Shared.Return(array);
		}
#endif
	}
}
