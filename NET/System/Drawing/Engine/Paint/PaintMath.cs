// Copyright (c) Ice Tea Group LLC.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Paint;

/// <summary>Validation and wrap helpers shared by the brushes.</summary>
internal static class PaintMath
{
	/// <summary>
	/// Validates a brush transform as GDI+ does when it is set: it must be finite and invertible, otherwise GDI+
	/// returns InvalidParameter (<see cref="ArgumentException"/>).
	/// </summary>
	public static void ValidateBrushTransform(Matrix3x2 transform, string paramName)
	{
		if (!PaintAffine.From(transform).TryInvert(out _))
		{
			throw new ArgumentException("Parameter is not valid.", paramName);
		}
	}

	/// <summary>Validates the pixel offset given to a paint source (0 or 0.5 in practice; any finite value works).</summary>
	public static void ValidatePixelOffset(float pixelOffset)
	{
		if (!MathCompat.IsFinite(pixelOffset))
		{
			throw new ArgumentOutOfRangeException(nameof(pixelOffset));
		}
	}

	/// <summary>Validates a wrap mode value.</summary>
	public static void ValidateWrapMode(PaintWrapMode wrapMode, string paramName)
	{
		if ((uint)wrapMode > (uint)PaintWrapMode.Clamp)
		{
			throw new ArgumentException("Parameter is not valid.", paramName);
		}
	}

	/// <summary>
	/// Wraps a texel index into <c>[0, size)</c>: repeating, or mirroring every other tile. Returns -1 for
	/// <paramref name="clamp"/> when the index is outside.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static int WrapIndex(long index, int size, bool flip, bool clamp)
	{
		if (clamp)
		{
			return (ulong)index < (ulong)size ? (int)index : -1;
		}

		if (flip)
		{
			long period = (long)size * 2;
			long m = index % period;
			if (m < 0)
			{
				m += period;
			}

			return (int)(m < size ? m : period - 1 - m);
		}
		else
		{
			long m = index % size;
			return (int)(m < 0 ? m + size : m);
		}
	}

	/// <summary>
	/// Wraps a coordinate into the tile <c>[origin, origin + size)</c>, mirroring odd tiles when <paramref name="flip"/>.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static double WrapCoordinate(double value, double origin, double size, bool flip)
	{
		double t = (value - origin) / size;
		double tile = Math.Floor(t);
		double f = t - tile;
		if (flip && ((long)tile & 1) != 0)
		{
			f = 1 - f;
		}

		return origin + (f * size);
	}
}
