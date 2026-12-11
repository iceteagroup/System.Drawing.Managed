// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Memory;

/// <summary>Sizes shared by the array helpers (<see cref="ArrayBuffers{T}"/>).</summary>
internal static class ArrayBuffers
{
	/// <summary>
	/// The size (bytes) from which the GC allocates an array on the large object heap. Files at least this large are
	/// read into a rented array (<see cref="ArrayBuffers{T}.Rent"/>) instead of a copy of their own.
	/// </summary>
	public const int LargeObjectBytes = 85_000;
}

/// <summary>
/// Work buffers and bitmap memory from <see cref="ArrayPool{T}.Shared"/>, the runtime's pool, which sizes and trims
/// itself. SDM keeps no pool of its own, runs no timer and never starts a collection.
/// </summary>
/// <remarks>
/// Thread-safe. Rented arrays are not cleared (callers that hand memory to user code clear it), except bitmap memory
/// (<see cref="RentAtLeast"/>), which GDI+ guarantees to be zero. Arrays the shared pool did not hand out (other lengths)
/// are left to the GC when given back.
/// </remarks>
/// <typeparam name="T">The element type.</typeparam>
internal static class ArrayBuffers<T>
	where T : unmanaged
{
	/// <summary>Returns a temporary array of at least <paramref name="minimumLength"/> elements (contents undefined).</summary>
	/// <param name="minimumLength">The minimum length.</param>
	/// <returns>The array; give it back with <see cref="Return"/>.</returns>
	public static T[] Rent(int minimumLength)
	{
		Arguments.ThrowIfNegative(minimumLength);
		return ArrayPool<T>.Shared.Rent(minimumLength);
	}

	/// <summary>Gives back an array obtained from <see cref="Rent"/> or <see cref="RentAtLeast"/>.</summary>
	/// <param name="array">The array; it must not be used afterwards.</param>
	public static void Return(T[] array)
	{
		Arguments.ThrowIfNull(array);

		// The shared pool hands out power-of-two lengths (from 16) and refuses other arrays.
		int length = array.Length;
		if (length >= 16 && (length & (length - 1)) == 0)
		{
			ArrayPool<T>.Shared.Return(array);
		}
	}

	/// <summary>Returns a new, zeroed array of exactly <paramref name="length"/> elements, for callers that need that length.</summary>
	/// <param name="length">The length.</param>
	/// <param name="clear">Ignored: a new array is always zero.</param>
	/// <returns>The array; <see cref="ReturnExact"/> gives it back.</returns>
	public static T[] RentExact(int length, bool clear)
	{
		Arguments.ThrowIfNegative(length);
		_ = clear;
		return new T[length];
	}

	/// <summary>
	/// Returns a zeroed array of at least <paramref name="length"/> elements, for callers that keep the length they asked
	/// for and never size anything by the array's own length (bitmap memory, <c>PixelBuffer</c>): exact below
	/// <see cref="ArrayBuffers.LargeObjectBytes"/>, from <see cref="ArrayPool{T}.Shared"/> from there.
	/// </summary>
	/// <param name="length">The minimum length.</param>
	/// <param name="clear">Ignored: the array is always cleared, all of it.</param>
	/// <returns>The array; give it back with <see cref="ReturnExact"/>.</returns>
	public static T[] RentAtLeast(int length, bool clear)
	{
		Arguments.ThrowIfNegative(length);
		_ = clear;

		// Small ones are exact, as the GC allocates them cheaply (and code that reads Data sees the exact length).
		if ((long)length * Unsafe.SizeOf<T>() < ArrayBuffers.LargeObjectBytes)
		{
			return new T[length];
		}

		T[] array = ArrayPool<T>.Shared.Rent(length);
		Array.Clear(array, 0, array.Length);
		return array;
	}

	/// <summary>Gives back an array of <see cref="RentExact"/> or <see cref="RentAtLeast"/>.</summary>
	/// <param name="array">The array; it must not be used afterwards.</param>
	public static void ReturnExact(T[] array) => Return(array);

	/// <summary>
	/// Returns a new pinned array (never moved while <paramref name="pins"/> is not disposed) of exactly
	/// <paramref name="length"/> zeroed elements.
	/// </summary>
	/// <param name="length">The length.</param>
	/// <param name="clear">Ignored: a new array is always zero.</param>
	/// <param name="pins">The pins of the operation that uses the array.</param>
	/// <returns>The array.</returns>
	public static T[] RentPinned(int length, bool clear, ArrayPins pins)
	{
		Arguments.ThrowIfNegative(length);
		Arguments.ThrowIfNull(pins);
		_ = clear;
		return pins.Allocate<T>(length);
	}

	/// <summary>Releases an array of <see cref="RentPinned"/>: nothing to do, the GC collects it.</summary>
	/// <param name="array">The array.</param>
	public static void ReturnPinned(T[] array) => Arguments.ThrowIfNull(array);
}
