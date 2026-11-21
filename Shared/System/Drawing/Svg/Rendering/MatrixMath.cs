// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing.Svg.Rendering;

/// <summary>
/// Helpers for <see cref="Matrix3x2"/> (row vector convention: p' = p × M, so "A then B" is A × B).
/// </summary>
internal static class MatrixMath
{
	private const float Epsilon = 1e-6f;

	/// <summary>Converts to a GDI+ matrix. The caller disposes it.</summary>
	public static Matrix ToGdi(Matrix3x2 m) => new Matrix(m.M11, m.M12, m.M21, m.M22, m.M31, m.M32);

	/// <summary>Reads the elements of a GDI+ matrix.</summary>
	public static Matrix3x2 FromGdi(Matrix matrix)
	{
		float[] e = matrix.Elements;
		return new Matrix3x2(e[0], e[1], e[2], e[3], e[4], e[5]);
	}

	/// <summary>Returns true when the matrix maps axis-aligned rectangles to axis-aligned rectangles (scale, translation, 90° rotations).</summary>
	public static bool IsAxisAligned(Matrix3x2 m)
		=> (Math.Abs(m.M12) < Epsilon && Math.Abs(m.M21) < Epsilon) || (Math.Abs(m.M11) < Epsilon && Math.Abs(m.M22) < Epsilon);

	/// <summary>Returns true when the matrix collapses the plane (determinant ~0) or contains NaN/∞.</summary>
	public static bool IsDegenerate(Matrix3x2 m)
	{
		float det = m.GetDeterminant();
		return !(Math.Abs(det) > 1e-12f) || float.IsNaN(det) || float.IsInfinity(det) || float.IsNaN(m.M31) || float.IsNaN(m.M32) || float.IsInfinity(m.M31) || float.IsInfinity(m.M32);
	}

	/// <summary>The largest scale factor of the linear part (its largest singular value).</summary>
	public static float MaxScale(Matrix3x2 m)
	{
		double a = ((double)m.M11 * m.M11) + ((double)m.M12 * m.M12);
		double b = ((double)m.M21 * m.M21) + ((double)m.M22 * m.M22);
		double c = ((double)m.M11 * m.M21) + ((double)m.M12 * m.M22);
		double half = (a - b) / 2;
		return (float)Math.Sqrt(((a + b) / 2) + Math.Sqrt((half * half) + (c * c)));
	}

	/// <summary>The geometric mean scale √|det|, used to convert lengths between spaces (e.g. non-scaling stroke).</summary>
	public static float MeanScale(Matrix3x2 m) => (float)Math.Sqrt(Math.Abs(m.GetDeterminant()));

	/// <summary>Transforms a point.</summary>
	public static Vector2 Apply(Matrix3x2 m, float x, float y) => Vector2.Transform(new Vector2(x, y), m);

	/// <summary>The axis-aligned bounds of a transformed rectangle.</summary>
	public static RectangleF TransformBounds(RectangleF rect, Matrix3x2 m)
	{
		Vector2 p1 = Apply(m, rect.Left, rect.Top);
		Vector2 p2 = Apply(m, rect.Right, rect.Top);
		Vector2 p3 = Apply(m, rect.Left, rect.Bottom);
		Vector2 p4 = Apply(m, rect.Right, rect.Bottom);
		float minX = Math.Min(Math.Min(p1.X, p2.X), Math.Min(p3.X, p4.X));
		float minY = Math.Min(Math.Min(p1.Y, p2.Y), Math.Min(p3.Y, p4.Y));
		float maxX = Math.Max(Math.Max(p1.X, p2.X), Math.Max(p3.X, p4.X));
		float maxY = Math.Max(Math.Max(p1.Y, p2.Y), Math.Max(p3.Y, p4.Y));
		return RectangleF.FromLTRB(minX, minY, maxX, maxY);
	}

	/// <summary>The matrix that maps the unit square to <paramref name="box"/> (objectBoundingBox units).</summary>
	public static Matrix3x2 BoxToUser(RectangleF box) => new Matrix3x2(box.Width, 0, 0, box.Height, box.X, box.Y);

	/// <summary>
	/// The smallest integer rectangle containing <paramref name="rect"/>, after snapping edges that are within
	/// 1/100 pixel of an integer (avoids an extra row of pixels from float noise).
	/// </summary>
	public static Rectangle RoundOut(RectangleF rect)
	{
		if (rect.IsEmpty && (rect.Width <= 0 || rect.Height <= 0))
		{
			return Rectangle.Empty;
		}

		const float Snap = 0.01f;
		double left = Math.Floor(rect.Left + Snap);
		double top = Math.Floor(rect.Top + Snap);
		double right = Math.Ceiling(rect.Right - Snap);
		double bottom = Math.Ceiling(rect.Bottom - Snap);
		left = Clamp(left);
		top = Clamp(top);
		right = Clamp(right);
		bottom = Clamp(bottom);
		if (right <= left || bottom <= top)
		{
			return Rectangle.Empty;
		}

		return Rectangle.FromLTRB((int)left, (int)top, (int)right, (int)bottom);

		static double Clamp(double v) => double.IsNaN(v) ? 0 : Math.Max(-(1 << 24), Math.Min(1 << 24, v));
	}

	/// <summary>Intersects two integer rectangles (empty when they don't overlap).</summary>
	public static Rectangle Intersect(Rectangle a, Rectangle b)
	{
		Rectangle r = Rectangle.Intersect(a, b);
		return r.Width <= 0 || r.Height <= 0 ? Rectangle.Empty : r;
	}
}
