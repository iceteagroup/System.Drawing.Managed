// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing;

/// <summary>
/// The array members of .NET that .NET Framework lacks: on .NET they are the BCL members.
/// </summary>
internal static class ArrayCompat
{
	/// <summary>The largest length of an array (<c>Array.MaxLength</c>).</summary>
	public const int MaxLength = 0x7FFFFFC7;

	/// <summary>Returns a reference to the first element of <paramref name="array"/> (where it would be when empty).</summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="array">The array.</param>
	/// <returns>The reference.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static ref T GetDataReference<T>(T[] array)
#if NET
		=> ref MemoryMarshal.GetArrayDataReference(array);
#else
		=> ref MemoryMarshal.GetReference(array.AsSpan());
#endif

	/// <summary>Fills <paramref name="array"/> with <paramref name="value"/>.</summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="array">The array.</param>
	/// <param name="value">The value.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void Fill<T>(T[] array, T value)
#if NET
		=> Array.Fill(array, value);
#else
		=> array.AsSpan().Fill(value);
#endif

	/// <summary>Fills <paramref name="count"/> elements of <paramref name="array"/> from <paramref name="startIndex"/> with <paramref name="value"/>.</summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="array">The array.</param>
	/// <param name="value">The value.</param>
	/// <param name="startIndex">The first element.</param>
	/// <param name="count">The number of elements.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void Fill<T>(T[] array, T value, int startIndex, int count)
#if NET
		=> Array.Fill(array, value, startIndex, count);
#else
		=> array.AsSpan(startIndex, count).Fill(value);
#endif

	/// <summary>Allocates an array whose contents are undefined (cleared on .NET Framework).</summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="length">The length.</param>
	/// <returns>The array.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static T[] AllocateUninitialized<T>(int length)
#if NET
		=> GC.AllocateUninitializedArray<T>(length);
#else
		=> new T[length];
#endif

	/// <summary>
	/// Allocates a cleared array that the GC never moves, for tables that live as long as the process (static
	/// readonly fields) and whose address is kept: the pinned object heap on .NET; on .NET Framework a pinning handle
	/// that is never freed. Arrays of one operation use <see cref="ArrayPins"/>, which releases them.
	/// </summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="length">The length.</param>
	/// <returns>The array.</returns>
	public static T[] AllocatePinnedForever<T>(int length)
	{
#if NET
		return GC.AllocateArray<T>(length, pinned: true);
#else
		T[] array = new T[length];
		GCHandle.Alloc(array, GCHandleType.Pinned);
		return array;
#endif
	}
}
