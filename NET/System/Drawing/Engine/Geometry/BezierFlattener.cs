// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Geometry;

/// <summary>
/// Flattens cubic Béziers to polylines within a distance tolerance: each curve is split uniformly into the segment
/// count given by Wang's formula and evaluated by forward differencing (no recursion, no allocation, a few additions
/// per point).
/// </summary>
/// <remarks>
/// <para>Wang's formula: splitting a cubic into <c>n = ceil(sqrt(3/4 · L / tolerance))</c> uniform pieces, where
/// <c>L = max(|P0 − 2P1 + P2|, |P1 − 2P2 + P3|)</c>, keeps every chord within the tolerance of the curve. An adaptive
/// de Casteljau subdivision bounded by the same formula was measured first: it made about 20% fewer points on random
/// curves (more on arcs, as its counts are powers of two) but was five times slower.</para>
/// <para>Limits: at most 2^<see cref="MaxDepth"/> chords per curve; the tolerance is never finer than the curve's
/// magnitude times <see cref="PrecisionFloor"/>; once the output's point budget is used up the remaining curves
/// become single chords. Curves with non-finite points become one chord. These fix two old failures
/// (recursion limit emptied the path; flatness compared with squared distances).</para>
/// </remarks>
internal static class BezierFlattener
{
	/// <summary>Log2 of the maximum chords per curve (65,536).</summary>
	public const int MaxDepth = 16;

	/// <summary>Relative tolerance floor: a curve is never flattened finer than its largest coordinate times this
	/// (2^-20, a few float ulps), which bounds the chords of huge curves to about 1,800.</summary>
	public const double PrecisionFloor = 1.0 / (1 << 20);

	/// <summary>Smallest tolerance used; smaller (or non-positive, NaN) tolerances are clamped to it.</summary>
	public const float MinTolerance = 1e-4f;

	/// <summary>Returns the tolerance clamped to a usable value.</summary>
	public static double ClampTolerance(double tolerance)
		=> tolerance >= MinTolerance && MathCompat.IsFinite(tolerance) ? tolerance : (double.IsPositiveInfinity(tolerance) ? 1e30 : MinTolerance);

	/// <summary>Returns the uniform segment count Wang's formula gives for a cubic.</summary>
	public static double WangSegments(PointF p0, PointF p1, PointF p2, PointF p3, double tolerance)
	{
		double ax = (double)p0.X - (2.0 * p1.X) + p2.X, ay = (double)p0.Y - (2.0 * p1.Y) + p2.Y;
		double bx = (double)p1.X - (2.0 * p2.X) + p3.X, by = (double)p1.Y - (2.0 * p2.Y) + p3.Y;
		double l = Math.Sqrt(Math.Max((ax * ax) + (ay * ay), (bx * bx) + (by * by)));
		return Math.Ceiling(Math.Sqrt(0.75 * l / ClampTolerance(tolerance)));
	}

	/// <summary>
	/// Flattens the cubic <paramref name="p0"/>..<paramref name="p3"/> into <paramref name="output"/>: adds the points
	/// after <paramref name="p0"/>, ending with <paramref name="p3"/> exactly.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static void Flatten(PointF p0, PointF p1, PointF p2, PointF p3, double tolerance, Polylines output)
	{
		if (!GeometryMath.IsFinite(p0) || !GeometryMath.IsFinite(p1) || !GeometryMath.IsFinite(p2) || !GeometryMath.IsFinite(p3)
			|| output.OverBudget)
		{
			output.Add(p3);
			return;
		}

		// A tolerance finer than float precision at the curve's magnitude only produces repeated points.
		double magnitude = Math.Max(
			Math.Max(Math.Max(Math.Abs(p0.X), Math.Abs(p0.Y)), Math.Max(Math.Abs(p1.X), Math.Abs(p1.Y))),
			Math.Max(Math.Max(Math.Abs(p2.X), Math.Abs(p2.Y)), Math.Max(Math.Abs(p3.X), Math.Abs(p3.Y))));
		tolerance = Math.Max(ClampTolerance(tolerance), magnitude * PrecisionFloor);
		double n = WangSegments(p0, p1, p2, p3, tolerance);
		{
			int count = n <= 1 ? 1 : n >= 1 << MaxDepth ? 1 << MaxDepth : (int)n;
			Span<PointF> span = output.Append(count);
			if (count > 1)
			{
				// Forward differences of B(t) = a t³ + b t² + c t + p0 with step h = 1/count.
				double h = 1.0 / count, h2 = h * h, h3 = h2 * h;
				double ax = -p0.X + (3.0 * p1.X) - (3.0 * p2.X) + p3.X, ay = -p0.Y + (3.0 * p1.Y) - (3.0 * p2.Y) + p3.Y;
				double bx = (3.0 * p0.X) - (6.0 * p1.X) + (3.0 * p2.X), by = (3.0 * p0.Y) - (6.0 * p1.Y) + (3.0 * p2.Y);
				double cx = 3.0 * (p1.X - p0.X), cy = 3.0 * (p1.Y - p0.Y);
				double fx = p0.X, fy = p0.Y;
				double dfx = (ax * h3) + (bx * h2) + (cx * h), dfy = (ay * h3) + (by * h2) + (cy * h);
				double ddfx = (6 * ax * h3) + (2 * bx * h2), ddfy = (6 * ay * h3) + (2 * by * h2);
				double dddfx = 6 * ax * h3, dddfy = 6 * ay * h3;
				for (int i = 0; i < count - 1; i++)
				{
					fx += dfx;
					fy += dfy;
					dfx += ddfx;
					dfy += ddfy;
					ddfx += dddfx;
					ddfy += dddfy;
					span[i] = new PointF((float)fx, (float)fy);
				}
			}

			span[count - 1] = p3;
			return;
		}
	}

	/// <summary>Squared distance from a point to a segment.</summary>
	internal static double SegmentDistanceSquared(double px, double py, double ax, double ay, double bx, double by)
	{
		double dx = bx - ax, dy = by - ay;
		double len2 = (dx * dx) + (dy * dy);
		double t = len2 > 0 ? (((px - ax) * dx) + ((py - ay) * dy)) / len2 : 0;
		t = t < 0 ? 0 : t > 1 ? 1 : t;
		double ex = ax + (t * dx) - px, ey = ay + (t * dy) - py;
		return (ex * ex) + (ey * ey);
	}
}
