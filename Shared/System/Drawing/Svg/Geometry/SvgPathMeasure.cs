// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Geometry;

/// <summary>
/// An immutable measuring table for an <see cref="SvgPath"/>: every drawing segment (lines, cubics and the
/// closing lines) with its cumulative length, and for cubics a small arc-length table. Built once per path.
/// </summary>
/// <remarks>
/// Cubic lengths use 5-point Gauss-Legendre quadrature with adaptive subdivision; each cubic is split into
/// <see cref="Pieces"/> equal parameter intervals whose cumulative lengths are stored, and a point at a given
/// length is found inside its interval with a few Newton steps.
/// </remarks>
internal sealed class SvgPathMeasure
{
	/// <summary>The number of parameter intervals per cubic in the arc-length table.</summary>
	internal const int Pieces = 8;

	// Gauss-Legendre 5-point abscissae and weights on [-1, 1].
	private static readonly double[] GaussX = { 0d, -0.5384693101056831, 0.5384693101056831, -0.9061798459386640, 0.9061798459386640 };
	private static readonly double[] GaussW = { 0.5688888888888889, 0.4786286704993665, 0.4786286704993665, 0.2369268850561891, 0.2369268850561891 };

	private readonly Segment[] segments;
	private readonly float[] pieceEnds;

	private SvgPathMeasure(Segment[] segments, float[] pieceEnds, float length)
	{
		this.segments = segments;
		this.pieceEnds = pieceEnds;
		this.Length = length;
	}

	/// <summary>Gets the total length.</summary>
	public float Length { get; }

	/// <summary>Gets the number of drawing segments.</summary>
	public int SegmentCount => this.segments.Length;

	/// <summary>Builds the table for a path.</summary>
	public static SvgPathMeasure Build(SvgPath path)
	{
		ReadOnlySpan<SvgPathCommand> commands = path.CommandSpan;
		ReadOnlySpan<Vector2> points = path.PointSpan;
		var segments = new List<Segment>(commands.Length);
		var pieces = new List<float>();
		Vector2 current = Vector2.Zero, start = Vector2.Zero;
		int pi = 0;
		double total = 0;

		for (int i = 0; i < commands.Length; i++)
		{
			switch (commands[i])
			{
				case SvgPathCommand.MoveTo:
					current = start = points[pi++];
					break;

				case SvgPathCommand.LineTo:
					AddLine(current, points[pi]);
					current = points[pi++];
					break;

				case SvgPathCommand.Close:
					AddLine(current, start);
					current = start;
					break;

				case SvgPathCommand.CubicTo:
				{
					Vector2 c1 = points[pi], c2 = points[pi + 1], p = points[pi + 2];
					pi += 3;
					int offset = pieces.Count;
					double cumulative = 0;
					for (int k = 0; k < Pieces; k++)
					{
						cumulative += AdaptiveLength(current, c1, c2, p, (double)k / Pieces, (double)(k + 1) / Pieces, 0);
						pieces.Add((float)cumulative);
					}

					segments.Add(new Segment(false, current, c1, c2, p, (float)total, (float)cumulative, offset));
					total += cumulative;
					current = p;
					break;
				}
			}
		}

		return new SvgPathMeasure(segments.ToArray(), pieces.ToArray(), (float)total);

		void AddLine(Vector2 a, Vector2 b)
		{
			float length = Vector2.Distance(a, b);
			segments.Add(new Segment(true, a, a, b, b, (float)total, length, -1));
			total += length;
		}
	}

	/// <summary>Returns the point and direction (radians) at <paramref name="distance"/>, per SVG 2 §9.4.</summary>
	public (Vector2 Point, float Angle) GetPointAtLength(float distance)
	{
		Segment[] segs = this.segments;
		if (segs.Length == 0)
		{
			return (Vector2.Zero, 0f);
		}

		if (float.IsNaN(distance) || distance <= 0)
		{
			int first = FirstNonZero(segs);
			return (segs[0].P0, first < 0 ? 0f : StartAngle(segs[first]));
		}

		if (distance >= this.Length)
		{
			int last = LastNonZero(segs);
			return (segs[segs.Length - 1].P3, last < 0 ? 0f : EndAngle(segs[last]));
		}

		// The first segment whose end lies beyond the distance (segments are end-point exclusive, which skips zero-length ones).
		int lo = 0, hi = segs.Length - 1;
		while (lo < hi)
		{
			int mid = (lo + hi) >> 1;
			if (segs[mid].Start + segs[mid].Length > distance)
			{
				hi = mid;
			}
			else
			{
				lo = mid + 1;
			}
		}

		ref readonly Segment s = ref segs[lo];
		float local = distance - s.Start;
		if (s.IsLine)
		{
			float t = s.Length > 0 ? local / s.Length : 0f;
			Vector2 d = s.P3 - s.P0;
			return (s.P0 + (d * t), (float)Math.Atan2(d.Y, d.X));
		}

		// Find the piece, then refine t with Newton steps on the arc length.
		int piece = 0;
		float pieceStart = 0;
		while (piece < Pieces - 1 && this.pieceEnds[s.PieceOffset + piece] <= local)
		{
			pieceStart = this.pieceEnds[s.PieceOffset + piece];
			piece++;
		}

		float pieceLength = this.pieceEnds[s.PieceOffset + piece] - pieceStart;
		double t0 = (double)piece / Pieces;
		double t1 = (double)(piece + 1) / Pieces;
		double target = local - pieceStart;
		double tt = pieceLength > 0 ? t0 + ((t1 - t0) * target / pieceLength) : t0;
		for (int iteration = 0; iteration < 6; iteration++)
		{
			double f = GaussLength(s.P0, s.P1, s.P2, s.P3, t0, tt) - target;
			Vector2 derivative = Derivative(s.P0, s.P1, s.P2, s.P3, tt);
			double speed = derivative.Length();
			if (speed < 1e-9)
			{
				break;
			}

			double next = tt - (f / speed);
			next = next < t0 ? t0 : next > t1 ? t1 : next;
			if (Math.Abs(next - tt) < 1e-9)
			{
				tt = next;
				break;
			}

			tt = next;
		}

		return (Evaluate(s.P0, s.P1, s.P2, s.P3, tt), Tangent(s.P0, s.P1, s.P2, s.P3, tt));
	}

	/// <summary>Returns the cubic's position at <paramref name="t"/>.</summary>
	internal static Vector2 Evaluate(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, double t)
	{
		double u = 1d - t;
		double a = u * u * u, b = 3d * u * u * t, c = 3d * u * t * t, d = t * t * t;
		return new Vector2(
			(float)((a * p0.X) + (b * p1.X) + (c * p2.X) + (d * p3.X)),
			(float)((a * p0.Y) + (b * p1.Y) + (c * p2.Y) + (d * p3.Y)));
	}

	/// <summary>Returns the direction (radians) of a cubic at <paramref name="t"/>, with fallbacks where the derivative vanishes.</summary>
	internal static float Tangent(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, double t)
	{
		if (t <= 0)
		{
			return StartDirection(p0, p1, p2, p3);
		}

		if (t >= 1)
		{
			return EndDirection(p0, p1, p2, p3);
		}

		Vector2 d = Derivative(p0, p1, p2, p3, t);
		if (d.LengthSquared() > 1e-12f)
		{
			return (float)Math.Atan2(d.Y, d.X);
		}

		// A cusp: the direction between the incoming and outgoing directions.
		Vector2 before = Derivative(p0, p1, p2, p3, Math.Max(0, t - 1e-4));
		Vector2 after = Derivative(p0, p1, p2, p3, Math.Min(1, t + 1e-4));
		Vector2 sum = Vector2.Normalize(before) + Vector2.Normalize(after);
		return sum.LengthSquared() > 1e-12f ? (float)Math.Atan2(sum.Y, sum.X) : (float)Math.Atan2(after.Y, after.X);
	}

	/// <summary>The direction coming out of a cubic's start point (first distinct control point).</summary>
	internal static float StartDirection(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
	{
		Vector2 d = p1 - p0;
		if (d == Vector2.Zero)
		{
			d = p2 - p0;
		}

		if (d == Vector2.Zero)
		{
			d = p3 - p0;
		}

		return (float)Math.Atan2(d.Y, d.X);
	}

	/// <summary>The direction coming into a cubic's end point.</summary>
	internal static float EndDirection(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
	{
		Vector2 d = p3 - p2;
		if (d == Vector2.Zero)
		{
			d = p3 - p1;
		}

		if (d == Vector2.Zero)
		{
			d = p3 - p0;
		}

		return (float)Math.Atan2(d.Y, d.X);
	}

	private static int FirstNonZero(Segment[] segs)
	{
		for (int i = 0; i < segs.Length; i++)
		{
			if (!segs[i].IsZero)
			{
				return i;
			}
		}

		return -1;
	}

	private static int LastNonZero(Segment[] segs)
	{
		for (int i = segs.Length - 1; i >= 0; i--)
		{
			if (!segs[i].IsZero)
			{
				return i;
			}
		}

		return -1;
	}

	private static float StartAngle(in Segment s) => s.IsLine ? (float)Math.Atan2(s.P3.Y - s.P0.Y, s.P3.X - s.P0.X) : StartDirection(s.P0, s.P1, s.P2, s.P3);

	private static float EndAngle(in Segment s) => s.IsLine ? (float)Math.Atan2(s.P3.Y - s.P0.Y, s.P3.X - s.P0.X) : EndDirection(s.P0, s.P1, s.P2, s.P3);

	private static Vector2 Derivative(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, double t)
	{
		double u = 1d - t;
		double a = 3d * u * u, b = 6d * u * t, c = 3d * t * t;
		return new Vector2(
			(float)((a * (p1.X - p0.X)) + (b * (p2.X - p1.X)) + (c * (p3.X - p2.X))),
			(float)((a * (p1.Y - p0.Y)) + (b * (p2.Y - p1.Y)) + (c * (p3.Y - p2.Y))));
	}

	private static double Speed(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, double t)
	{
		double u = 1d - t;
		double a = 3d * u * u, b = 6d * u * t, c = 3d * t * t;
		double x = (a * ((double)p1.X - p0.X)) + (b * ((double)p2.X - p1.X)) + (c * ((double)p3.X - p2.X));
		double y = (a * ((double)p1.Y - p0.Y)) + (b * ((double)p2.Y - p1.Y)) + (c * ((double)p3.Y - p2.Y));
		return Math.Sqrt((x * x) + (y * y));
	}

	/// <summary>The arc length of a cubic between parameters <paramref name="t0"/> and <paramref name="t1"/> (5-point Gauss-Legendre).</summary>
	private static double GaussLength(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, double t0, double t1)
	{
		double half = (t1 - t0) / 2d, mid = (t1 + t0) / 2d, sum = 0;
		for (int i = 0; i < 5; i++)
		{
			sum += GaussW[i] * Speed(p0, p1, p2, p3, mid + (half * GaussX[i]));
		}

		return sum * half;
	}

	private static double AdaptiveLength(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, double t0, double t1, int depth)
	{
		double whole = GaussLength(p0, p1, p2, p3, t0, t1);
		double tm = (t0 + t1) / 2d;
		double left = GaussLength(p0, p1, p2, p3, t0, tm);
		double right = GaussLength(p0, p1, p2, p3, tm, t1);
		double split = left + right;
		if (depth >= 10 || Math.Abs(split - whole) <= 1e-7 * Math.Max(split, 1e-3))
		{
			return split;
		}

		return AdaptiveLength(p0, p1, p2, p3, t0, tm, depth + 1) + AdaptiveLength(p0, p1, p2, p3, tm, t1, depth + 1);
	}

	/// <summary>A drawing segment. Lines store their end points in P0 and P3 (and copies in P1, P2).</summary>
	private readonly struct Segment
	{
		public readonly Vector2 P0, P1, P2, P3;
		public readonly float Start;
		public readonly float Length;
		public readonly int PieceOffset;
		public readonly bool IsLine;

		public Segment(bool isLine, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float start, float length, int pieceOffset)
		{
			this.IsLine = isLine;
			this.P0 = p0;
			this.P1 = p1;
			this.P2 = p2;
			this.P3 = p3;
			this.Start = start;
			this.Length = length;
			this.PieceOffset = pieceOffset;
		}

		public bool IsZero => this.Length == 0;
	}
}
