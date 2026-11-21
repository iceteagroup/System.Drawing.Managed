// Copyright (c) Ice Tea Group LLC.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Geometry;

/// <summary>Small geometry helpers shared by the geometry engine (row-vector convention, like GDI+ matrices).</summary>
internal static class GeometryMath
{
	/// <summary>Transforms a point (<c>p × m</c>).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static PointF Transform(in Matrix3x2 m, PointF p)
		=> new((p.X * m.M11) + (p.Y * m.M21) + m.M31, (p.X * m.M12) + (p.Y * m.M22) + m.M32);

	/// <summary>Transforms a point given in double precision.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static PointF Transform(in Matrix3x2 m, double x, double y)
		=> new((float)((x * m.M11) + (y * m.M21) + m.M31), (float)((x * m.M12) + (y * m.M22) + m.M32));

	/// <summary>Returns the linear part of <paramref name="m"/> (translation removed).</summary>
	public static Matrix3x2 Linear(in Matrix3x2 m) => new(m.M11, m.M12, m.M21, m.M22, 0, 0);

	/// <summary>Determinant of the linear part.</summary>
	public static double Determinant(in Matrix3x2 m) => ((double)m.M11 * m.M22) - ((double)m.M12 * m.M21);

	/// <summary>Largest singular value of the linear part: the most a unit length can be stretched.</summary>
	public static double MaxScale(in Matrix3x2 m)
	{
		double a = m.M11, b = m.M12, c = m.M21, d = m.M22;
		double s = (a * a) + (b * b) + (c * c) + (d * d);
		double det = (a * d) - (b * c);
		double disc = Math.Max(0, (s * s) - (4 * det * det));
		return Math.Sqrt((s + Math.Sqrt(disc)) / 2);
	}

	/// <summary>Smallest singular value of the linear part.</summary>
	public static double MinScale(in Matrix3x2 m)
	{
		double max = MaxScale(m);
		return max > 0 ? Math.Abs(Determinant(m)) / max : 0;
	}

	/// <summary>Whether both coordinates are finite.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static bool IsFinite(PointF p) => MathCompat.IsFinite(p.X) && MathCompat.IsFinite(p.Y);

	/// <summary>Whether all six matrix elements are finite.</summary>
	public static bool IsFinite(in Matrix3x2 m)
		=> MathCompat.IsFinite(m.M11) && MathCompat.IsFinite(m.M12) && MathCompat.IsFinite(m.M21) && MathCompat.IsFinite(m.M22)
			&& MathCompat.IsFinite(m.M31) && MathCompat.IsFinite(m.M32);

	/// <summary>Number of chords needed to approximate an arc of <paramref name="sweep"/> radians and radius
	/// <paramref name="radius"/> within <paramref name="tolerance"/>, between 1 and <paramref name="max"/>.</summary>
	public static int ArcSegments(double radius, double sweep, double tolerance, int max)
	{
		sweep = Math.Abs(sweep);
		if (!(radius > 0) || !(sweep > 0) || !MathCompat.IsFinite(radius))
		{
			return 1;
		}

		double step = tolerance >= radius ? Math.PI : 2 * Math.Acos(1 - (tolerance / radius));
		if (!(step > 1e-9))
		{
			return max;
		}

		double n = Math.Ceiling((sweep / step) - 1e-9);
		return n < 1 ? 1 : n > max ? max : (int)n;
	}
}
