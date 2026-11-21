// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Geometry;

/// <summary>Shape builders producing GDI+'s point sequences.</summary>
internal sealed partial class PathGeometry
{
	/// <summary>The cubic Bézier constant for a quarter circle, <c>4/3 · (√2 − 1)</c>.</summary>
	public const float Kappa = 0.5522847498f;

	/// <summary>Default tension of <c>AddCurve</c>/<c>AddClosedCurve</c>.</summary>
	public const float DefaultTension = 0.5f;

	/// <summary>Adds a line, connected to the open figure (GDI+ <c>AddLine</c>).</summary>
	public void AddLine(PointF p1, PointF p2)
	{
		this.AppendConnecting(p1);
		this.Append(p2, PathPointFlags.Line);
	}

	/// <summary>Adds connected lines, connected to the open figure (GDI+ <c>AddLines</c>).</summary>
	public void AddLines(ReadOnlySpan<PointF> points)
	{
		if (points.Length == 0)
		{
			return;
		}

		this.AppendConnecting(points[0]);
		for (int i = 1; i < points.Length; i++)
		{
			this.Append(points[i], PathPointFlags.Line);
		}
	}

	/// <summary>Adds a cubic Bézier, connected to the open figure (GDI+ <c>AddBezier</c>).</summary>
	public void AddBezier(PointF p1, PointF p2, PointF p3, PointF p4)
	{
		this.AppendConnecting(p1);
		this.AppendBezier(p2, p3, p4);
	}

	/// <summary>Adds a sequence of Béziers (1 + 3n points), connected to the open figure (GDI+ <c>AddBeziers</c>).
	/// Trailing points that do not complete a curve are ignored.</summary>
	public void AddBeziers(ReadOnlySpan<PointF> points)
	{
		if (points.Length == 0)
		{
			return;
		}

		this.AppendConnecting(points[0]);
		for (int i = 1; i + 2 < points.Length; i += 3)
		{
			this.AppendBezier(points[i], points[i + 1], points[i + 2]);
		}
	}

	/// <summary>
	/// Adds an elliptical arc, connected to the open figure (GDI+ <c>AddArc</c>). Angles are in degrees, clockwise
	/// in a y-down space, measured as true angles on the ellipse (the arc point at angle a is where the ray from the
	/// center at angle a meets the ellipse), not as the ellipse's parametric angle.
	/// </summary>
	/// <remarks>
	/// The sweep is clamped to ±360. The arc is split into pieces of at most 90 degrees, starting at
	/// <paramref name="startAngle"/> (90, 90, ..., remainder); each piece is one cubic whose control points follow the
	/// parametric form: for parametric angles t0..t1 the handles are <c>k = 4/3 · tan((t1 − t0) / 4)</c> times the
	/// derivative. A non-positive or non-finite size adds nothing (GDI+ fails with InvalidParameter).
	/// </remarks>
	// GDI+ parity: unverified (piece boundaries: 90-degree steps from the start angle vs. equal pieces; zero sweep
	// adds the start point and one degenerate curve).
	public void AddArc(RectangleF rect, float startAngle, float sweepAngle)
	{
		if (!ValidEllipse(rect) || !MathCompat.IsFinite(startAngle) || !MathCompat.IsFinite(sweepAngle))
		{
			return;
		}

		this.AppendArc(rect, startAngle, sweepAngle, connect: true);
	}

	/// <summary>Adds an ellipse as a closed figure of four Béziers starting at angle 0, clockwise (GDI+
	/// <c>AddEllipse</c>; 13 points).</summary>
	public void AddEllipse(RectangleF rect)
	{
		if (!MathCompat.IsFinite(rect.X) || !MathCompat.IsFinite(rect.Y) || !MathCompat.IsFinite(rect.Width) || !MathCompat.IsFinite(rect.Height))
		{
			return;
		}

		// GDI+ parity: unverified (GDI+ may reject zero-size ellipses; added here as a degenerate figure).
		float rx = rect.Width / 2, ry = rect.Height / 2;
		float cx = rect.X + rx, cy = rect.Y + ry;
		float kx = Kappa * rx, ky = Kappa * ry;

		this.StartFigure();
		this.Append(new PointF(cx + rx, cy), PathPointFlags.Start);
		this.AppendBezier(new PointF(cx + rx, cy + ky), new PointF(cx + kx, cy + ry), new PointF(cx, cy + ry));
		this.AppendBezier(new PointF(cx - kx, cy + ry), new PointF(cx - rx, cy + ky), new PointF(cx - rx, cy));
		this.AppendBezier(new PointF(cx - rx, cy - ky), new PointF(cx - kx, cy - ry), new PointF(cx, cy - ry));
		this.AppendBezier(new PointF(cx + kx, cy - ry), new PointF(cx + rx, cy - ky), new PointF(cx + rx, cy));
		this.CloseFigure();
	}

	/// <summary>Adds a pie: a closed figure from the center to the arc start, the arc, and back (GDI+
	/// <c>AddPie</c>).</summary>
	public void AddPie(RectangleF rect, float startAngle, float sweepAngle)
	{
		if (!ValidEllipse(rect) || !MathCompat.IsFinite(startAngle) || !MathCompat.IsFinite(sweepAngle))
		{
			return;
		}

		this.StartFigure();
		this.Append(new PointF(rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2)), PathPointFlags.Start);
		this.AppendArc(rect, startAngle, sweepAngle, connect: true);
		this.CloseFigure();
	}

	/// <summary>Adds a rectangle as a closed figure: top-left, top-right, bottom-right, bottom-left (GDI+
	/// <c>AddRectangle</c>).</summary>
	// GDI+ parity: unverified (whether empty rectangles are skipped).
	public void AddRectangle(RectangleF rect)
	{
		this.StartFigure();
		this.Append(new PointF(rect.Left, rect.Top), PathPointFlags.Start);
		this.Append(new PointF(rect.Right, rect.Top), PathPointFlags.Line);
		this.Append(new PointF(rect.Right, rect.Bottom), PathPointFlags.Line);
		this.Append(new PointF(rect.Left, rect.Bottom), PathPointFlags.Line);
		this.CloseFigure();
	}

	/// <summary>Adds rectangles, each a closed figure (GDI+ <c>AddRectangles</c>).</summary>
	public void AddRectangles(ReadOnlySpan<RectangleF> rects)
	{
		foreach (RectangleF rect in rects)
		{
			this.AddRectangle(rect);
		}
	}

	/// <summary>Adds a polygon as a closed figure (GDI+ <c>AddPolygon</c>).</summary>
	public void AddPolygon(ReadOnlySpan<PointF> points)
	{
		if (points.Length == 0)
		{
			return;
		}

		this.StartFigure();
		this.Append(points[0], PathPointFlags.Start);
		for (int i = 1; i < points.Length; i++)
		{
			this.Append(points[i], PathPointFlags.Line);
		}

		this.CloseFigure();
	}

	/// <summary>
	/// Adds an open cardinal spline through <paramref name="points"/>[<paramref name="offset"/>..offset +
	/// <paramref name="segments"/>], connected to the open figure (GDI+ <c>AddCurve</c>).
	/// </summary>
	/// <remarks>
	/// Each segment Pi→Pi+1 is the cubic (Pi, Pi + Ti, Pi+1 − Ti+1, Pi+1) with the tangent
	/// <c>Ti = tension / 3 · (Pi+1 − Pi−1)</c>; at the array ends the missing neighbour is the end point itself, so
	/// <c>T0 = tension / 3 · (P1 − P0)</c>. Tangents use the neighbours in the whole array, also outside the range
	/// drawn. Tension 0.5 is the Catmull-Rom spline; tension 0 gives straight lines.
	/// </remarks>
	// GDI+ parity: unverified (end tangents of open curves, and tangents at the ends of an offset range).
	public void AddCurve(ReadOnlySpan<PointF> points, int offset, int segments, float tension = DefaultTension)
	{
		if (points.Length < 2 || offset < 0 || segments < 1 || offset + segments >= points.Length)
		{
			if (points.Length == 1)
			{
				this.AppendConnecting(points[0]);
			}

			return;
		}

		float k = tension / 3f;
		this.AppendConnecting(points[offset]);
		for (int i = offset; i < offset + segments; i++)
		{
			PointF t0 = Tangent(points, i, k, closed: false);
			PointF t1 = Tangent(points, i + 1, k, closed: false);
			PointF a = points[i], b = points[i + 1];
			this.AppendBezier(new PointF(a.X + t0.X, a.Y + t0.Y), new PointF(b.X - t1.X, b.Y - t1.Y), b);
		}
	}

	/// <summary>Adds an open cardinal spline through all points.</summary>
	public void AddCurve(ReadOnlySpan<PointF> points, float tension = DefaultTension)
		=> this.AddCurve(points, 0, points.Length - 1, tension);

	/// <summary>Adds a closed cardinal spline through all points as a closed figure (GDI+ <c>AddClosedCurve</c>;
	/// 1 + 3n points). Tangents wrap around the ends.</summary>
	public void AddClosedCurve(ReadOnlySpan<PointF> points, float tension = DefaultTension)
	{
		if (points.Length == 0)
		{
			return;
		}

		float k = tension / 3f;
		int n = points.Length;
		this.StartFigure();
		this.Append(points[0], PathPointFlags.Start);
		for (int i = 0; i < n; i++)
		{
			int j = (i + 1) % n;
			PointF t0 = Tangent(points, i, k, closed: true);
			PointF t1 = Tangent(points, j, k, closed: true);
			PointF a = points[i], b = points[j];
			this.AppendBezier(new PointF(a.X + t0.X, a.Y + t0.Y), new PointF(b.X - t1.X, b.Y - t1.Y), b);
		}

		this.CloseFigure();
	}

	/// <summary>
	/// Adds a rounded rectangle as a new closed figure of four 90-degree arcs joined by lines, in the order of the
	/// public <c>GraphicsPath.AddRoundedRectangle</c> (System.Drawing.Common 9): top-right from -90 degrees (so the
	/// figure starts on the top edge), bottom-right from 0, bottom-left from 90 and top-left from 180.
	/// <paramref name="corner"/> is the size of the ellipse that rounds each corner; it is not clamped to the
	/// rectangle. A corner with a zero, negative or NaN width or height adds a plain rectangle here, where the public
	/// API throws <see cref="ArgumentException"/> (from <c>AddArc</c>).
	/// </summary>
	// GDI+ parity: the order, start point and missing clamp follow the paths/rounded-rectangle-points-* goldens; the
	// public path also reproduces the degenerate second piece GDI+ gives some 90-degree arcs (GraphicsPath.AddArc).
	public void AddRoundedRectangle(RectangleF rect, SizeF corner)
	{
		float cw = corner.Width, ch = corner.Height;
		if (!(cw > 0) || !(ch > 0))
		{
			this.AddRectangle(rect);
			return;
		}

		this.StartFigure();
		this.AppendArc(new RectangleF(rect.Right - cw, rect.Top, cw, ch), -90, 90, connect: true);
		this.AppendArc(new RectangleF(rect.Right - cw, rect.Bottom - ch, cw, ch), 0, 90, connect: true);
		this.AppendArc(new RectangleF(rect.Left, rect.Bottom - ch, cw, ch), 90, 90, connect: true);
		this.AppendArc(new RectangleF(rect.Left, rect.Top, cw, ch), 180, 90, connect: true);
		this.CloseFigure();
	}

	/// <summary>Appends another path's data (GDI+ <c>AddPath</c>). With <paramref name="connect"/>, an open first
	/// figure of <paramref name="path"/> continues the open figure of this path.</summary>
	public void AddPath(PathGeometry path, bool connect)
	{
		if (path.count == 0)
		{
			return;
		}

		bool join = connect && !this.startNewFigure && this.count > 0;
		int first = this.count;
		this.EnsureCapacity(this.count + path.count);
		Array.Copy(path.points, 0, this.points, this.count, path.count);
		Array.Copy(path.types, 0, this.types, this.count, path.count);
		this.count += path.count;
		this.types[first] = join
			? (byte)((this.types[first] & ~(byte)PathPointFlags.TypeMask) | (byte)PathPointFlags.Line)
			: (byte)(this.types[first] & ~(byte)PathPointFlags.TypeMask);
		this.startNewFigure = path.startNewFigure;
	}

	/// <summary>Returns the point on the ellipse inscribed in <paramref name="rect"/> at the true angle
	/// <paramref name="degrees"/> (clockwise in y-down space).</summary>
	public static PointF EllipsePointAtAngle(RectangleF rect, double degrees)
	{
		double rx = rect.Width / 2.0, ry = rect.Height / 2.0;
		double t = ParametricAngle(rx, ry, degrees * Math.PI / 180);
		return new PointF((float)(rect.X + rx + (rx * Math.Cos(t))), (float)(rect.Y + ry + (ry * Math.Sin(t))));
	}

	/// <summary>Converts a true angle (radians) on an ellipse with radii rx, ry to its parametric angle, keeping it
	/// continuous with the input (same number of turns).</summary>
	internal static double ParametricAngle(double rx, double ry, double angle)
	{
		double t = Math.Atan2(rx * Math.Sin(angle), ry * Math.Cos(angle));

		// atan2 keeps the quadrant, so t − angle is within ±π/2 once wrapped; add it to the unwrapped angle.
		double diff = t - angle;
		diff -= 2 * Math.PI * Math.Round(diff / (2 * Math.PI));
		return angle + diff;
	}

	private static bool ValidEllipse(RectangleF rect)
		=> rect.Width > 0 && rect.Height > 0 && MathCompat.IsFinite(rect.X) && MathCompat.IsFinite(rect.Y)
			&& MathCompat.IsFinite(rect.Width) && MathCompat.IsFinite(rect.Height);

	private static PointF Tangent(ReadOnlySpan<PointF> points, int i, float k, bool closed)
	{
		int n = points.Length;
		PointF prev, next;
		if (closed)
		{
			prev = points[(i - 1 + n) % n];
			next = points[(i + 1) % n];
		}
		else
		{
			prev = points[Math.Max(0, i - 1)];
			next = points[Math.Min(n - 1, i + 1)];
		}

		return new PointF(k * (next.X - prev.X), k * (next.Y - prev.Y));
	}

	private void AppendArc(RectangleF rect, float startAngle, float sweepAngle, bool connect)
	{
		double rx = rect.Width / 2.0, ry = rect.Height / 2.0;
		double cx = rect.X + rx, cy = rect.Y + ry;
		double sweep = MathCompat.Clamp((double)sweepAngle, -360, 360);
		double start = startAngle;
		double step = sweep < 0 ? -90 : 90;

		double a0 = start;
		double t0 = ParametricAngle(rx, ry, a0 * Math.PI / 180);
		double tStart = t0;
		PointF first = new((float)(cx + (rx * Math.Cos(t0))), (float)(cy + (ry * Math.Sin(t0))));
		if (connect)
		{
			this.AppendConnecting(first);
		}
		else
		{
			this.Append(first, PathPointFlags.Start);
		}

		double remaining = Math.Abs(sweep);
		if (remaining == 0)
		{
			this.AppendBezier(first, first, first);
			return;
		}

		while (remaining > 1e-5)
		{
			double piece = remaining > 90 ? step : MathCompat.CopySign(remaining, step);
			remaining -= Math.Abs(piece);
			double a1 = a0 + piece;
			double t1 = ParametricAngle(rx, ry, a1 * Math.PI / 180);
			if (remaining <= 1e-5 && Math.Abs(sweep) == 360)
			{
				// Close the full turn exactly on the start point.
				t1 = tStart + MathCompat.CopySign(2 * Math.PI, sweep);
			}

			double k = 4.0 / 3.0 * Math.Tan((t1 - t0) / 4);
			double c0 = Math.Cos(t0), s0 = Math.Sin(t0), c1 = Math.Cos(t1), s1 = Math.Sin(t1);
			this.AppendBezier(
				new PointF((float)(cx + (rx * (c0 - (k * s0)))), (float)(cy + (ry * (s0 + (k * c0))))),
				new PointF((float)(cx + (rx * (c1 + (k * s1)))), (float)(cy + (ry * (s1 - (k * c1))))),
				new PointF((float)(cx + (rx * c1)), (float)(cy + (ry * s1))));
			a0 = a1;
			t0 = t1;
		}
	}
}
