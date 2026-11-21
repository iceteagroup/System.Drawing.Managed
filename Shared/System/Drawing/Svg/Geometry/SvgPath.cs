// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing.Svg.Geometry;

/// <summary>Segment kinds of <see cref="SvgPath"/>. Arcs and quadratic curves are stored as cubics.</summary>
internal enum SvgPathCommand : byte
{
	MoveTo,
	LineTo,
	/// <summary>Cubic Bézier: two control points then the end point.</summary>
	CubicTo,
	/// <summary>Closes the current subpath (back to its MoveTo point).</summary>
	Close,
}

/// <summary>
/// Geometry in user space, built from path data or basic shapes. Independent from GDI+ so it can be
/// measured (length, point at length, vertices with tangents for markers) and transformed exactly;
/// converted to a <see cref="GraphicsPath"/> only for drawing.
/// </summary>
/// <remarks>
/// <para>
/// Points are stored flat: MoveTo/LineTo use 1 point, CubicTo 3, Close 0.
/// Every subpath starts with MoveTo. Arcs are converted to cubics per SVG 1.1 F.6 (endpoint → center
/// parameterization, at most 90° per cubic); quadratics are elevated to cubics exactly.
/// </para>
/// <para>
/// A path is built once and then only read. The measuring methods cache a length table on first use;
/// that cache is safe to build concurrently (the worst case is that two threads build it twice).
/// <see cref="Freeze"/> makes that guarantee explicit for paths shared between renders and threads (the geometry
/// cache of a document): every mutation of a frozen path throws.
/// </para>
/// <para>
/// Storage: two arrays with counts (no lists), sized by the builders' capacity hints where the size is known, so a
/// basic shape costs the path object and two exactly sized arrays.
/// </para>
/// </remarks>
internal sealed partial class SvgPath
{
	/// <summary>The largest distance, in user units, between an arc and its cubic approximation.</summary>
	private const double MaxArcError = 0.005;

	private SvgPathCommand[] commands;
	private Vector2[] points;
	private int commandCount;
	private int pointCount;
	private bool frozen;
	private CommandList? commandView;
	private PointList? pointView;

	// Command indices whose end point is not a marker vertex: MoveTos implied after a ClosePath, and the
	// joints between the cubics of one arc command.
	private HashSet<int>? nonVertices;

	// Lazily built measuring table; reset by every mutation.
	private volatile SvgPathMeasure? measure;

	/// <summary>Initializes a new instance of the <see cref="SvgPath"/> class (empty).</summary>
	public SvgPath()
		: this(4, 8)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SvgPath"/> class with room for the given numbers of commands and points.</summary>
	/// <param name="commandCapacity">The number of commands the path is expected to hold.</param>
	/// <param name="pointCapacity">The number of points the path is expected to hold.</param>
	public SvgPath(int commandCapacity, int pointCapacity)
	{
		this.commands = commandCapacity > 0 ? new SvgPathCommand[commandCapacity] : [];
		this.points = pointCapacity > 0 ? new Vector2[pointCapacity] : [];
	}

	/// <summary>Gets the commands.</summary>
	public IReadOnlyList<SvgPathCommand> Commands => this.commandView ??= new CommandList(this);

	/// <summary>Gets the points (see the class remarks for the layout).</summary>
	public IReadOnlyList<Vector2> Points => this.pointView ??= new PointList(this);

	/// <summary>Gets the commands without a list view (the hot paths of the renderer).</summary>
	public ReadOnlySpan<SvgPathCommand> CommandSpan => new(this.commands, 0, this.commandCount);

	/// <summary>Gets the points without a list view (the hot paths of the renderer).</summary>
	public ReadOnlySpan<Vector2> PointSpan => new(this.points, 0, this.pointCount);

	/// <summary>Gets the number of commands.</summary>
	public int CommandCount => this.commandCount;

	/// <summary>Gets the number of points.</summary>
	public int PointCount => this.pointCount;

	/// <summary>Gets a value indicating whether the path has no commands.</summary>
	public bool IsEmpty => this.commandCount == 0;

	/// <summary>Gets a value indicating whether the path is frozen (shared, read only).</summary>
	public bool IsFrozen => this.frozen;

	/// <summary>Gets an estimate of the memory the path holds, in bytes (for the bounds of geometry caches).</summary>
	public int EstimatedBytes => 96 + this.commands.Length + (this.points.Length * 8) + ((this.nonVertices?.Count ?? 0) * 16);

	/// <summary>
	/// Makes the path read only, with its arrays trimmed to their content: it may then be shared between renders and
	/// threads. Returns the path itself.
	/// </summary>
	/// <returns>This path.</returns>
	public SvgPath Freeze()
	{
		if (!this.frozen)
		{
			if (this.commands.Length != this.commandCount)
			{
				Array.Resize(ref this.commands, this.commandCount);
			}

			if (this.points.Length != this.pointCount)
			{
				Array.Resize(ref this.points, this.pointCount);
			}

			this.frozen = true;
		}

		return this;
	}

	/// <summary>
	/// Empties the path for reuse, keeping its arrays (the renderer's scratch paths, see
	/// <see cref="Rendering.RenderContext.RentPath"/>). Not allowed on a frozen path.
	/// </summary>
	public void Reset()
	{
		this.ThrowIfFrozen();
		this.commandCount = 0;
		this.pointCount = 0;
		this.nonVertices = null;
		this.measure = null;
	}

	/// <summary>Makes room for <paramref name="commands"/> more commands and <paramref name="points"/> more points.</summary>
	/// <param name="commands">The number of commands to add.</param>
	/// <param name="points">The number of points to add.</param>
	public void EnsureCapacity(int commands, int points)
	{
		this.ThrowIfFrozen();
		if (this.commandCount + commands > this.commands.Length)
		{
			Array.Resize(ref this.commands, this.commandCount + commands);
		}

		if (this.pointCount + points > this.points.Length)
		{
			Array.Resize(ref this.points, this.pointCount + points);
		}
	}

	/// <summary>Starts a new subpath at <paramref name="p"/>.</summary>
	public void MoveTo(Vector2 p)
	{
		this.AddCommand(SvgPathCommand.MoveTo);
		this.AddPoint(p);
	}

	/// <summary>
	/// Starts a new subpath. <paramref name="isImplicit"/> marks the MoveTo that path data implies when a
	/// ClosePath is followed by another drawing command: it is not a marker vertex.
	/// </summary>
	public void MoveTo(Vector2 p, bool isImplicit)
	{
		if (isImplicit)
		{
			this.ThrowIfFrozen();
			(this.nonVertices ??= new()).Add(this.commandCount);
		}

		this.MoveTo(p);
	}

	/// <summary>Appends a straight line.</summary>
	public void LineTo(Vector2 p)
	{
		this.AddCommand(SvgPathCommand.LineTo);
		this.AddPoint(p);
	}

	/// <summary>Appends a cubic Bézier.</summary>
	public void CubicTo(Vector2 c1, Vector2 c2, Vector2 p)
	{
		this.AddCommand(SvgPathCommand.CubicTo);
		if (this.pointCount + 3 > this.points.Length)
		{
			this.GrowPoints(3);
		}

		this.points[this.pointCount] = c1;
		this.points[this.pointCount + 1] = c2;
		this.points[this.pointCount + 2] = p;
		this.pointCount += 3;
	}

	/// <summary>Closes the current subpath.</summary>
	public void Close() => this.AddCommand(SvgPathCommand.Close);

	/// <summary>Appends a quadratic Bézier as an exactly equivalent cubic.</summary>
	public void QuadTo(Vector2 from, Vector2 c, Vector2 p)
	{
		// Degree elevation: C1 = P0 + 2/3 (C - P0), C2 = P + 2/3 (C - P).
		Vector2 c1 = from + ((c - from) * (2f / 3f));
		Vector2 c2 = p + ((c - p) * (2f / 3f));
		this.CubicTo(c1, c2, p);
	}

	/// <summary>
	/// Appends an SVG elliptical arc from <paramref name="from"/> to <paramref name="to"/> (SVG 1.1 F.6, with
	/// out-of-range radii correction). Nothing is appended when the end points are equal; a zero radius gives a line.
	/// </summary>
	public void ArcTo(Vector2 from, float rx, float ry, float xAxisRotationDegrees, bool largeArc, bool sweep, Vector2 to)
	{
		// F.6.2: identical end points omit the arc entirely.
		if (from == to)
		{
			return;
		}

		double rX = Math.Abs((double)rx);
		double rY = Math.Abs((double)ry);
		if (rX == 0 || rY == 0 || double.IsNaN(rX) || double.IsNaN(rY) || double.IsInfinity(rX) || double.IsInfinity(rY))
		{
			this.LineTo(to);
			return;
		}

		double phi = (double.IsNaN(xAxisRotationDegrees) || double.IsInfinity(xAxisRotationDegrees) ? 0d : xAxisRotationDegrees % 360d) * Math.PI / 180d;
		double cosPhi = Math.Cos(phi);
		double sinPhi = Math.Sin(phi);

		// F.6.5 step 1: (x1', y1').
		double dx2 = (from.X - (double)to.X) / 2d;
		double dy2 = (from.Y - (double)to.Y) / 2d;
		double x1p = (cosPhi * dx2) + (sinPhi * dy2);
		double y1p = (-sinPhi * dx2) + (cosPhi * dy2);

		// F.6.6: scale radii up when the ellipse cannot reach.
		double lambda = ((x1p * x1p) / (rX * rX)) + ((y1p * y1p) / (rY * rY));
		if (lambda > 1d)
		{
			double s = Math.Sqrt(lambda);
			rX *= s;
			rY *= s;
		}

		// F.6.5 step 2: (cx', cy').
		double rx2 = rX * rX;
		double ry2 = rY * rY;
		double num = (rx2 * ry2) - (rx2 * y1p * y1p) - (ry2 * x1p * x1p);
		double den = (rx2 * y1p * y1p) + (ry2 * x1p * x1p);
		double coef = den == 0 || num <= 0 ? 0d : Math.Sqrt(num / den);
		if (largeArc == sweep)
		{
			coef = -coef;
		}

		double cxp = coef * rX * y1p / rY;
		double cyp = -coef * rY * x1p / rX;

		// Step 3: (cx, cy).
		double cx = (cosPhi * cxp) - (sinPhi * cyp) + ((from.X + (double)to.X) / 2d);
		double cy = (sinPhi * cxp) + (cosPhi * cyp) + ((from.Y + (double)to.Y) / 2d);

		// Step 4: θ1 and Δθ.
		double ux = (x1p - cxp) / rX;
		double uy = (y1p - cyp) / rY;
		double vx = (-x1p - cxp) / rX;
		double vy = (-y1p - cyp) / rY;
		double theta1 = Math.Atan2(uy, ux);
		double delta = Math.Atan2((ux * vy) - (uy * vx), (ux * vx) + (uy * vy));
		if (!sweep && delta > 0)
		{
			delta -= 2d * Math.PI;
		}
		else if (sweep && delta < 0)
		{
			delta += 2d * Math.PI;
		}

		// Split into pieces of at most 90° (with a little slack so exact quarter arcs stay one piece). The radial
		// error of a cubic over an angle θ is about 2.7e-4 · r · (θ / 90°)⁶; large arcs get shorter pieces so that
		// it stays below MaxArcError user units.
		double maxStep = Math.PI / 2d;
		double maxRadius = Math.Max(rX, rY);
		double quarterError = 2.73e-4 * maxRadius;
		if (quarterError > MaxArcError)
		{
			maxStep *= Math.Pow(MaxArcError / quarterError, 1d / 6d);
		}

		int count = (int)Math.Ceiling((Math.Abs(delta) / maxStep) - 1e-7);
		count = count < 1 ? 1 : count > 256 ? 256 : count;

		double step = delta / count;
		double k = 4d / 3d * Math.Tan(step / 4d);
		double a = theta1;
		double cosA = Math.Cos(a);
		double sinA = Math.Sin(a);
		for (int i = 0; i < count; i++)
		{
			double b = a + step;
			double cosB = Math.Cos(b);
			double sinB = Math.Sin(b);

			// Unit circle control points, then scale, rotate and translate onto the ellipse.
			Vector2 c1 = Map(cosA - (k * sinA), sinA + (k * cosA));
			Vector2 c2 = Map(cosB + (k * sinB), sinB - (k * cosB));
			Vector2 end = i == count - 1 ? to : Map(cosB, sinB);
			if (i < count - 1)
			{
				// One arc command is one marker vertex.
				(this.nonVertices ??= new()).Add(this.commandCount);
			}

			this.CubicTo(c1, c2, end);

			a = b;
			cosA = cosB;
			sinA = sinB;
		}

		Vector2 Map(double x, double y)
		{
			double ex = x * rX;
			double ey = y * rY;
			return new Vector2((float)((cosPhi * ex) - (sinPhi * ey) + cx), (float)((sinPhi * ex) + (cosPhi * ey) + cy));
		}
	}

	/// <summary>Returns a transformed copy.</summary>
	public SvgPath Transform(Matrix3x2 matrix)
	{
		var result = new SvgPath(this.commandCount, this.pointCount);
		Array.Copy(this.commands, result.commands, this.commandCount);
		result.commandCount = this.commandCount;
		for (int i = 0; i < this.pointCount; i++)
		{
			result.points[i] = Vector2.Transform(this.points[i], matrix);
		}

		result.pointCount = this.pointCount;

		if (this.nonVertices != null)
		{
			result.nonVertices = new HashSet<int>(this.nonVertices);
		}

		return result;
	}

	/// <summary>
	/// Converts to a GDI+ path with the given fill rule. The caller disposes it. Points are copied exactly
	/// (no compression of repeated points); MoveTo-only subpaths are skipped, and a subpath that only closes
	/// gets a zero-length line so that line caps can be drawn for it.
	/// </summary>
	public GraphicsPath ToGraphicsPath(FillMode fillMode)
	{
		int count = this.GetDrawingPointCount();
		var pts = new PointF[count];
		var types = new byte[count];
		this.WriteDrawingPoints(pts, types);
		return new GraphicsPath(pts, types, fillMode);
	}

	/// <summary>
	/// Returns the number of points that <see cref="WriteDrawingPoints"/> writes (the points of
	/// <see cref="ToGraphicsPath"/>).
	/// </summary>
	/// <returns>The number of points.</returns>
	public int GetDrawingPointCount()
	{
		int count = 0;
		bool figureOpen = false;
		bool haveStart = false;
		for (int i = 0; i < this.commandCount; i++)
		{
			switch (this.commands[i])
			{
				case SvgPathCommand.MoveTo:
					haveStart = true;
					figureOpen = false;
					break;
				case SvgPathCommand.LineTo:
					count += figureOpen ? 1 : 2;
					figureOpen = true;
					break;
				case SvgPathCommand.CubicTo:
					count += figureOpen ? 3 : 4;
					figureOpen = true;
					break;
				case SvgPathCommand.Close:
					if (haveStart)
					{
						count += figureOpen ? 0 : 2;
						figureOpen = false;
					}

					break;
			}
		}

		return count;
	}

	/// <summary>
	/// Writes the GDI+ path points and types of the path (see <see cref="ToGraphicsPath"/>) into the given buffers,
	/// which hold at least <see cref="GetDrawingPointCount"/> entries. Points are copied exactly (no compression of
	/// repeated points); MoveTo-only subpaths are skipped, and a subpath that only closes gets a zero-length line so
	/// that line caps can be drawn for it.
	/// </summary>
	/// <param name="pts">The points.</param>
	/// <param name="types">The point types.</param>
	/// <returns>The number of points written.</returns>
	public int WriteDrawingPoints(Span<PointF> pts, Span<byte> types)
	{
		int n = 0;
		int pi = 0;
		Vector2 start = Vector2.Zero;
		bool figureOpen = false;
		bool haveStart = false;
		const byte closeFlag = (byte)PathPointType.CloseSubpath;
		const byte startType = (byte)PathPointType.Start;
		const byte lineType = (byte)PathPointType.Line;
		const byte bezierType = (byte)PathPointType.Bezier3;
		Vector2[] source = this.points;

		for (int i = 0; i < this.commandCount; i++)
		{
			switch (this.commands[i])
			{
				case SvgPathCommand.MoveTo:
					start = source[pi++];
					haveStart = true;
					figureOpen = false;
					break;

				case SvgPathCommand.LineTo:
					if (!figureOpen)
					{
						pts[n] = new PointF(start.X, start.Y);
						types[n++] = startType;
						figureOpen = true;
					}

					pts[n] = new PointF(source[pi].X, source[pi].Y);
					types[n++] = lineType;
					pi++;
					break;

				case SvgPathCommand.CubicTo:
					if (!figureOpen)
					{
						pts[n] = new PointF(start.X, start.Y);
						types[n++] = startType;
						figureOpen = true;
					}

					for (int k = 0; k < 3; k++, pi++)
					{
						pts[n] = new PointF(source[pi].X, source[pi].Y);
						types[n++] = bezierType;
					}

					break;

				case SvgPathCommand.Close:
					if (!haveStart)
					{
						break;
					}

					if (!figureOpen)
					{
						pts[n] = new PointF(start.X, start.Y);
						types[n++] = startType;
						pts[n] = new PointF(start.X, start.Y);
						types[n++] = lineType;
					}

					types[n - 1] |= closeFlag;
					figureOpen = false;
					break;
			}
		}

		return n;
	}

	/// <summary>The tight bounding box of the geometry (curve extrema, not control points), optionally transformed first. Empty for empty paths.</summary>
	public RectangleF GetBounds(Matrix3x2? transform = null)
	{
		if (this.pointCount == 0)
		{
			return RectangleF.Empty;
		}

		Matrix3x2 m = transform ?? Matrix3x2.Identity;
		bool identity = m.IsIdentity;
		float minX = float.PositiveInfinity, minY = float.PositiveInfinity;
		float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
		Vector2 current = Vector2.Zero;
		int pi = 0;

		for (int i = 0; i < this.commandCount; i++)
		{
			switch (this.commands[i])
			{
				case SvgPathCommand.MoveTo:
				case SvgPathCommand.LineTo:
					current = Map(this.points[pi++]);
					Include(current);
					break;

				case SvgPathCommand.CubicTo:
					Vector2 c1 = Map(this.points[pi]);
					Vector2 c2 = Map(this.points[pi + 1]);
					Vector2 p = Map(this.points[pi + 2]);
					pi += 3;
					Include(p);
					CubicExtrema(current.X, c1.X, c2.X, p.X, ref minX, ref maxX);
					CubicExtrema(current.Y, c1.Y, c2.Y, p.Y, ref minY, ref maxY);
					current = p;
					break;
			}
		}

		return RectangleF.FromLTRB(minX, minY, maxX, maxY);

		Vector2 Map(Vector2 v) => identity ? v : Vector2.Transform(v, m);

		void Include(Vector2 v)
		{
			minX = Math.Min(minX, v.X);
			minY = Math.Min(minY, v.Y);
			maxX = Math.Max(maxX, v.X);
			maxY = Math.Max(maxY, v.Y);
		}
	}

	/// <summary>
	/// Extends [min, max] with the interior extrema of a 1D cubic Bézier: the roots in (0, 1) of its
	/// derivative a t² + b t + c with a = 3(−p0 + 3p1 − 3p2 + p3), b = 6(p0 − 2p1 + p2), c = 3(p1 − p0).
	/// </summary>
	private static void CubicExtrema(float p0, float p1, float p2, float p3, ref float min, ref float max)
	{
		// Control points inside the hull of the end points cannot create extrema.
		double lo = Math.Min(p0, p3), hi = Math.Max(p0, p3);
		if (p1 >= lo && p1 <= hi && p2 >= lo && p2 <= hi)
		{
			return;
		}

		double a = 3d * (-p0 + (3d * p1) - (3d * p2) + p3);
		double b = 6d * (p0 - (2d * p1) + p2);
		double c = 3d * ((double)p1 - p0);
		double scale = Math.Max(Math.Max(Math.Abs(a), Math.Abs(b)), Math.Abs(c));
		if (scale == 0)
		{
			return;
		}

		if (Math.Abs(a) <= scale * 1e-12)
		{
			if (b != 0)
			{
				Check(-c / b, ref min, ref max);
			}

			return;
		}

		double disc = (b * b) - (4d * a * c);
		if (disc < 0)
		{
			return;
		}

		double sq = Math.Sqrt(disc);

		// Numerically stable quadratic roots.
		double q = -0.5d * (b + (b >= 0 ? sq : -sq));
		Check(q / a, ref min, ref max);
		if (q != 0)
		{
			Check(c / q, ref min, ref max);
		}

		void Check(double t, ref float mn, ref float mx)
		{
			if (t > 0 && t < 1)
			{
				double u = 1d - t;
				float v = (float)((u * u * u * p0) + (3d * u * u * t * p1) + (3d * u * t * t * p2) + (t * t * t * p3));
				mn = Math.Min(mn, v);
				mx = Math.Max(mx, v);
			}
		}
	}

	private void AddCommand(SvgPathCommand command)
	{
		this.ThrowIfFrozen();
		this.measure = null;
		if (this.commandCount == this.commands.Length)
		{
			Array.Resize(ref this.commands, Math.Max(4, this.commands.Length * 2));
		}

		this.commands[this.commandCount++] = command;
	}

	private void AddPoint(Vector2 p)
	{
		if (this.pointCount == this.points.Length)
		{
			this.GrowPoints(1);
		}

		this.points[this.pointCount++] = p;
	}

	private void GrowPoints(int extra)
	{
		Array.Resize(ref this.points, Math.Max(this.pointCount + extra, Math.Max(8, this.points.Length * 2)));
	}

	private void ThrowIfFrozen()
	{
		if (this.frozen)
		{
			throw new InvalidOperationException("The path is shared and read only.");
		}
	}

	/// <summary>Returns true when the end point of the command is a marker vertex.</summary>
	private bool IsVertex(int commandIndex) => this.nonVertices == null || !this.nonVertices.Contains(commandIndex);

	/// <summary>A read-only list view of the commands (it follows the path as it grows).</summary>
	private sealed class CommandList : IReadOnlyList<SvgPathCommand>
	{
		private readonly SvgPath path;

		public CommandList(SvgPath path)
		{
			this.path = path;
		}

		public int Count => this.path.commandCount;

		public SvgPathCommand this[int index] => (uint)index < (uint)this.path.commandCount ? this.path.commands[index] : throw new ArgumentOutOfRangeException(nameof(index));

		public IEnumerator<SvgPathCommand> GetEnumerator()
		{
			for (int i = 0; i < this.path.commandCount; i++)
			{
				yield return this.path.commands[i];
			}
		}

		Collections.IEnumerator Collections.IEnumerable.GetEnumerator() => this.GetEnumerator();
	}

	/// <summary>A read-only list view of the points (it follows the path as it grows).</summary>
	private sealed class PointList : IReadOnlyList<Vector2>
	{
		private readonly SvgPath path;

		public PointList(SvgPath path)
		{
			this.path = path;
		}

		public int Count => this.path.pointCount;

		public Vector2 this[int index] => (uint)index < (uint)this.path.pointCount ? this.path.points[index] : throw new ArgumentOutOfRangeException(nameof(index));

		public IEnumerator<Vector2> GetEnumerator()
		{
			for (int i = 0; i < this.path.pointCount; i++)
			{
				yield return this.path.points[i];
			}
		}

		Collections.IEnumerator Collections.IEnumerable.GetEnumerator() => this.GetEnumerator();
	}
}

/// <summary>A path vertex for marker placement.</summary>
/// <param name="Point">The vertex position.</param>
/// <param name="InAngle">Direction of the path coming into the vertex (radians). At the start of an open subpath it equals <paramref name="OutAngle"/>.</param>
/// <param name="OutAngle">Direction of the path going out of the vertex (radians). At the end of an open subpath it equals <paramref name="InAngle"/>.</param>
/// <param name="Kind">Start (first vertex of the path), End (last vertex) or Mid. A single vertex is Start; it also takes marker-end.</param>
internal readonly record struct SvgPathVertex(Vector2 Point, float InAngle, float OutAngle, SvgVertexKind Kind)
{
	/// <summary>
	/// Gets the marker orientation for <c>orient="auto"</c> (radians): the direction half way between
	/// <see cref="InAngle"/> and <see cref="OutAngle"/> (SVG 2 §13.7.4), which is the path direction at the
	/// ends of open subpaths.
	/// </summary>
	public float Angle => Bisect(this.InAngle, this.OutAngle);

	/// <summary>Returns the direction half way from <paramref name="a"/> to <paramref name="b"/>, turning the short way.</summary>
	internal static float Bisect(float a, float b)
	{
		double diff = b - a;
		while (diff > Math.PI)
		{
			diff -= 2d * Math.PI;
		}

		while (diff <= -Math.PI)
		{
			diff += 2d * Math.PI;
		}

		return (float)(a + (diff / 2d));
	}
}

/// <summary>The marker a vertex gets.</summary>
internal enum SvgVertexKind : byte { Start, Mid, End }
