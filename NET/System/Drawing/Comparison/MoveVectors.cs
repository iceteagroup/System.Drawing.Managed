// Copyright (c) Ice Tea Group LLC.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Comparison;

/// <summary>
/// The vector form of the question that <see cref="ImageComparerOptions.EdgeTolerance"/> asks: which small moves explain
/// the pixels of one image by those of the other. The answers are those of the scalar code of
/// <see cref="ImageComparer"/>, which also does the pixels at the borders.
/// </summary>
/// <remarks>
/// A pixel stays a group of four bytes, or of four 16-bit numbers in a sum, so a comparison of all its channels is one
/// comparison of 32 bits. The alpha is left out: what matters of it is in the colors on white.
/// </remarks>
internal static class MoveVectors
{
	private const uint Alpha = 0xFF000000;

	/// <summary>A bit for each element.</summary>
	private static readonly Vector<uint> Bits = CreateBits();

	/// <summary>
	/// Returns for which pixels one move explains the difference, in both directions.
	/// </summary>
	/// <param name="expected">The rows of the expected image, on black and, unless all are opaque, on white.</param>
	/// <param name="actual">The rows of the actual image.</param>
	/// <param name="row">The row of the pixels.</param>
	/// <param name="x">The first pixel.</param>
	/// <param name="dx">The move to the right, less a part of a pixel.</param>
	/// <param name="dy">The move down, less a part of a pixel.</param>
	/// <param name="tolerance">What a channel may differ.</param>
	/// <param name="known">The pixels that need no explanation: all bits set for each.</param>
	/// <returns>All bits set for a pixel that is known or explained, else none.</returns>
	public static Vector<uint> Explain(in Rows expected, in Rows actual, int row, int x, int dx, int dy, int tolerance, Vector<uint> known)
	{
		Vector<uint> forth = ExplainOneWay(actual, expected, row, x, x + dx, row + dy, tolerance, known);
		if (Vector.EqualsAll(forth, known))
		{
			return known;
		}

		// What the first direction refuses needs no second look.
		return known | (forth & ExplainOneWay(expected, actual, row, x, x - dx - 1, row - dy - 1, tolerance, known | ~forth));
	}

	/// <summary>Returns a bit for each element, the first the lowest, of a vector whose elements have all bits set or none.</summary>
	/// <param name="mask">The vector.</param>
	/// <returns>The bits.</returns>
	public static uint ToBits(Vector<uint> mask) => Vector.Dot(mask & Bits, Vector<uint>.One);

	private static Vector<uint> CreateBits()
	{
		uint[] bits = new uint[Vector<uint>.Count];
		for (int i = 0; i < bits.Length; i++)
		{
			bits[i] = 1u << i;
		}

		return new Vector<uint>(bits);
	}

	/// <summary>One direction: the pixels at x lie between the four from (left, top) in the other image.</summary>
	private static Vector<uint> ExplainOneWay(in Rows own, in Rows other, int row, int x, int left, int top, int tolerance, Vector<uint> known)
	{
		Vector<uint> all = ~Vector<uint>.Zero;
		Vector<uint> found = IsInRange(own.Black, other.Black, row, x, left, top, tolerance);
		if (own.White != null)
		{
			found &= IsInRange(own.White, other.White!, row, x, left, top, tolerance);
		}

		found |= known;
		if (Vector.EqualsAll(found, all))
		{
			return found;
		}

		Vector<uint> sums = IsSumInRange(own.Black, other.Black, row, x, left, top, 1, 0, tolerance);
		if (own.White != null)
		{
			sums &= IsSumInRange(own.White, other.White!, row, x, left, top, 1, 0, tolerance);
		}

		found |= sums;
		if (Vector.EqualsAll(found, all))
		{
			return found;
		}

		sums = IsSumInRange(own.Black, other.Black, row, x, left, top, 0, 1, tolerance);
		if (own.White != null)
		{
			sums &= IsSumInRange(own.White, other.White!, row, x, left, top, 0, 1, tolerance);
		}

		return found | sums;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector<uint> IsInRange(uint[]?[] own, uint[]?[] other, int row, int x, int left, int top, int tolerance)
	{
		uint[] upper = other[top]!, lower = other[top + 1]!;
		Vector<byte> a = Load(upper, left), b = Load(upper, left + 1), c = Load(lower, left), d = Load(lower, left + 1);
		Vector<byte> t = new((byte)tolerance), rest = new((byte)(255 - tolerance));
		Vector<byte> min = Vector.Max(Vector.Min(Vector.Min(a, b), Vector.Min(c, d)), t) - t;
		Vector<byte> max = Vector.Min(Vector.Max(Vector.Max(a, b), Vector.Max(c, d)), rest) + t;
		Vector<byte> value = Load(own[row]!, x);
		return IsWhole(Vector.Equals(Vector.Min(Vector.Max(value, min), max), value));
	}

	/// <summary>The same for the sums of a pixel and its two neighbors in a row or in a column.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector<uint> IsSumInRange(uint[]?[] own, uint[]?[] other, int row, int x, int left, int top, int stepX, int stepY, int tolerance)
	{
		Sum(other, top, left, stepX, stepY, out Vector<ushort> min0, out Vector<ushort> min1);
		Vector<ushort> max0 = min0, max1 = min1;
		Sum(other, top, left + 1, stepX, stepY, out Vector<ushort> next0, out Vector<ushort> next1);
		Widen(ref min0, ref max0, next0);
		Widen(ref min1, ref max1, next1);
		Sum(other, top + 1, left, stepX, stepY, out next0, out next1);
		Widen(ref min0, ref max0, next0);
		Widen(ref min1, ref max1, next1);
		Sum(other, top + 1, left + 1, stepX, stepY, out next0, out next1);
		Widen(ref min0, ref max0, next0);
		Widen(ref min1, ref max1, next1);

		Vector<ushort> t = new((ushort)(3 * tolerance));
		Sum(own, row, x, stepX, stepY, out Vector<ushort> value0, out Vector<ushort> value1);
		return IsWhole(Vector.Narrow(IsBetween(value0, min0, max0, t), IsBetween(value1, min1, max1, t)));

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static void Widen(ref Vector<ushort> min, ref Vector<ushort> max, Vector<ushort> value)
		{
			min = Vector.Min(min, value);
			max = Vector.Max(max, value);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static Vector<ushort> IsBetween(Vector<ushort> value, Vector<ushort> min, Vector<ushort> max, Vector<ushort> t)
			=> Vector.Equals(Vector.Min(Vector.Max(value, Vector.Max(min, t) - t), max + t), value);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void Sum(uint[]?[] rows, int row, int x, int stepX, int stepY, out Vector<ushort> low, out Vector<ushort> high)
	{
		Vector.Widen(Load(rows[row - stepY]!, x - stepX), out Vector<ushort> a0, out Vector<ushort> a1);
		Vector.Widen(Load(rows[row]!, x), out Vector<ushort> b0, out Vector<ushort> b1);
		Vector.Widen(Load(rows[row + stepY]!, x + stepX), out Vector<ushort> c0, out Vector<ushort> c1);
		low = a0 + b0 + c0;
		high = a1 + b1 + c1;
	}

	/// <summary>Returns the pixels whose color channels are all set.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector<uint> IsWhole(Vector<byte> channels)
		=> Vector.Equals(Vector.AsVectorUInt32(channels) | new Vector<uint>(Alpha), ~Vector<uint>.Zero);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector<byte> Load(uint[] row, int x) => Vector.AsVectorByte(new Vector<uint>(row, x));

	/// <summary>The loaded rows of an image.</summary>
	/// <param name="black">The premultiplied pixels: the colors on black.</param>
	/// <param name="white">The colors on white, or null when they say nothing more, since the pixels of both images are opaque.</param>
	internal readonly struct Rows(uint[]?[] black, uint[]?[]? white)
	{
		public readonly uint[]?[] Black = black;
		public readonly uint[]?[]? White = white;
	}
}
