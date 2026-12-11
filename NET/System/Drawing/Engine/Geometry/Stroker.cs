// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Memory;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Geometry;

/// <summary>
/// Strokes paths with a <see cref="PenDescription"/>: the outline of the pen swept along the path, as a polygon
/// filled with the non-zero rule.
/// </summary>
/// <remarks>
/// <para><b>Spaces.</b> The path is flattened in device space (tolerance in device pixels). With a pen transform or a
/// non-uniform world transform, the device nib is the pen's disc mapped by <c>M = pen.Transform × world</c> (linear
/// parts); the flattened points are mapped back by <c>M⁻¹</c> into "nib space", where the nib is a disc of the pen
/// width, stroked there, and the outline is mapped by <c>M</c> to the device. So pen transforms and non-uniform scales
/// stretch joins and caps the same way they stretch the width. Dash lengths are measured in nib space.</para>
/// <para><b>Hairlines</b>: a pen of width 0, or whose nib is at most one device pixel across in
/// every direction (<c>width × σmax(M) ≤ 1</c>), is not outlined: the flattened, dashed path is returned as device
/// polylines for the rasterizer to draw one pixel wide. Caps and joins do not apply, except anchor and custom caps,
/// which are still filled (scaled as if the pen were one pixel wide). Dashes of a hairline use one device pixel as
/// the pen width.</para>
/// <para><b>Outline construction.</b> Each figure (or dash) becomes one "ribbon" contour per band: the offset line on
/// the left side forward, the end cap, the right side backward, the start cap (closed figures: one loop per side).
/// At a join the side on the outside of the turn follows the join shape; the inside goes through the offset lines'
/// intersection when it lies within both segments, and otherwise pivots through the vertex. As a chain, every ribbon
/// is then the sum of positively oriented pieces (one quad per segment, one wedge per join, one per cap), so its
/// winding number is never of mixed sign and the non-zero fill is exactly their union: overlapping pieces, very
/// short segments and segments that double back (180 degrees) never cancel out. Separate pieces
/// (anchor/custom caps, dots) are emitted with the same orientation.</para>
/// <para><b>Joins.</b> Miter: the tip when <c>1 / cos(θ/2) ≤ MiterLimit</c> (θ the turn angle), otherwise the miter
/// is clipped by the line perpendicular to the bisector at <c>MiterLimit × half width</c> from the vertex (GDI+
/// <c>LineJoin.Miter</c>, e.g. a reversal extends MiterLimit × half width). MiterClipped: the tip, or a bevel when
/// the limit is exceeded. Round: an arc. Bevel: the chord. Joins whose miter would add less than tolerance / 2 are
/// drawn as bevels.</para>
/// <para><b>Limits.</b> At most <see cref="MaxArcSegments"/> chords per arc, <see cref="MaxDashes"/> dashes per call
/// (beyond, the figure is drawn solid) and <see cref="MaxPoints"/> output points (further figures are dropped).
/// Figures with non-finite points are skipped. With a device clip, the parts of dashed figures farther than the
/// pen's reach from the clip are skipped (the dash phase advances arithmetically), so long dashed lines that are
/// mostly off-screen neither cost time nor hit the dash limit.</para>
/// </remarks>
internal sealed class Stroker
{
	/// <summary>Maximum chords per arc (round joins and caps).</summary>
	public const int MaxArcSegments = 256;

	/// <summary>Maximum dashes per stroke call; a figure that would exceed it is drawn solid. With a device clip,
	/// only dashes near the clip count.</summary>
	public const int MaxDashes = 1 << 17;

	/// <summary>Maximum output points per stroke call.</summary>
	public const int MaxPoints = 1 << 21;

	/// <summary>The largest buffer (in elements) the per-thread scratch cache keeps (64 KB per array of doubles).</summary>
	private const int MaxCachedPoints = 1 << 13;

	private static readonly CustomCapDescription?[] Anchors =
	{
		null,
		CustomCapDescription.Anchor(CapStyle.SquareAnchor),
		CustomCapDescription.Anchor(CapStyle.RoundAnchor),
		CustomCapDescription.Anchor(CapStyle.DiamondAnchor),
		CustomCapDescription.Anchor(CapStyle.ArrowAnchor),
	};

	[ThreadStatic]
	private static Scratch? cachedScratch;

	[ThreadStatic]
	private static Stroker? cachedStroker;

	private PenDescription pen = null!;
	private Polygon? output;
	private Polylines? outlineSink;
	private Polylines? hairlines;
	private bool mapIdentity;
	private double m11;
	private double m12;
	private double m21;
	private double m22;
	private double tol;
	private double r;
	private double[]? dashes;
	private double dashPhase;
	private float[]? compound;
	private double[] jx = null!;
	private double[] jy = null!;
	private Scratch scratch = null!;
	private int dashBudget = MaxDashes;
	private int pointBudget = MaxPoints;
	private bool hasClip;
	private double clipLeft;
	private double clipTop;
	private double clipRight;
	private double clipBottom;

	// Current ribbon style.
	private JoinStyle join;
	private double miterLimit;
	private double[] bandA = new double[4];
	private double[] bandB = new double[4];
	private int bandCount;
	private double center;
	private double extentPlus;
	private double extentMinus;

	// Buffers.
	private double[] fx = null!;
	private double[] fy = null!;
	private int fn;
	private double[] px = null!;
	private double[] py = null!;
	private int pn;
	private double[] qx = null!;
	private double[] qy = null!;
	private int qn;
	private double[] rx = null!;
	private double[] ry = null!;
	private double[] dx = null!;
	private double[] dy = null!;
	private double[] len = null!;
	private PointF[] contour = null!;
	private int cn;

	private Stroker()
	{
	}

	/// <summary>
	/// Returns a stroker set up for one stroke: the one <see cref="Release"/> kept on this thread, or a new one (a
	/// stroke is made for every line and border, so the instance itself is reused).
	/// </summary>
	/// <param name="outlineSink">When not null, the contours of the outline are added to it (closed figures) and no
	/// <see cref="Polygon"/> is made.</param>
	private static Stroker Rent(PenDescription pen, double halfWidth, in Matrix3x2 map, double tolerance, double dashUnit, Polylines? hairlines, Polylines? outlineSink = null)
	{
		Stroker stroker = cachedStroker ?? new Stroker();
		cachedStroker = null;
		stroker.Init(pen, halfWidth, map, tolerance, dashUnit, hairlines, outlineSink);
		return stroker;
	}

	private void Init(PenDescription pen, double halfWidth, in Matrix3x2 map, double tolerance, double dashUnit, Polylines? hairlines, Polylines? outlineSink)
	{
		this.pen = pen;
		this.outlineSink = outlineSink;
		this.output = outlineSink == null ? new Polygon(FillRule.NonZero) : null;
		this.dashBudget = MaxDashes;
		this.pointBudget = MaxPoints;
		this.hasClip = false;
		this.dashes = null;
		this.dashPhase = 0;
		this.compound = null;
		this.fn = 0;
		this.pn = 0;
		this.qn = 0;
		this.cn = 0;

		// Reuse this thread's work buffers (returned by Release), else large ones another thread gave back; a nested
		// call gets fresh ones.
		this.scratch = cachedScratch ?? new Scratch();
		cachedScratch = null;
		this.fx = this.scratch.Fx;
		this.fy = this.scratch.Fy;
		this.px = this.scratch.Px;
		this.py = this.scratch.Py;
		this.qx = this.scratch.Qx;
		this.qy = this.scratch.Qy;
		this.rx = this.scratch.Rx;
		this.ry = this.scratch.Ry;
		this.dx = this.scratch.Dx;
		this.dy = this.scratch.Dy;
		this.len = this.scratch.Len;
		this.contour = this.scratch.Contour;
		this.jx = this.scratch.Jx;
		this.jy = this.scratch.Jy;
		this.hairlines = hairlines;
		this.mapIdentity = map.IsIdentity;
		this.m11 = map.M11;
		this.m12 = map.M12;
		this.m21 = map.M21;
		this.m22 = map.M22;
		this.tol = tolerance;
		this.r = halfWidth;
		this.join = pen.LineJoin;
		this.miterLimit = Math.Max(1, MathCompat.IsFinite(pen.MiterLimit) ? pen.MiterLimit : 10);

		ReadOnlySpan<float> pattern = pen.GetDashPattern();
		if (pattern.Length >= 2 && dashUnit > 0)
		{
			double sum = 0;
			bool valid = true;
			this.dashes = new double[pattern.Length & ~1];
			for (int i = 0; i < this.dashes.Length; i++)
			{
				double v = pattern[i] * dashUnit;
				valid &= MathCompat.IsFinite(v) && v >= 0;
				this.dashes[i] = v;
				sum += v;
			}

			if (!valid || !(sum > 0) || !MathCompat.IsFinite(sum))
			{
				this.dashes = null;
			}
			else
			{
				double phase = (MathCompat.IsFinite(pen.DashOffset) ? pen.DashOffset : 0) * dashUnit;
				phase %= sum;
				this.dashPhase = phase < 0 ? phase + sum : phase;
			}
		}

		float[]? c = pen.CompoundArray;
		if (c != null && c.Length >= 2 && c.Length % 2 == 0)
		{
			bool valid = true;
			for (int i = 0; i < c.Length; i++)
			{
				valid &= c[i] >= 0 && c[i] <= 1 && (i == 0 || c[i] >= c[i - 1]);
			}

			if (valid)
			{
				this.compound = c;
			}
		}

		this.SetBands(0);
	}

	/// <summary>
	/// Returns whether <paramref name="pen"/> under <paramref name="worldToDevice"/> is drawn as a one-pixel hairline:
	/// width 0, or a nib at most one device pixel across in every direction.
	/// </summary>
	// GDI+ parity: unverified (the exact threshold: ≤ 1 device pixel on the major axis of the transformed nib; GDI+
	// may use a different measure for non-uniform transforms or for aliased vs antialiased drawing).
	public static bool IsHairline(PenDescription pen, in Matrix3x2 worldToDevice)
	{
		float w = Math.Abs(pen.Width);
		Matrix3x2 m = GeometryMath.Linear(pen.Transform) * GeometryMath.Linear(worldToDevice);
		return w == 0 || w * GeometryMath.MaxScale(m) <= 1;
	}

	/// <summary>
	/// Strokes <paramref name="path"/> for drawing: outline polygon in device space, or hairlines for thin pens.
	/// </summary>
	/// <param name="path">The path in world space.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="worldToDevice">The world-to-device transform.</param>
	/// <param name="tolerance">Flattening tolerance in device pixels.</param>
	/// <param name="deviceClip">Optional device area of interest (e.g. the target bounds): dashes far outside it are
	/// skipped. The output is only guaranteed inside this area.</param>
	/// <param name="hairlineBuffer">Optional polylines to hold the hairlines of the result (cleared first), so a caller
	/// that consumes the result before its next stroke does not allocate them on every call.</param>
	public static StrokeResult Stroke(PathGeometry path, PenDescription pen, in Matrix3x2 worldToDevice, float tolerance = PathFlattener.DefaultTolerance, RectangleF? deviceClip = null, Polylines? hairlineBuffer = null)
	{
		float w = Math.Abs(pen.Width);
		if (!MathCompat.IsFinite(w) || !GeometryMath.IsFinite(worldToDevice) || !GeometryMath.IsFinite(pen.Transform))
		{
			return Empty();
		}

		Matrix3x2 world = GeometryMath.Linear(worldToDevice);
		Matrix3x2 m = GeometryMath.Linear(pen.Transform) * world;
		double worldScale = GeometryMath.MaxScale(world);
		if (!(Math.Abs(GeometryMath.Determinant(world)) > 1e-12 * worldScale * worldScale))
		{
			// A singular world transform collapses every shape to a line: nothing is drawn.
			// GDI+ parity: unverified (GDI+ may draw degenerate transforms as hairlines).
			return Empty();
		}

		double scale = GeometryMath.MaxScale(m);
		double det = GeometryMath.Determinant(m);
		double deviceWidth = w * scale;
		double tol = BezierFlattener.ClampTolerance(tolerance);
		bool singularPen = !(Math.Abs(det) > 1e-12 * scale * scale);
		if (w == 0 || deviceWidth <= 1 || singularPen)
		{
			return StrokeHairline(path, pen, worldToDevice, tol, deviceWidth, deviceClip, hairlineBuffer);
		}

		return new StrokeResult(Outline(path, pen, worldToDevice, (float)tol, 0, deviceClip), null);
	}

	/// <summary>
	/// Strokes <paramref name="path"/> for drawing like <see cref="Stroke(PathGeometry, PenDescription, in Matrix3x2, float, RectangleF?, Polylines?)"/>,
	/// without allocating in the steady state: the outline is written to <paramref name="outline"/> as closed figures
	/// (to fill with the non-zero rule) and the hairlines of a thin pen to <paramref name="hairlines"/>. Both are
	/// cleared first.
	/// </summary>
	/// <returns><see langword="true"/> when the pen was drawn as a hairline.</returns>
	public static bool Stroke(PathGeometry path, PenDescription pen, in Matrix3x2 worldToDevice, float tolerance, RectangleF? deviceClip, Polylines outline, Polylines hairlines)
	{
		outline.Clear();
		hairlines.Clear();
		float w = Math.Abs(pen.Width);
		if (!MathCompat.IsFinite(w) || !GeometryMath.IsFinite(worldToDevice) || !GeometryMath.IsFinite(pen.Transform))
		{
			return false;
		}

		Matrix3x2 world = GeometryMath.Linear(worldToDevice);
		Matrix3x2 m = GeometryMath.Linear(pen.Transform) * world;
		double worldScale = GeometryMath.MaxScale(world);
		if (!(Math.Abs(GeometryMath.Determinant(world)) > 1e-12 * worldScale * worldScale))
		{
			return false;
		}

		double scale = GeometryMath.MaxScale(m);
		double det = GeometryMath.Determinant(m);
		double deviceWidth = w * scale;
		double tol = BezierFlattener.ClampTolerance(tolerance);
		bool singularPen = !(Math.Abs(det) > 1e-12 * scale * scale);
		if (w == 0 || deviceWidth <= 1 || singularPen)
		{
			StrokeHairlineCore(path, pen, worldToDevice, tol, deviceWidth, deviceClip, hairlines, outline);
			return true;
		}

		OutlineCore(path, pen, worldToDevice, (float)tol, 0, deviceClip, outline);
		return false;
	}

	/// <summary>An empty result, made only when one is returned (not on every call: strokes are hot).</summary>
	private static StrokeResult Empty() => new(new Polygon(FillRule.NonZero), null);

	/// <summary>
	/// Returns the outline polygon of the stroke in the space of <paramref name="matrix"/> (never a hairline), for
	/// <c>Widen</c> and <c>IsOutlineVisible</c>. The pen is widened to <paramref name="minimumWidth"/> (in output
	/// units) when thinner; width 0 counts as one output unit.
	/// </summary>
	// GDI+ parity: unverified (Widen/IsOutlineVisible with width-0 or sub-pixel pens).
	public static Polygon Outline(PathGeometry path, PenDescription pen, in Matrix3x2 matrix, float tolerance, double minimumWidth, RectangleF? deviceClip = null)
		=> OutlineCore(path, pen, matrix, tolerance, minimumWidth, deviceClip, null) ?? new Polygon(FillRule.NonZero);

	/// <summary>The outline as a polygon, or added to <paramref name="outlineSink"/> (then null is returned). Null too
	/// when nothing is drawn.</summary>
	private static Polygon? OutlineCore(PathGeometry path, PenDescription pen, in Matrix3x2 matrix, float tolerance, double minimumWidth, RectangleF? deviceClip, Polylines? outlineSink)
	{
		float w = Math.Abs(pen.Width);
		if (!MathCompat.IsFinite(w) || !GeometryMath.IsFinite(matrix) || !GeometryMath.IsFinite(pen.Transform))
		{
			return null;
		}

		Matrix3x2 m = GeometryMath.Linear(pen.Transform) * GeometryMath.Linear(matrix);
		double scale = GeometryMath.MaxScale(m);
		double det = GeometryMath.Determinant(m);
		if (!(Math.Abs(det) > 1e-12 * scale * scale) || !(scale > 0))
		{
			return null;
		}

		double width = w;
		if (width == 0)
		{
			width = 1 / scale;
		}

		if (width * scale < minimumWidth)
		{
			width = minimumWidth / scale;
		}

		double tol = BezierFlattener.ClampTolerance(tolerance);
		Stroker stroker = Rent(pen, width / 2, m, tol / scale, width, null, outlineSink);
		Polylines lines = stroker.scratch.Lines;
		lines.Clear();
		PathFlattener.ToPolylines(path, matrix, (float)tol, lines, width * scale / 2);
		stroker.SetClip(deviceClip, width * scale / 2);
		bool identity = m.IsIdentity;
		Matrix3x2.Invert(m, out Matrix3x2 inverse);
		for (int i = 0; i < lines.FigureCount && stroker.pointBudget > 0; i++)
		{
			ReadOnlySpan<PointF> figure = lines.GetFigure(i);
			stroker.LoadFigure(figure, identity ? null : inverse);
			stroker.StrokeFigure(lines.IsClosed(i));
		}

		return stroker.Release();
	}

	private static StrokeResult StrokeHairline(PathGeometry path, PenDescription pen, in Matrix3x2 worldToDevice, double tol, double deviceWidth, RectangleF? deviceClip, Polylines? hairlineBuffer)
	{
		Polylines hairlines = hairlineBuffer ?? new Polylines();
		return new StrokeResult(StrokeHairlineCore(path, pen, worldToDevice, tol, deviceWidth, deviceClip, hairlines, null)!, hairlines);
	}

	private static Polygon? StrokeHairlineCore(PathGeometry path, PenDescription pen, in Matrix3x2 worldToDevice, double tol, double deviceWidth, RectangleF? deviceClip, Polylines hairlines, Polylines? outlineSink)
	{
		hairlines.Clear();
		double capWidth = Math.Max(1, MathCompat.IsFinite(deviceWidth) ? deviceWidth : 1);

		// GDI+ parity: unverified (dash unit of hairlines: one device pixel).
		Stroker stroker = Rent(pen, capWidth / 2, Matrix3x2.Identity, tol, 1, hairlines, outlineSink);
		stroker.SetClip(deviceClip, capWidth);
		Polylines lines = stroker.scratch.Lines;
		lines.Clear();
		PathFlattener.ToPolylines(path, worldToDevice, (float)tol, lines);
		for (int i = 0; i < lines.FigureCount && stroker.pointBudget > 0; i++)
		{
			stroker.LoadFigure(lines.GetFigure(i), null);
			stroker.StrokeFigure(lines.IsClosed(i));
		}

		return stroker.Release();
	}

	private static CapStyle BasicCap(CapStyle style, out CustomCapDescription? custom, CustomCapDescription? customCap)
	{
		custom = null;
		switch (style)
		{
			case CapStyle.Flat:
			case CapStyle.Square:
			case CapStyle.Round:
			case CapStyle.Triangle:
				return style;
			case CapStyle.SquareAnchor:
			case CapStyle.RoundAnchor:
			case CapStyle.DiamondAnchor:
			case CapStyle.ArrowAnchor:
				custom = Anchors[(int)style - (int)CapStyle.NoAnchor];
				return CapStyle.Flat;
			case CapStyle.Custom:
				custom = customCap;
				return customCap == null ? CapStyle.Flat : BasicCap(customCap.BaseCap, out _, null);
			default:
				return CapStyle.Flat;
		}
	}

	private static void Grow(ref double[] a, ref double[] b, int needed)
	{
		if (needed > a.Length)
		{
			int size = Math.Max(needed, checked(a.Length * 2));
			Array.Resize(ref a, size);
			Array.Resize(ref b, size);
		}
	}

	private void SetClip(RectangleF? clip, double deviceHalfWidth)
	{
		if (clip is not RectangleF c || !MathCompat.IsFinite(c.X) || !MathCompat.IsFinite(c.Y) || !MathCompat.IsFinite(c.Width) || !MathCompat.IsFinite(c.Height))
		{
			return;
		}

		// Reach of a dash piece beyond its centerline: miters, caps, compound bands (all within MiterLimit + 2 half
		// widths), plus two pixels.
		double reach = (deviceHalfWidth * (this.miterLimit + 2)) + 2;
		this.hasClip = true;
		this.clipLeft = c.Left - reach;
		this.clipTop = c.Top - reach;
		this.clipRight = c.Right + reach;
		this.clipBottom = c.Bottom + reach;
	}

	/// <summary>Clips the nib-space segment a→b, measured in device space, to the expanded clip (Liang–Barsky).
	/// Returns an empty range (t0 ≥ t1) when it is entirely outside.</summary>
	private void ClipSegment(double ax, double ay, double bx, double by, out double t0, out double t1)
	{
		t0 = 0;
		t1 = 1;
		if (!this.hasClip)
		{
			return;
		}

		double x0 = this.mapIdentity ? ax : (ax * this.m11) + (ay * this.m21);
		double y0 = this.mapIdentity ? ay : (ax * this.m12) + (ay * this.m22);
		double x1 = this.mapIdentity ? bx : (bx * this.m11) + (by * this.m21);
		double y1 = this.mapIdentity ? by : (bx * this.m12) + (by * this.m22);
		double ddx = x1 - x0, ddy = y1 - y0;
		if (!Edge(-ddx, x0 - this.clipLeft, ref t0, ref t1) || !Edge(ddx, this.clipRight - x0, ref t0, ref t1)
			|| !Edge(-ddy, y0 - this.clipTop, ref t0, ref t1) || !Edge(ddy, this.clipBottom - y0, ref t0, ref t1))
		{
			t0 = 1;
			t1 = 0;
		}

		static bool Edge(double p, double q, ref double t0, ref double t1)
		{
			if (p == 0)
			{
				return q >= 0;
			}

			double t = q / p;
			if (p < 0)
			{
				if (t > t1)
				{
					return false;
				}

				t0 = Math.Max(t0, t);
			}
			else
			{
				if (t < t0)
				{
					return false;
				}

				t1 = Math.Min(t1, t);
			}

			return true;
		}
	}

	private void SetBands(double penCenter)
	{
		this.center = penCenter;
		this.bandCount = 0;
		double w = 2 * this.r;
		if (this.compound != null)
		{
			for (int i = 0; i + 1 < this.compound.Length; i += 2)
			{
				// Position 0 is the left (+normal) edge of the pen.
				// GDI+ parity: unverified (which edge of the pen compound position 0 is).
				double hi = penCenter + this.r - (this.compound[i] * w);
				double lo = penCenter + this.r - (this.compound[i + 1] * w);
				if (hi > lo)
				{
					this.AddBand(lo, hi);
				}
			}
		}
		else
		{
			this.AddBand(penCenter - this.r, penCenter + this.r);
		}

		this.extentPlus = Math.Max(0, penCenter + this.r);
		this.extentMinus = Math.Max(0, this.r - penCenter);
	}

	private void AddBand(double a, double b)
	{
		Grow(ref this.bandA, ref this.bandB, this.bandCount + 1);
		this.bandA[this.bandCount] = a;
		this.bandB[this.bandCount] = b;
		this.bandCount++;
	}

	/// <summary>Loads a figure (mapped by <paramref name="inverse"/> into nib space), dropping repeated points.
	/// Leaves <c>fn</c> = 0 when the figure has a non-finite point.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void LoadFigure(ReadOnlySpan<PointF> figure, Matrix3x2? inverse)
	{
		Grow(ref this.fx, ref this.fy, figure.Length);
		this.fn = 0;
		Matrix3x2 inv = inverse ?? Matrix3x2.Identity;
		bool map = inverse.HasValue;
		foreach (PointF p in figure)
		{
			if (!GeometryMath.IsFinite(p))
			{
				this.fn = 0;
				return;
			}

			double x = p.X, y = p.Y;
			if (map)
			{
				double tx = (x * inv.M11) + (y * inv.M21);
				y = (x * inv.M12) + (y * inv.M22);
				x = tx;
			}

			this.fx[this.fn] = x;
			this.fy[this.fn] = y;
			this.fn++;
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void StrokeFigure(bool closed)
	{
		int n = Dedupe(this.fx, this.fy, this.fn, closed, this.Epsilon());
		this.fn = n;
		if (n == 0)
		{
			return;
		}

		CapStyle startCap = BasicCap(this.pen.StartCap, out CustomCapDescription? startCustom, this.pen.CustomStartCap);
		CapStyle endCap = BasicCap(this.pen.EndCap, out CustomCapDescription? endCustom, this.pen.CustomEndCap);
		var dashCap = (CapStyle)this.pen.DashCap;
		if (dashCap != CapStyle.Round && dashCap != CapStyle.Triangle)
		{
			dashCap = CapStyle.Flat;
		}

		if (n == 1)
		{
			if (!closed && this.pen.ZeroLengthCapsDrawDot)
			{
				this.SetBands(0);
				this.Dot(this.fx[0], this.fy[0], 1, 0, startCap, endCap);
			}

			return;
		}

		double penCenter = 0;
		if (closed && this.pen.Alignment == PenAlign.Inset)
		{
			// Inside is the +normal side when the shoelace area is positive (normal = direction turned +90°).
			double area = 0;
			for (int i = 0, j = n - 1; i < n; j = i++)
			{
				area += (this.fx[j] * this.fy[i]) - (this.fx[i] * this.fy[j]);
			}

			penCenter = area > 0 ? this.r : area < 0 ? -this.r : 0;
		}

		this.SetBands(penCenter);

		// Custom and anchor caps: orient on the untrimmed figure, then shorten the line by the inset.
		double startX = this.fx[0], startY = this.fy[0], endX = this.fx[n - 1], endY = this.fy[n - 1];
		double sdx = 0, sdy = 0, edx = 0, edy = 0, startScale = 0, endScale = 0;
		bool lineLeft = true;
		if (!closed && (startCustom != null || endCustom != null))
		{
			double insetStart = 0, insetEnd = 0;
			if (startCustom != null)
			{
				startScale = 2 * this.r * startCustom.WidthScale;
				insetStart = Math.Max(0, startCustom.BaseInset * startScale);
				this.CapDirection(true, insetStart, out sdx, out sdy);
			}

			if (endCustom != null)
			{
				endScale = 2 * this.r * endCustom.WidthScale;
				insetEnd = Math.Max(0, endCustom.BaseInset * endScale);
				this.CapDirection(false, insetEnd, out edx, out edy);
			}

			lineLeft = this.Trim(insetStart, insetEnd);
		}

		if (lineLeft && this.fn >= 2)
		{
			if (this.dashes != null)
			{
				this.DashFigure(closed, startCap, endCap, dashCap);
			}
			else
			{
				this.Ribbon(this.fx, this.fy, this.fn, closed, startCap, endCap, false, 1, 0);
			}
		}

		if (startCustom != null && MathCompat.IsFinite(startScale))
		{
			this.CustomCap(startCustom, startX, startY, sdx, sdy, startScale);
		}

		if (endCustom != null && MathCompat.IsFinite(endScale))
		{
			this.CustomCap(endCustom, endX, endY, edx, edy, endScale);
		}
	}

	private double Epsilon() => Math.Max(this.r * 1e-6, 1e-9);

	/// <summary>Removes consecutive points closer than eps (and a closing point equal to the first).</summary>
	private static int Dedupe(double[] xs, double[] ys, int n, bool closed, double eps)
	{
		if (n == 0)
		{
			return 0;
		}

		double eps2 = eps * eps;
		int m = 1;
		for (int i = 1; i < n; i++)
		{
			double ddx = xs[i] - xs[m - 1], ddy = ys[i] - ys[m - 1];
			if ((ddx * ddx) + (ddy * ddy) > eps2)
			{
				xs[m] = xs[i];
				ys[m] = ys[i];
				m++;
			}
		}

		while (closed && m > 1)
		{
			double ddx = xs[m - 1] - xs[0], ddy = ys[m - 1] - ys[0];
			if ((ddx * ddx) + (ddy * ddy) > eps2)
			{
				break;
			}

			m--;
		}

		return m;
	}

	/// <summary>Outward direction of a custom cap: from the point at distance <paramref name="inset"/> along the
	/// path to the end point (or the end segment's direction when the inset is 0).</summary>
	// GDI+ parity: unverified (how GDI+ orients custom caps on curved or short paths).
	private void CapDirection(bool atStart, double inset, out double ux, out double uy)
	{
		int n = this.fn;
		double ex = atStart ? this.fx[0] : this.fx[n - 1], ey = atStart ? this.fy[0] : this.fy[n - 1];
		double qxp = atStart ? this.fx[1] : this.fx[n - 2], qyp = atStart ? this.fy[1] : this.fy[n - 2];
		if (inset > 0)
		{
			double walked = 0;
			for (int k = 1; k < n; k++)
			{
				int i0 = atStart ? k - 1 : n - k, i1 = atStart ? k : n - k - 1;
				double sx = this.fx[i1] - this.fx[i0], sy = this.fy[i1] - this.fy[i0];
				double sl = Math.Sqrt((sx * sx) + (sy * sy));
				qxp = this.fx[i1];
				qyp = this.fy[i1];
				if (walked + sl >= inset)
				{
					double t = sl > 0 ? (inset - walked) / sl : 0;
					qxp = this.fx[i0] + (sx * t);
					qyp = this.fy[i0] + (sy * t);
					break;
				}

				walked += sl;
			}
		}

		ux = ex - qxp;
		uy = ey - qyp;
		double l = Math.Sqrt((ux * ux) + (uy * uy));
		if (!(l > 0))
		{
			ux = atStart ? this.fx[0] - this.fx[1] : this.fx[n - 1] - this.fx[n - 2];
			uy = atStart ? this.fy[0] - this.fy[1] : this.fy[n - 1] - this.fy[n - 2];
			l = Math.Sqrt((ux * ux) + (uy * uy));
		}

		ux /= l;
		uy /= l;
	}

	/// <summary>Shortens the open figure by the given lengths at both ends. Returns false when nothing is left.</summary>
	private bool Trim(double atStart, double atEnd)
	{
		double total = 0;
		for (int i = 1; i < this.fn; i++)
		{
			total += Math.Sqrt(Sq(this.fx[i] - this.fx[i - 1]) + Sq(this.fy[i] - this.fy[i - 1]));
		}

		if (atStart + atEnd >= total)
		{
			return false;
		}

		if (atEnd > 0)
		{
			double walked = 0;
			for (int i = this.fn - 1; i > 0; i--)
			{
				double sl = Math.Sqrt(Sq(this.fx[i] - this.fx[i - 1]) + Sq(this.fy[i] - this.fy[i - 1]));
				if (walked + sl >= atEnd)
				{
					double t = (atEnd - walked) / sl;
					this.fx[i] -= (this.fx[i] - this.fx[i - 1]) * t;
					this.fy[i] -= (this.fy[i] - this.fy[i - 1]) * t;
					this.fn = i + 1;
					break;
				}

				walked += sl;
			}
		}

		if (atStart > 0)
		{
			double walked = 0;
			for (int i = 1; i < this.fn; i++)
			{
				double sl = Math.Sqrt(Sq(this.fx[i] - this.fx[i - 1]) + Sq(this.fy[i] - this.fy[i - 1]));
				if (walked + sl >= atStart)
				{
					double t = (atStart - walked) / sl;
					double nx = this.fx[i - 1] + ((this.fx[i] - this.fx[i - 1]) * t);
					double ny = this.fy[i - 1] + ((this.fy[i] - this.fy[i - 1]) * t);
					int keep = this.fn - i;
					Array.Copy(this.fx, i, this.fx, 1, keep);
					Array.Copy(this.fy, i, this.fy, 1, keep);
					this.fx[0] = nx;
					this.fy[0] = ny;
					this.fn = keep + 1;
					break;
				}

				walked += sl;
			}
		}

		this.fn = Dedupe(this.fx, this.fy, this.fn, false, this.Epsilon());
		return this.fn >= 2;
	}

	private static double Sq(double v) => v * v;

	/// <summary>Splits the loaded figure into dashes and strokes each.</summary>
	// GDI+ parity: unverified (each figure restarts the pattern at DashOffset; on a closed figure a dash running
	// through the start point is drawn as one dash with a join there).
	private void DashFigure(bool closed, CapStyle startCap, CapStyle endCap, CapStyle dashCap)
	{
		double[] pattern = this.dashes!;
		int n = this.fn;
		int segs = closed ? n : n - 1;
		double visible = 0;
		for (int i = 0; i < segs; i++)
		{
			int j = (i + 1) % n;
			this.ClipSegment(this.fx[i], this.fy[i], this.fx[j], this.fy[j], out double c0, out double c1);
			if (c1 > c0)
			{
				visible += (c1 - c0) * Math.Sqrt(Sq(this.fx[j] - this.fx[i]) + Sq(this.fy[j] - this.fy[i]));
			}
		}

		double patternLength = 0;
		foreach (double v in pattern)
		{
			patternLength += v;
		}

		double estimate = (visible / patternLength * pattern.Length) + pattern.Length + 2;
		if (!(estimate <= this.dashBudget))
		{
			this.Ribbon(this.fx, this.fy, n, closed, startCap, endCap, false, 1, 0);
			return;
		}

		this.dashBudget -= (int)estimate;
		int guard = ((int)estimate * 2) + 16;

		var state = new DashState { Pattern = pattern, PatternLength = patternLength, Remaining = pattern[0] };
		state.Advance(this.dashPhase);
		bool toggled = false;
		bool holdFirst = closed && state.On;
		this.qn = 0;
		this.pn = 0;
		bool pieceAtStart = state.On;
		if (state.On)
		{
			this.PieceAdd(this.fx[0], this.fy[0]);
		}

		double ux = 1, uy = 0;
		for (int i = 0; i < segs; i++)
		{
			int j = (i + 1) % n;
			double ax = this.fx[i], ay = this.fy[i];
			double sx = this.fx[j] - ax, sy = this.fy[j] - ay;
			double segLength = Math.Sqrt((sx * sx) + (sy * sy));
			ux = sx / segLength;
			uy = sy / segLength;
			this.ClipSegment(ax, ay, this.fx[j], this.fy[j], out double t0, out double t1);
			double from = t1 > t0 ? t0 * segLength : segLength;
			double to = t1 > t0 ? t1 * segLength : segLength;
			if (from > 0)
			{
				Skip(ax, ay, ax + (ux * from), ay + (uy * from), from);
			}

			double pos = from;
			while (to - pos > state.Remaining && guard-- > 0)
			{
				pos += state.Remaining;
				double cx = ax + (ux * pos), cy = ay + (uy * pos);
				if (state.On)
				{
					this.PieceAdd(cx, cy);
					this.FinishPiece(holdFirst && pieceAtStart, pieceAtStart && !closed ? startCap : dashCap, dashCap, ux, uy);
				}
				else
				{
					this.pn = 0;
					this.PieceAdd(cx, cy);
					pieceAtStart = false;
				}

				toggled = true;
				state.Next();
			}

			state.Remaining -= to - pos;
			if (to < segLength)
			{
				Skip(ax + (ux * to), ay + (uy * to), this.fx[j], this.fy[j], segLength - to);
			}
			else if (state.On)
			{
				this.PieceAdd(this.fx[j], this.fy[j]);
			}
		}

		if (closed)
		{
			if (state.On && !toggled)
			{
				this.Ribbon(this.fx, this.fy, n, true, dashCap, dashCap, false, 1, 0);
				return;
			}

			if (state.On && this.qn > 0)
			{
				// The last dash runs through the start point into the first dash: one dash.
				for (int i = 1; i < this.qn; i++)
				{
					this.PieceAdd(this.qx[i], this.qy[i]);
				}

				this.qn = 0;
			}

			if (state.On)
			{
				this.Ribbon(this.px, this.py, this.pn, false, dashCap, dashCap, true, ux, uy);
			}

			if (this.qn > 0)
			{
				this.Ribbon(this.qx, this.qy, this.qn, false, dashCap, dashCap, true, 1, 0);
			}
		}
		else if (state.On)
		{
			this.Ribbon(this.px, this.py, this.pn, false, pieceAtStart ? startCap : dashCap, endCap, true, ux, uy);
		}

		// Skips a stretch outside the clip: ends the current dash there, advances the phase arithmetically, and
		// starts a dash at the far end if the pattern is on there.
		void Skip(double sx0, double sy0, double sx1, double sy1, double distance)
		{
			if (state.On)
			{
				this.PieceAdd(sx0, sy0);
				this.FinishPiece(holdFirst && pieceAtStart, pieceAtStart && !closed ? startCap : dashCap, dashCap, ux, uy);
			}

			state.Advance(distance);
			toggled = true;
			pieceAtStart = false;
			this.pn = 0;
			if (state.On)
			{
				this.PieceAdd(sx1, sy1);
			}
		}
	}

	/// <summary>Strokes the current dash, or keeps it for later when it is the first dash of a closed figure (it may
	/// join the last one).</summary>
	private void FinishPiece(bool hold, CapStyle startCap, CapStyle endCap, double ux, double uy)
	{
		if (hold)
		{
			Grow(ref this.qx, ref this.qy, this.pn);
			Array.Copy(this.px, this.qx, this.pn);
			Array.Copy(this.py, this.qy, this.pn);
			this.qn = this.pn;
		}
		else
		{
			this.Ribbon(this.px, this.py, this.pn, false, startCap, endCap, true, ux, uy);
		}

		this.pn = 0;
	}

	private void PieceAdd(double x, double y)
	{
		Grow(ref this.px, ref this.py, this.pn + 1);
		this.px[this.pn] = x;
		this.py[this.pn] = y;
		this.pn++;
	}

	/// <summary>
	/// Strokes one open or closed polyline with the current bands and join. Zero-length pieces draw a dot when
	/// <paramref name="allowDot"/> (dash ends), oriented along the fallback direction.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void Ribbon(double[] xs, double[] ys, int count, bool closed, CapStyle startCap, CapStyle endCap, bool allowDot, double fallbackX, double fallbackY)
	{
		Grow(ref this.rx, ref this.ry, count + 1);
		Array.Copy(xs, this.rx, count);
		Array.Copy(ys, this.ry, count);
		int n = Dedupe(this.rx, this.ry, count, closed, this.Epsilon());
		if (n == 0)
		{
			return;
		}

		if (this.hairlines != null)
		{
			if (n >= 2)
			{
				this.hairlines.BeginFigure();
				for (int i = 0; i < n; i++)
				{
					this.hairlines.Add(new PointF((float)this.rx[i], (float)this.ry[i]));
				}

				this.hairlines.EndFigure(closed);
				this.pointBudget -= n;
			}

			return;
		}

		if (n == 1)
		{
			if (allowDot)
			{
				this.Dot(this.rx[0], this.ry[0], fallbackX, fallbackY, startCap, endCap);
			}

			return;
		}

		int segs = closed ? n : n - 1;
		Grow(ref this.dx, ref this.dy, segs);
		if (this.len.Length < segs)
		{
			Array.Resize(ref this.len, Math.Max(segs, this.len.Length * 2));
		}

		for (int i = 0; i < segs; i++)
		{
			int j = i + 1 == n ? 0 : i + 1;
			double sx = this.rx[j] - this.rx[i], sy = this.ry[j] - this.ry[i];
			double l = Math.Sqrt((sx * sx) + (sy * sy));
			this.len[i] = l;
			this.dx[i] = sx / l;
			this.dy[i] = sy / l;
		}

		for (int b = 0; b < this.bandCount; b++)
		{
			double lo = this.bandA[b], hi = this.bandB[b];
			if (closed)
			{
				this.BeginContour();
				for (int v = 0; v < n; v++)
				{
					this.Join(v, v == 0 ? segs - 1 : v - 1, v, hi, false);
				}

				this.EndContour();
				this.BeginContour();
				for (int v = n - 1; v >= 0; v--)
				{
					this.Join(v, v == 0 ? segs - 1 : v - 1, v, lo, true);
				}

				this.EndContour();
			}
			else
			{
				this.BeginContour();
				this.Cap(this.rx[0], this.ry[0], -this.dx[0], -this.dy[0], lo, hi, startCap);
				for (int v = 1; v < n - 1; v++)
				{
					this.Join(v, v - 1, v, hi, false);
				}

				int last = segs - 1;
				this.Cap(this.rx[n - 1], this.ry[n - 1], this.dx[last], this.dy[last], hi, lo, endCap);
				for (int v = n - 2; v >= 1; v--)
				{
					this.Join(v, v - 1, v, lo, true);
				}

				this.EndContour();
			}
		}
	}

	/// <summary>A zero-length piece: start and end caps back to back.</summary>
	private void Dot(double x, double y, double ux, double uy, CapStyle startCap, CapStyle endCap)
	{
		if (this.hairlines != null || (startCap == CapStyle.Flat && endCap == CapStyle.Flat))
		{
			return;
		}

		for (int b = 0; b < this.bandCount; b++)
		{
			this.BeginContour();
			this.Cap(x, y, -ux, -uy, this.bandA[b], this.bandB[b], startCap);
			this.Cap(x, y, ux, uy, this.bandB[b], this.bandA[b], endCap);
			this.EndContour();
		}
	}

	/// <summary>
	/// Emits a cap at (x, y) facing outward along (ox, oy), from offset <paramref name="fromT"/> to
	/// <paramref name="toT"/> (offsets along the normal of the line, which is the outward direction turned so that
	/// for the end cap it is the line's left normal). The cap shape is that of the whole pen, cut to the band.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void Cap(double x, double y, double ox, double oy, double fromT, double toT, CapStyle cap)
	{
		// Normal of the line direction d: (−dy, dx). At the end cap o = d; at the start cap o = −d, so the line's
		// normal is (oy, −ox).
		bool atStart = fromT < toT;
		double nx = atStart ? oy : -oy, ny = atStart ? -ox : ox;
		double c = this.center, r = this.r;
		this.Emit(x + (fromT * nx), y + (fromT * ny));
		switch (cap)
		{
			case CapStyle.Square:
				this.Emit(x + (r * ox) + (fromT * nx), y + (r * oy) + (fromT * ny));
				this.Emit(x + (r * ox) + (toT * nx), y + (r * oy) + (toT * ny));
				break;
			case CapStyle.Triangle:
			{
				this.Emit(x + ((r - Math.Abs(fromT - c)) * ox) + (fromT * nx), y + ((r - Math.Abs(fromT - c)) * oy) + (fromT * ny));
				if ((c - fromT) * (c - toT) < 0)
				{
					this.Emit(x + (r * ox) + (c * nx), y + (r * oy) + (c * ny));
				}

				this.Emit(x + ((r - Math.Abs(toT - c)) * ox) + (toT * nx), y + ((r - Math.Abs(toT - c)) * oy) + (toT * ny));
				break;
			}

			case CapStyle.Round:
			{
				double a0 = Math.Asin(MathCompat.Clamp((fromT - c) / r, -1, 1));
				double a1 = Math.Asin(MathCompat.Clamp((toT - c) / r, -1, 1));
				int steps = GeometryMath.ArcSegments(r, a1 - a0, this.tol, MaxArcSegments);
				steps += steps & 1;
				for (int i = 0; i <= steps; i++)
				{
					double a = a0 + ((a1 - a0) * i / steps);
					double along = r * Math.Cos(a), across = c + (r * Math.Sin(a));
					this.Emit(x + (along * ox) + (across * nx), y + (along * oy) + (across * ny));
				}

				break;
			}
		}

		this.Emit(x + (toT * nx), y + (toT * ny));
	}

	/// <summary>Emits the join at vertex <paramref name="v"/> between segments <paramref name="s0"/> and
	/// <paramref name="s1"/> for the offset line <paramref name="t"/>, in path order or reversed.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void Join(int v, int s0, int s1, double t, bool reverse)
	{
		double vx = this.rx[v], vy = this.ry[v];
		double d0x = this.dx[s0], d0y = this.dy[s0], d1x = this.dx[s1], d1y = this.dy[s1];
		double n0x = -d0y, n0y = d0x, n1x = -d1y, n1y = d1x;
		double cross = (d0x * d1y) - (d0y * d1x);
		double dot = (d0x * d1x) + (d0y * d1y);
		int count = 0;

		if (Math.Abs(cross) <= 1e-12 && dot > 0)
		{
			this.Emit(vx + (t * n0x), vy + (t * n0y));
			return;
		}

		bool reversal = Math.Abs(cross) <= 1e-12;
		double s = cross > 0 && !reversal ? -1 : 1;
		if (s * t <= 0)
		{
			// Inside of the turn.
			if (t == 0)
			{
				this.Emit(vx, vy);
				return;
			}

			// The offset lines' intersection, if it lies within both segments (half each, so the trims of the two
			// ends of a segment never overlap); otherwise pivot through the vertex.
			double trim = Math.Abs(t) * Math.Abs(cross) / (1 + dot);
			if (!reversal && trim <= 0.5 * Math.Min(this.len[s0], this.len[s1]))
			{
				double f = t / (1 + dot);
				this.Emit(vx + (f * (n0x + n1x)), vy + (f * (n0y + n1y)));
				return;
			}

			this.jx[count] = vx + (t * n0x);
			this.jy[count++] = vy + (t * n0y);
			this.jx[count] = vx;
			this.jy[count++] = vy;
			this.jx[count] = vx + (t * n1x);
			this.jy[count++] = vy + (t * n1y);
		}
		else
		{
			double rho = Math.Abs(t);
			double p0x = vx + (t * n0x), p0y = vy + (t * n0y), p1x = vx + (t * n1x), p1y = vy + (t * n1y);
			double cosHalf = Math.Sqrt(Math.Max(0, (1 + dot) / 2));
			this.jx[count] = p0x;
			this.jy[count++] = p0y;
			bool tiny = !reversal && cosHalf > 0 && rho * ((1 / cosHalf) - cosHalf) <= this.tol * 0.5;
			if (!tiny)
			{
				switch (this.join)
				{
					case JoinStyle.Round:
					{
						double u0x = s * n0x, u0y = s * n0y, u1x = s * n1x, u1y = s * n1y;
						double sweep = reversal ? -Math.PI : Math.Atan2((u0x * u1y) - (u0y * u1x), (u0x * u1x) + (u0y * u1y));
						int steps = GeometryMath.ArcSegments(rho, sweep, this.tol, MaxArcSegments);
						double a0 = Math.Atan2(u0y, u0x);
						for (int i = 1; i < steps; i++)
						{
							double a = a0 + (sweep * i / steps);
							this.jx[count] = vx + (rho * Math.Cos(a));
							this.jy[count++] = vy + (rho * Math.Sin(a));
						}

						break;
					}

					case JoinStyle.Miter:
					case JoinStyle.MiterClipped:
					{
						if (!reversal && cosHalf > 0 && 1 / cosHalf <= this.miterLimit)
						{
							double f = t / (1 + dot);
							this.jx[count] = vx + (f * (n0x + n1x));
							this.jy[count++] = vy + (f * (n0y + n1y));
						}
						else if (this.join == JoinStyle.Miter)
						{
							// Clip the miter at MiterLimit × (the pen's extent on this side) from the vertex.
							double limit = this.miterLimit * (s > 0 ? this.extentPlus : this.extentMinus);
							double h = rho * cosHalf;
							double sinHalf = Math.Sqrt(Math.Max(0, (1 - dot) / 2));
							if (limit > h && sinHalf > 0)
							{
								double lambda = (limit - h) / sinHalf;
								this.jx[count] = p0x + (lambda * d0x);
								this.jy[count++] = p0y + (lambda * d0y);
								this.jx[count] = p1x - (lambda * d1x);
								this.jy[count++] = p1y - (lambda * d1y);
							}
						}

						break;
					}
				}
			}

			this.jx[count] = p1x;
			this.jy[count++] = p1y;
		}

		if (reverse)
		{
			for (int i = count - 1; i >= 0; i--)
			{
				this.Emit(this.jx[i], this.jy[i]);
			}
		}
		else
		{
			for (int i = 0; i < count; i++)
			{
				this.Emit(this.jx[i], this.jy[i]);
			}
		}
	}

	/// <summary>Draws a custom (or anchor) cap at (x, y), +Y of cap space along (ux, uy), scaled.</summary>
	private void CustomCap(CustomCapDescription cap, double x, double y, double ux, double uy, double scale)
	{
		if (!(scale > 0) || !MathCompat.IsFinite(ux) || !MathCompat.IsFinite(uy))
		{
			return;
		}

		// Cap +X is the outward direction turned −90 degrees.
		// GDI+ parity: unverified (handedness of cap space; matters only for asymmetric custom caps).
		var capToNib = new Matrix3x2(
			(float)(uy * scale),
			(float)(-ux * scale),
			(float)(ux * scale),
			(float)(uy * scale),
			(float)x,
			(float)y);

		if (cap.FillPath != null && cap.FillPath.Count > 0)
		{
			Polylines fill = this.scratch.CapLines;
			fill.Clear();
			PathFlattener.ToPolylines(cap.FillPath, capToNib, (float)this.tol, fill);
			for (int i = 0; i < fill.FigureCount; i++)
			{
				ReadOnlySpan<PointF> figure = fill.GetFigure(i);
				if (figure.Length < 3)
				{
					continue;
				}

				double area = 0;
				for (int a = 0, b = figure.Length - 1; a < figure.Length; b = a++)
				{
					area += ((double)figure[b].X * figure[a].Y) - ((double)figure[a].X * figure[b].Y);
				}

				// Ribbons have negative shoelace area in nib space; emit the cap the same way.
				this.BeginContour();
				if (area > 0)
				{
					for (int a = figure.Length - 1; a >= 0; a--)
					{
						this.Emit(figure[a].X, figure[a].Y);
					}
				}
				else
				{
					foreach (PointF p in figure)
					{
						this.Emit(p.X, p.Y);
					}
				}

				this.EndContour();
			}
		}

		if (cap.StrokePath != null && cap.StrokePath.Count > 0)
		{
			Polylines stroke = this.scratch.CapLines;
			stroke.Clear();
			PathFlattener.ToPolylines(cap.StrokePath, capToNib, (float)this.tol, stroke);
			JoinStyle savedJoin = this.join;
			double savedCenter = this.center;
			float[]? savedCompound = this.compound;
			this.join = cap.StrokeJoin;
			this.SetBandsSolid();
			CapStyle s0 = BasicCap(cap.StrokeStartCap, out _, null), s1 = BasicCap(cap.StrokeEndCap, out _, null);
			for (int i = 0; i < stroke.FigureCount; i++)
			{
				ReadOnlySpan<PointF> figure = stroke.GetFigure(i);
				Grow(ref this.px, ref this.py, figure.Length);
				for (int k = 0; k < figure.Length; k++)
				{
					this.px[k] = figure[k].X;
					this.py[k] = figure[k].Y;
				}

				this.Ribbon(this.px, this.py, figure.Length, stroke.IsClosed(i), s0, s1, false, 1, 0);
			}

			this.join = savedJoin;
			this.SetBands(savedCenter);
		}
	}

	private void SetBandsSolid()
	{
		this.bandCount = 0;
		this.center = 0;
		this.AddBand(-this.r, this.r);
		this.extentPlus = this.extentMinus = this.r;
	}

	/// <summary>Returns the work buffers (possibly grown) to this thread's cache and returns the output.</summary>
	private Polygon? Release()
	{
		Scratch s = this.scratch;
		s.Fx = this.fx;
		s.Fy = this.fy;
		s.Px = this.px;
		s.Py = this.py;
		s.Qx = this.qx;
		s.Qy = this.qy;
		s.Rx = this.rx;
		s.Ry = this.ry;
		s.Dx = this.dx;
		s.Dy = this.dy;
		s.Len = this.len;
		s.Contour = this.contour;

		// The per-thread cache keeps small buffers only (a server can run hundreds of threads); large ones are left to
		// the GC.
		int lists = Math.Max(s.Lines.Capacity, s.CapLines.Capacity);
		int arrays = Math.Max(Math.Max(this.fx.Length, this.rx.Length), Math.Max(Math.Max(this.dx.Length, this.len.Length), Math.Max(this.px.Length, this.contour.Length)));
		int size = Math.Max(lists, arrays);
		s.Lines.Clear();
		s.CapLines.Clear();
		if (size <= MaxCachedPoints)
		{
			cachedScratch = s;
		}

		// The instance serves the next stroke of this thread; it keeps no reference to this one. That includes the
		// work buffers: buffers too large for this thread's cache must not stay alive through the cached instance
		// (the shared pool drops its own, and larger ones belong to nobody), and Init takes them from the scratch.
		Polygon? result = this.output;
		this.output = null;
		this.outlineSink = null;
		this.hairlines = null;
		this.pen = null!;
		this.scratch = null!;
		this.dashes = null;
		this.compound = null;
		this.fx = this.fy = this.px = this.py = this.qx = this.qy = null!;
		this.rx = this.ry = this.dx = this.dy = this.len = this.jx = this.jy = null!;
		this.contour = null!;
		cachedStroker = this;
		return result;
	}

	private void BeginContour() => this.cn = 0;

	private void Emit(double x, double y)
	{
		PointF p = this.mapIdentity
			? new PointF((float)x, (float)y)
			: new PointF((float)((x * this.m11) + (y * this.m21)), (float)((x * this.m12) + (y * this.m22)));
		if (this.cn > 0 && this.contour[this.cn - 1] == p)
		{
			return;
		}

		if (this.cn == this.contour.Length)
		{
			Array.Resize(ref this.contour, this.contour.Length * 2);
		}

		this.contour[this.cn++] = p;
	}

	private void EndContour()
	{
		int n = this.cn;
		while (n > 1 && this.contour[n - 1] == this.contour[0])
		{
			n--;
		}

		if (n >= 3 && this.pointBudget > 0)
		{
			if (this.outlineSink is { } sink)
			{
				sink.BeginFigure();
				this.contour.AsSpan(0, n).CopyTo(sink.Append(n));
				sink.EndFigure(true);
			}
			else
			{
				this.output!.Contours.Add(this.contour.AsSpan(0, n).ToArray());
			}

			this.pointBudget -= n;
		}

		this.cn = 0;
	}

	/// <summary>Position in a dash pattern.</summary>
	private struct DashState
	{
		public double[] Pattern;
		public double PatternLength;
		public int Index;
		public double Remaining;

		public readonly bool On => (this.Index & 1) == 0;

		/// <summary>Moves to the next pattern element.</summary>
		public void Next()
		{
			this.Index = this.Index + 1 == this.Pattern.Length ? 0 : this.Index + 1;
			this.Remaining = this.Pattern[this.Index];
		}

		/// <summary>Advances by a distance (whole periods are skipped arithmetically).</summary>
		public void Advance(double distance)
		{
			if (this.Pattern.Length == 0)
			{
				return;
			}

			if (!(distance > 0) || !MathCompat.IsFinite(distance))
			{
				return;
			}

			if (distance < this.Remaining)
			{
				this.Remaining -= distance;
				return;
			}

			distance -= this.Remaining;
			this.Next();
			distance %= this.PatternLength;
			for (int i = 0; i <= this.Pattern.Length && distance >= this.Remaining && distance > 0; i++)
			{
				distance -= this.Remaining;
				this.Next();
			}

			this.Remaining -= distance;
		}
	}

	/// <summary>Per-thread work buffers, reused between calls so stroking allocates only its output.</summary>
	private sealed class Scratch
	{
		public double[] Fx { get; set; } = new double[256];

		public double[] Fy { get; set; } = new double[256];

		public double[] Px { get; set; } = new double[64];

		public double[] Py { get; set; } = new double[64];

		public double[] Qx { get; set; } = new double[64];

		public double[] Qy { get; set; } = new double[64];

		public double[] Rx { get; set; } = new double[256];

		public double[] Ry { get; set; } = new double[256];

		public double[] Dx { get; set; } = new double[256];

		public double[] Dy { get; set; } = new double[256];

		public double[] Len { get; set; } = new double[256];

		public PointF[] Contour { get; set; } = new PointF[256];

		public double[] Jx { get; } = new double[MaxArcSegments + 8];

		public double[] Jy { get; } = new double[MaxArcSegments + 8];

		public Polylines Lines { get; } = new();

		public Polylines CapLines { get; } = new();
	}
}
