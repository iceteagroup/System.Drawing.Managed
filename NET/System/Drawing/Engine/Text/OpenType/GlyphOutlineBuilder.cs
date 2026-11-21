// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// Collects path commands into a <see cref="GlyphOutline"/>. Enforces <see cref="FontLimits.MaxGlyphSegments"/> and
/// inserts the implicit MoveTo/Close a well-formed figure needs.
/// </summary>
internal sealed class GlyphOutlineBuilder : IPathSink
{
	private readonly List<OutlineVerb> verbs = new();
	private readonly List<PointF> points = new();
	private bool open;
	private PointF current;

	/// <summary>Gets the current point.</summary>
	public PointF CurrentPoint => this.current;

	/// <summary>Gets the number of verbs so far.</summary>
	public int Count => this.verbs.Count;

	/// <summary>Clears the builder for reuse.</summary>
	public void Clear()
	{
		this.verbs.Clear();
		this.points.Clear();
		this.open = false;
		this.current = default;
	}

	/// <inheritdoc/>
	public void MoveTo(PointF point)
	{
		if (this.open)
		{
			this.Close();
		}

		this.Add(OutlineVerb.MoveTo);
		this.points.Add(point);
		this.current = point;
		this.open = true;
	}

	/// <inheritdoc/>
	public void LineTo(PointF point)
	{
		this.EnsureOpen();
		this.Add(OutlineVerb.LineTo);
		this.points.Add(point);
		this.current = point;
	}

	/// <inheritdoc/>
	public void QuadraticTo(PointF control, PointF end)
	{
		this.EnsureOpen();
		this.Add(OutlineVerb.QuadraticTo);
		this.points.Add(control);
		this.points.Add(end);
		this.current = end;
	}

	/// <inheritdoc/>
	public void CubicTo(PointF control1, PointF control2, PointF end)
	{
		this.EnsureOpen();
		this.Add(OutlineVerb.CubicTo);
		this.points.Add(control1);
		this.points.Add(control2);
		this.points.Add(end);
		this.current = end;
	}

	/// <inheritdoc/>
	public void Close()
	{
		if (this.open)
		{
			this.Add(OutlineVerb.Close);
			this.open = false;
		}
	}

	/// <summary>Closes any open figure and returns the outline.</summary>
	public GlyphOutline ToOutline()
	{
		this.Close();
		if (this.verbs.Count == 0)
		{
			return GlyphOutline.Empty;
		}

		PointF[] pts = this.points.ToArray();
		OutlineVerb[] vs = this.verbs.ToArray();
		return new GlyphOutline(vs, pts, ComputeControlBounds(pts), ComputeExactBounds(vs, pts));
	}

	private void EnsureOpen()
	{
		if (!this.open)
		{
			this.MoveTo(this.current);
		}
	}

	private void Add(OutlineVerb verb)
	{
		if (this.verbs.Count >= FontLimits.MaxGlyphSegments)
		{
			throw BigEndian.Invalid("The glyph has too many segments.");
		}

		this.verbs.Add(verb);
	}

	private static RectangleF ComputeControlBounds(PointF[] pts)
	{
		float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
		foreach (PointF p in pts)
		{
			minX = Math.Min(minX, p.X);
			minY = Math.Min(minY, p.Y);
			maxX = Math.Max(maxX, p.X);
			maxY = Math.Max(maxY, p.Y);
		}

		return pts.Length == 0 ? RectangleF.Empty : RectangleF.FromLTRB(minX, minY, maxX, maxY);
	}

	private static RectangleF ComputeExactBounds(OutlineVerb[] verbs, PointF[] pts)
	{
		var box = new Box(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
		PointF cur = default;
		int pi = 0;
		Span<double> ts = stackalloc double[4];
		foreach (OutlineVerb v in verbs)
		{
			switch (v)
			{
				case OutlineVerb.MoveTo:
				case OutlineVerb.LineTo:
					cur = pts[pi++];
					box.Add(cur.X, cur.Y);
					break;

				case OutlineVerb.QuadraticTo:
				{
					PointF c = pts[pi], e = pts[pi + 1];
					pi += 2;
					box.Add(e.X, e.Y);
					if (!box.Contains(c.X, c.Y))
					{
						// Only a control point outside the box so far can push an extremum outside it.
						AddQuadExtrema(ref box, cur, c, e);
					}

					cur = e;
					break;
				}

				case OutlineVerb.CubicTo:
				{
					PointF c1 = pts[pi], c2 = pts[pi + 1], e = pts[pi + 2];
					pi += 3;
					box.Add(e.X, e.Y);
					if (!box.Contains(c1.X, c1.Y) || !box.Contains(c2.X, c2.Y))
					{
						int n = Roots(cur.X, c1.X, c2.X, e.X, ts);
						n += Roots(cur.Y, c1.Y, c2.Y, e.Y, ts.Slice(n));
						for (int i = 0; i < n; i++)
						{
							double t = ts[i], u = 1 - t;
							double b0 = u * u * u, b1 = 3 * u * u * t, b2 = 3 * u * t * t, b3 = t * t * t;
							box.Add(
								(float)((b0 * cur.X) + (b1 * c1.X) + (b2 * c2.X) + (b3 * e.X)),
								(float)((b0 * cur.Y) + (b1 * c1.Y) + (b2 * c2.Y) + (b3 * e.Y)));
						}
					}

					cur = e;
					break;
				}
			}
		}

		return box.MinX > box.MaxX ? RectangleF.Empty : RectangleF.FromLTRB(box.MinX, box.MinY, box.MaxX, box.MaxY);
	}

	private static void AddQuadExtrema(ref Box box, PointF p0, PointF c, PointF p1)
	{
		float dx = p0.X - (2 * c.X) + p1.X;
		if (dx != 0)
		{
			float t = (p0.X - c.X) / dx;
			if (t > 0 && t < 1)
			{
				box.Add(Quad(p0.X, c.X, p1.X, t), Quad(p0.Y, c.Y, p1.Y, t));
			}
		}

		float dy = p0.Y - (2 * c.Y) + p1.Y;
		if (dy != 0)
		{
			float t = (p0.Y - c.Y) / dy;
			if (t > 0 && t < 1)
			{
				box.Add(Quad(p0.X, c.X, p1.X, t), Quad(p0.Y, c.Y, p1.Y, t));
			}
		}
	}

	private static float Quad(float a, float b, float c, float t)
	{
		float u = 1 - t;
		return (u * u * a) + (2 * u * t * b) + (t * t * c);
	}

	// Roots in (0, 1) of the derivative of a cubic Bézier coordinate: a t^2 + b t + c.
	private static int Roots(double p0, double p1, double p2, double p3, Span<double> result)
	{
		double a = 3 * (-p0 + (3 * p1) - (3 * p2) + p3);
		double b = 6 * (p0 - (2 * p1) + p2);
		double c = 3 * (p1 - p0);
		int n = 0;
		if (Math.Abs(a) < 1e-12)
		{
			if (Math.Abs(b) > 1e-12)
			{
				double t = -c / b;
				if (t > 0 && t < 1)
				{
					result[n++] = t;
				}
			}

			return n;
		}

		double disc = (b * b) - (4 * a * c);
		if (disc < 0)
		{
			return 0;
		}

		double sq = Math.Sqrt(disc);
		double t1 = (-b + sq) / (2 * a), t2 = (-b - sq) / (2 * a);
		if (t1 > 0 && t1 < 1)
		{
			result[n++] = t1;
		}

		if (t2 > 0 && t2 < 1)
		{
			result[n++] = t2;
		}

		return n;
	}

	private struct Box
	{
		public float MinX;
		public float MinY;
		public float MaxX;
		public float MaxY;

		public Box(float minX, float minY, float maxX, float maxY)
		{
			this.MinX = minX;
			this.MinY = minY;
			this.MaxX = maxX;
			this.MaxY = maxY;
		}

		public void Add(float x, float y)
		{
			if (x < this.MinX)
			{
				this.MinX = x;
			}

			if (x > this.MaxX)
			{
				this.MaxX = x;
			}

			if (y < this.MinY)
			{
				this.MinY = y;
			}

			if (y > this.MaxY)
			{
				this.MaxY = y;
			}
		}

		public readonly bool Contains(float x, float y) => x >= this.MinX && x <= this.MaxX && y >= this.MinY && y <= this.MaxY;
	}
}
