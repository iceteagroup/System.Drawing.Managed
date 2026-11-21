// Copyright (c) Ice Tea Group LLC.

using System.Numerics;

namespace System.Drawing.Engine.Geometry;

/// <summary>Path operations: bounds, flatten, reverse, warp, widen and hit testing.</summary>
internal sealed partial class PathGeometry
{
	/// <summary>Gets the bounds of the path (GDI+ <c>GetBounds()</c>): the extent of the lines and of the Bézier
	/// curves themselves (not their control points); empty for an empty path.</summary>
	// GDI+ parity: unverified (whether GDI+ bounds curves by their control points or by the curve).
	public RectangleF GetBounds() => this.GetBounds(Matrix3x2.Identity, null);

	/// <summary>
	/// Gets the bounds after transforming the path by <paramref name="matrix"/>, widened for <paramref name="pen"/>
	/// (GDI+ <c>GetBounds(matrix, pen)</c>).
	/// </summary>
	/// <remarks>
	/// With a pen, the bounds are the loose fit GDI+ documents ("the initial bounding rectangle is inflated by pen
	/// width, and this result is multiplied by the miter limit, plus some additional margin to allow for end caps"):
	/// each side is inflated by <c>W × (MiterLimit for Miter/MiterClipped joins, otherwise 1)</c>, and at least by the
	/// reach of the caps (<c>W/2 × cap factor</c>: square √2, anchors and custom caps their extent), where W is the pen
	/// width measured in the transformed space (<c>width × σmax(pen.Transform × matrix)</c>; a width-0 pen adds
	/// nothing).
	/// </remarks>
	// GDI+ parity: unverified (the exact pen inflation; GDI+ documents only the approximate formula above).
	public RectangleF GetBounds(in Matrix3x2 matrix, PenDescription? pen)
	{
		if (this.count == 0)
		{
			return RectangleF.Empty;
		}

		double minX = double.PositiveInfinity, minY = double.PositiveInfinity, maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
		bool identity = matrix.IsIdentity;
		ReadOnlySpan<PointF> pts = this.Points;
		var reader = new FigureReader(pts, this.Types);
		while (reader.NextFigure(out int start, out int end, out _))
		{
			PointF current = identity ? pts[start] : GeometryMath.Transform(matrix, pts[start]);
			Include(current, ref minX, ref minY, ref maxX, ref maxY);
			int i = start + 1;
			while (i <= end)
			{
				if (reader.IsBezierAt(i, end))
				{
					PointF c1 = identity ? pts[i] : GeometryMath.Transform(matrix, pts[i]);
					PointF c2 = identity ? pts[i + 1] : GeometryMath.Transform(matrix, pts[i + 1]);
					PointF e = identity ? pts[i + 2] : GeometryMath.Transform(matrix, pts[i + 2]);
					IncludeBezier(current, c1, c2, e, ref minX, ref minY, ref maxX, ref maxY);
					current = e;
					i += 3;
				}
				else
				{
					current = identity ? pts[i] : GeometryMath.Transform(matrix, pts[i]);
					Include(current, ref minX, ref minY, ref maxX, ref maxY);
					i++;
				}
			}
		}

		if (pen != null)
		{
			double w = Math.Abs((double)pen.Width) * GeometryMath.MaxScale(GeometryMath.Linear(pen.Transform) * GeometryMath.Linear(matrix));
			if (w > 0 && MathCompat.IsFinite(w))
			{
				double factor = pen.LineJoin is JoinStyle.Miter or JoinStyle.MiterClipped ? Math.Max(1, pen.MiterLimit) : 1;
				double delta = Math.Max(w * factor, w / 2 * Math.Max(CapFactor(pen.StartCap, pen.CustomStartCap), CapFactor(pen.EndCap, pen.CustomEndCap)));
				minX -= delta;
				minY -= delta;
				maxX += delta;
				maxY += delta;
			}
		}

		if (!(minX <= maxX) || !(minY <= maxY))
		{
			return RectangleF.Empty;
		}

		return RectangleF.FromLTRB((float)minX, (float)minY, (float)maxX, (float)maxY);
	}

	/// <summary>
	/// Transforms the path by <paramref name="matrix"/> and replaces every Bézier by lines within
	/// <paramref name="flatness"/> (GDI+ <c>Flatten(matrix, flatness)</c>; flatness in the transformed units, default
	/// 0.25, clamped to at least <see cref="BezierFlattener.MinTolerance"/>). Close flags, markers and dash-mode
	/// flags are kept: flags of a curve's end point move to its last line point.
	/// </summary>
	public void Flatten(in Matrix3x2 matrix, float flatness = PathFlattener.DefaultTolerance)
	{
		this.Transform(matrix);
		if (!this.HasCurves)
		{
			return;
		}

		var outPoints = new List<PointF>(this.count * 4);
		var outTypes = new List<byte>(this.count * 4);
		var buffer = new Polylines();
		ReadOnlySpan<PointF> pts = this.Points;
		ReadOnlySpan<byte> tps = this.Types;
		var reader = new FigureReader(pts, tps);
		while (reader.NextFigure(out int start, out int end, out _))
		{
			outPoints.Add(pts[start]);
			outTypes.Add((byte)(tps[start] & ~(byte)PathPointFlags.TypeMask));
			int i = start + 1;
			while (i <= end)
			{
				if (reader.IsBezierAt(i, end))
				{
					buffer.Clear();
					buffer.BeginFigure();
					BezierFlattener.Flatten(pts[i - 1], pts[i], pts[i + 1], pts[i + 2], flatness, buffer);
					buffer.EndFigure(false);
					ReadOnlySpan<PointF> flat = buffer.GetFigure(0);
					byte flags = (byte)((tps[i + 2] & ~(byte)PathPointFlags.TypeMask) | (byte)PathPointFlags.Line);
					byte dash = (byte)((tps[i] & (byte)PathPointFlags.DashMode) | (byte)PathPointFlags.Line);
					for (int k = 0; k < flat.Length; k++)
					{
						outPoints.Add(flat[k]);
						outTypes.Add(k == flat.Length - 1 ? flags : dash);
					}

					i += 3;
				}
				else
				{
					outPoints.Add(pts[i]);
					outTypes.Add((byte)((tps[i] & ~(byte)PathPointFlags.TypeMask) | (byte)PathPointFlags.Line));
					i++;
				}
			}
		}

		bool pending = this.startNewFigure;
		this.SetData(outPoints.ToArray(), outTypes.ToArray());
		this.startNewFigure = pending;
	}

	/// <summary>
	/// Reverses the order of the points (GDI+ <c>Reverse</c>): figures come in reverse order and each is traversed
	/// backward, keeping its segments (Béziers stay Béziers), its closed state and the dash-mode flag of each
	/// segment. A marker that separated two points still separates them.
	/// </summary>
	// GDI+ parity: unverified (marker placement after Reverse).
	public void Reverse()
	{
		int n = this.count;
		if (n == 0)
		{
			return;
		}

		var newPoints = new PointF[n];
		var newTypes = new byte[n];
		var figureEndMarkers = new List<int>();
		ReadOnlySpan<byte> tps = this.Types;
		var reader = new FigureReader(this.Points, tps);
		while (reader.NextFigure(out int start, out int end, out bool closed))
		{
			// Figure start..end maps to n-1-end..n-1-start; new index q holds old point end-(q-ns).
			int ns = n - 1 - end;
			for (int q = 0; q <= end - start; q++)
			{
				int old = end - q;
				newPoints[ns + q] = this.points[old];
				byte type;
				if (q == 0)
				{
					type = (byte)PathPointFlags.Start;
				}
				else
				{
					// The segment ending at new point q is the old segment ending at old + 1.
					type = (byte)(tps[old + 1] & ((byte)PathPointFlags.TypeMask | (byte)PathPointFlags.DashMode));
				}

				// A marker on old point m-1 separated m-1 from m; old m now comes first, so it carries the marker.
				if (old > start && (tps[old - 1] & (byte)PathPointFlags.PathMarker) != 0)
				{
					type |= (byte)PathPointFlags.PathMarker;
				}

				newTypes[ns + q] = type;
			}

			if (closed)
			{
				newTypes[ns + end - start] |= (byte)PathPointFlags.CloseSubpath;
			}

			// A marker on the last point of an old figure separated it from the next figure: keep it at the end of
			// the new figure that precedes the old next figure, which is the new figure before this one.
			if ((tps[end] & (byte)PathPointFlags.PathMarker) != 0 && ns > 0)
			{
				figureEndMarkers.Add(ns - 1);
			}
		}

		foreach (int index in figureEndMarkers)
		{
			newTypes[index] |= (byte)PathPointFlags.PathMarker;
		}

		bool pending = this.startNewFigure;
		this.SetData(newPoints, newTypes);
		this.startNewFigure = pending;
	}

	/// <summary>
	/// Applies a warp (GDI+ <c>Warp</c>): maps <paramref name="source"/> onto the quadrilateral
	/// <paramref name="destination"/> (upper-left, upper-right, lower-left and optionally lower-right; with three
	/// points the fourth completes a parallelogram). The path is transformed by <paramref name="matrix"/> and flattened
	/// with <paramref name="flatness"/> first, so the result has only lines; bilinear warps subdivide lines so they
	/// follow the warped curves within the flatness.
	/// </summary>
	// GDI+ parity: unverified (order of matrix and warp; GDI+'s subdivision of warped lines; empty source rectangle).
	public void Warp(ReadOnlySpan<PointF> destination, RectangleF source, in Matrix3x2 matrix, WarpKind mode = WarpKind.Perspective, float flatness = PathFlattener.DefaultTolerance)
	{
		if (destination.Length < 3 || !(source.Width != 0) || !(source.Height != 0) || this.count == 0)
		{
			return;
		}

		PointF ul = destination[0], ur = destination[1], ll = destination[2];
		PointF lr = destination.Length >= 4 ? destination[3] : new PointF(ur.X + ll.X - ul.X, ur.Y + ll.Y - ul.Y);
		var warp = new Warper(ul, ur, ll, lr, source, mode);

		this.Flatten(matrix, flatness);
		double tol = BezierFlattener.ClampTolerance(flatness);
		var outPoints = new List<PointF>(this.count * 2);
		var outTypes = new List<byte>(this.count * 2);
		ReadOnlySpan<PointF> pts = this.Points;
		ReadOnlySpan<byte> tps = this.Types;
		for (int i = 0; i < pts.Length; i++)
		{
			bool startPoint = (tps[i] & (byte)PathPointFlags.TypeMask) == (byte)PathPointFlags.Start || i == 0;
			if (!startPoint && mode == WarpKind.Bilinear)
			{
				warp.Subdivide(pts[i - 1], pts[i], tol, outPoints, outTypes, (byte)(tps[i] & (byte)PathPointFlags.DashMode | (byte)PathPointFlags.Line));
			}

			outPoints.Add(warp.Map(pts[i]));
			outTypes.Add(tps[i]);
		}

		bool pending = this.startNewFigure;
		this.SetData(outPoints.ToArray(), outTypes.ToArray());
		this.startNewFigure = pending;
	}

	/// <summary>
	/// Replaces the path by the outline of its stroke with <paramref name="pen"/> (GDI+ <c>Widen</c>): the path is
	/// transformed by <paramref name="matrix"/>, flattened with <paramref name="flatness"/> and outlined in that
	/// space, caps, joins, dashes and compound bands included; the pen width is in the transformed units (the matrix
	/// does not scale the pen). Each outline contour becomes a closed figure of lines; the figures may overlap and
	/// are meant to be filled with the non-zero (winding) rule.
	/// </summary>
	// GDI+ parity: unverified (GDI+'s exact figure structure of the widened outline; width-0 pens widen to 1 unit).
	public void Widen(PenDescription pen, in Matrix3x2 matrix, float flatness = PathFlattener.DefaultTolerance)
	{
		PathGeometry source = this;
		if (!matrix.IsIdentity)
		{
			source = this.Clone();
			source.Transform(matrix);
		}

		Polygon outline = Stroker.Outline(source, pen, Matrix3x2.Identity, flatness, 0);
		this.Reset();
		foreach (PointF[] contour in outline.Contours)
		{
			this.AddPolygon(contour);
		}
	}

	/// <summary>
	/// Whether <paramref name="point"/> is inside the filled path with its fill rule (GDI+ <c>IsVisible</c>), after
	/// transforming both by <paramref name="matrix"/>. Curves are flattened with <paramref name="tolerance"/> in the
	/// transformed space. Points on the boundary follow the half-open rule of pixel coverage: left and top edges are
	/// inside, right and bottom edges are outside.
	/// </summary>
	// GDI+ parity: unverified (points exactly on the boundary).
	public bool IsVisible(PointF point, in Matrix3x2 matrix, float tolerance = PathFlattener.DefaultTolerance)
	{
		Polygon polygon = PathFlattener.ToPolygon(this, matrix, tolerance);
		return PolygonHitTest.Contains(polygon, GeometryMath.Transform(matrix, point));
	}

	/// <summary>Whether <paramref name="point"/> is inside the filled path (identity transform).</summary>
	public bool IsVisible(PointF point) => this.IsVisible(point, Matrix3x2.Identity);

	/// <summary>
	/// Whether <paramref name="point"/> is inside the stroke of the path drawn with <paramref name="pen"/> (GDI+
	/// <c>IsOutlineVisible</c>), in the space of <paramref name="matrix"/>. Pens thinner than one unit of that space
	/// are hit-tested as one unit wide.
	/// </summary>
	// GDI+ parity: unverified (hit width of thin pens).
	public bool IsOutlineVisible(PointF point, PenDescription pen, in Matrix3x2 matrix, float tolerance = PathFlattener.DefaultTolerance)
	{
		Polygon outline = Stroker.Outline(this, pen, matrix, tolerance, 1);
		return PolygonHitTest.Contains(outline, GeometryMath.Transform(matrix, point));
	}

	/// <summary>Whether <paramref name="point"/> is inside the stroke (identity transform).</summary>
	public bool IsOutlineVisible(PointF point, PenDescription pen) => this.IsOutlineVisible(point, pen, Matrix3x2.Identity);

	private static double CapFactor(CapStyle cap, CustomCapDescription? custom)
	{
		switch (cap)
		{
			case CapStyle.Square:
				return Math.Sqrt(2);
			case CapStyle.Custom:
				return custom == null ? 1 : Math.Max(1, 2 * custom.GetExtent() * custom.WidthScale);
			default:
				CustomCapDescription? anchor = CustomCapDescription.Anchor(cap);
				return anchor == null ? 1 : 2 * anchor.GetExtent();
		}
	}

	private static void Include(PointF p, ref double minX, ref double minY, ref double maxX, ref double maxY)
	{
		if (!GeometryMath.IsFinite(p))
		{
			return;
		}

		minX = Math.Min(minX, p.X);
		minY = Math.Min(minY, p.Y);
		maxX = Math.Max(maxX, p.X);
		maxY = Math.Max(maxY, p.Y);
	}

	private static void IncludeBezier(PointF p0, PointF p1, PointF p2, PointF p3, ref double minX, ref double minY, ref double maxX, ref double maxY)
	{
		Include(p3, ref minX, ref minY, ref maxX, ref maxY);
		Span<double> ts = stackalloc double[4];
		int n = Extrema(p0.X, p1.X, p2.X, p3.X, ts);
		n += Extrema(p0.Y, p1.Y, p2.Y, p3.Y, ts.Slice(n));
		for (int i = 0; i < n; i++)
		{
			double t = ts[i], u = 1 - t;
			double a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;
			Include(
				new PointF((float)((a * p0.X) + (b * p1.X) + (c * p2.X) + (d * p3.X)), (float)((a * p0.Y) + (b * p1.Y) + (c * p2.Y) + (d * p3.Y))),
				ref minX,
				ref minY,
				ref maxX,
				ref maxY);
		}
	}

	/// <summary>Parameters in (0, 1) where one coordinate of a cubic has zero derivative.</summary>
	private static int Extrema(double p0, double p1, double p2, double p3, Span<double> output)
	{
		// B'(t)/3 = a t² + b t + c.
		double a = -p0 + (3 * p1) - (3 * p2) + p3;
		double b = 2 * (p0 - (2 * p1) + p2);
		double c = p1 - p0;
		int n = 0;
		if (Math.Abs(a) < 1e-12 * (Math.Abs(b) + Math.Abs(c) + 1e-30))
		{
			if (b != 0)
			{
				Add(-c / b, output, ref n);
			}

			return n;
		}

		double disc = (b * b) - (4 * a * c);
		if (disc < 0)
		{
			return 0;
		}

		double sq = Math.Sqrt(disc);
		Add((-b + sq) / (2 * a), output, ref n);
		Add((-b - sq) / (2 * a), output, ref n);
		return n;

		static void Add(double t, Span<double> output, ref int n)
		{
			if (t > 0 && t < 1)
			{
				output[n++] = t;
			}
		}
	}

	/// <summary>Maps the source rectangle onto a quadrilateral.</summary>
	private readonly struct Warper
	{
		private readonly WarpKind mode;
		private readonly double sx;
		private readonly double sy;
		private readonly double sw;
		private readonly double sh;
		private readonly double a;
		private readonly double b;
		private readonly double c;
		private readonly double d;
		private readonly double e;
		private readonly double f;
		private readonly double g;
		private readonly double h;
		private readonly PointF ul;
		private readonly PointF ur;
		private readonly PointF ll;
		private readonly PointF lr;

		public Warper(PointF ul, PointF ur, PointF ll, PointF lr, RectangleF source, WarpKind mode)
		{
			this.mode = mode;
			this.sx = source.X;
			this.sy = source.Y;
			this.sw = source.Width;
			this.sh = source.Height;
			this.ul = ul;
			this.ur = ur;
			this.ll = ll;
			this.lr = lr;

			// Unit square (u, v) → quad: (0,0) ul, (1,0) ur, (1,1) lr, (0,1) ll.
			double x0 = ul.X, y0 = ul.Y, x1 = ur.X, y1 = ur.Y, x2 = lr.X, y2 = lr.Y, x3 = ll.X, y3 = ll.Y;
			double sumX = x0 - x1 + x2 - x3, sumY = y0 - y1 + y2 - y3;
			double dx1 = x1 - x2, dx2 = x3 - x2, dy1 = y1 - y2, dy2 = y3 - y2;
			double den = (dx1 * dy2) - (dx2 * dy1);
			if ((sumX == 0 && sumY == 0) || den == 0)
			{
				this.g = this.h = 0;
			}
			else
			{
				this.g = ((sumX * dy2) - (dx2 * sumY)) / den;
				this.h = ((dx1 * sumY) - (sumX * dy1)) / den;
			}

			this.a = x1 - x0 + (this.g * x1);
			this.b = x3 - x0 + (this.h * x3);
			this.c = x0;
			this.d = y1 - y0 + (this.g * y1);
			this.e = y3 - y0 + (this.h * y3);
			this.f = y0;
		}

		public PointF Map(PointF p)
		{
			double u = (p.X - this.sx) / this.sw, v = (p.Y - this.sy) / this.sh;
			if (this.mode == WarpKind.Bilinear)
			{
				double w00 = (1 - u) * (1 - v), w10 = u * (1 - v), w01 = (1 - u) * v, w11 = u * v;
				return new PointF(
					(float)((w00 * this.ul.X) + (w10 * this.ur.X) + (w01 * this.ll.X) + (w11 * this.lr.X)),
					(float)((w00 * this.ul.Y) + (w10 * this.ur.Y) + (w01 * this.ll.Y) + (w11 * this.lr.Y)));
			}

			double z = (this.g * u) + (this.h * v) + 1;
			return new PointF((float)(((this.a * u) + (this.b * v) + this.c) / z), (float)(((this.d * u) + (this.e * v) + this.f) / z));
		}

		/// <summary>Adds the interior points of the warped segment p→q (excluding both ends) so that the polyline
		/// stays within the tolerance of the warped curve (midpoint test, depth at most 10).</summary>
		public void Subdivide(PointF p, PointF q, double tol, List<PointF> points, List<byte> types, byte type)
		{
			this.SubdivideCore(p, q, this.Map(p), this.Map(q), tol * tol, 10, points, types, type);
		}

		private void SubdivideCore(PointF p, PointF q, PointF mp, PointF mq, double tol2, int depth, List<PointF> points, List<byte> types, byte type)
		{
			var mid = new PointF((p.X + q.X) / 2, (p.Y + q.Y) / 2);
			PointF mm = this.Map(mid);
			if (depth == 0 || !GeometryMath.IsFinite(mm)
				|| BezierFlattener.SegmentDistanceSquared(mm.X, mm.Y, mp.X, mp.Y, mq.X, mq.Y) <= tol2)
			{
				return;
			}

			this.SubdivideCore(p, mid, mp, mm, tol2, depth - 1, points, types, type);
			points.Add(mm);
			types.Add(type);
			this.SubdivideCore(mid, q, mm, mq, tol2, depth - 1, points, types, type);
		}
	}
}

/// <summary>Point-in-polygon tests.</summary>
internal static class PolygonHitTest
{
	/// <summary>
	/// Whether <paramref name="point"/> is inside <paramref name="polygon"/> by its fill rule. An edge counts when
	/// <c>min(y0, y1) ≤ y &lt; max(y0, y1)</c> and the point is left of it, which makes left and top boundaries inside
	/// and right and bottom boundaries outside.
	/// </summary>
	public static bool Contains(Polygon polygon, PointF point)
	{
		int winding = Winding(polygon, point.X, point.Y);
		return polygon.FillRule == FillRule.NonZero ? winding != 0 : (winding & 1) != 0;
	}

	/// <summary>The winding number of the polygon around (x, y).</summary>
	public static int Winding(Polygon polygon, double x, double y)
	{
		int winding = 0;
		foreach (PointF[] contour in polygon.Contours)
		{
			int n = contour.Length;
			for (int i = 0, j = n - 1; i < n; j = i++)
			{
				double x0 = contour[j].X, y0 = contour[j].Y, x1 = contour[i].X, y1 = contour[i].Y;
				if (y0 <= y && y < y1)
				{
					if (x < x0 + ((y - y0) * (x1 - x0) / (y1 - y0)))
					{
						winding++;
					}
				}
				else if (y1 <= y && y < y0)
				{
					if (x < x0 + ((y - y0) * (x1 - x0) / (y1 - y0)))
					{
						winding--;
					}
				}
			}
		}

		return winding;
	}
}
