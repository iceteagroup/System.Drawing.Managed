// Copyright (c) Ice Tea Group LLC.

using System.Numerics;

namespace System.Drawing.Engine.Paint;

/// <summary>
/// The engine description of a GDI+ <c>PathGradientBrush</c>: a boundary polygon in brush space with a colour per
/// vertex, a centre point and colour, focus scales, a blend or interpolation colours, a wrap mode and a transform.
/// Create the paint source for a fill with <see cref="CreatePaint"/>.
/// </summary>
/// <remarks>
/// <para>
/// The boundary is one closed polygon: the coordinator passes the brush points, or the flattened points of the
/// <c>GraphicsPath</c> (GDI+ parity: unverified, how GDI+ treats a path with several figures; this takes them as one
/// polygon in order).
/// </para>
/// <para>
/// Colour model (the GDI+ documentation describes the brush as the fan of triangles from the centre point to each
/// boundary edge): a point P inside the triangle (C, V[i], V[i+1]) is written <c>P = C + s * (B - C)</c> with
/// <c>B = V[i] + u * (V[i+1] - V[i])</c> on the edge. <c>s</c> runs from 0 at the centre to 1 on the boundary and
/// <c>u</c> along the edge. The boundary colour at B interpolates the two surround colours by u; the blend position is
/// <c>1 - s</c> (0 on the boundary, 1 at the centre, as documented for <c>PathGradientBrush.Blend</c>) and the colour is
/// <c>boundary + (center - boundary) * factor(1 - s)</c>. With the default linear blend this is exactly barycentric
/// interpolation of the three corner colours of the triangle (at the centre itself, where u is undefined, the first
/// vertex of the triangle is used; this only shows when the blend factor at the centre is below 1).
/// <see cref="InterpolationColors"/> replace that: the colour
/// is then the colour blend at position <c>1 - s</c> (its colour at 0 on the boundary, at 1 at the centre).
/// </para>
/// <para>
/// <see cref="FocusScales"/> (sx, sy) shrink a copy of the boundary about the centre to an inner polygon filled with
/// the centre colour; the gradient runs between the inner and the outer polygon. For equal scales s is remapped to
/// <c>(s - f) / (1 - f)</c>; for different scales the level of the scaled polygon through P is solved per pixel within
/// the triangle of the unscaled fan. GDI+ parity: unverified (non-uniform focus scales near the triangle borders).
/// </para>
/// <para>
/// Outside the boundary the brush paints nothing (transparent). With a tiling wrap mode copies of the polygon repeat in
/// tiles of the boundary's bounding rectangle (<c>PathGradientBrush.Rectangle</c>), mirrored for the flip modes. The
/// default wrap mode is Clamp (a single copy), as in GDI+.
/// </para>
/// <para>
/// When the fan is not simple (concave boundary not star-shaped from the centre, or the centre outside the boundary)
/// triangles overlap: the last triangle in vertex order that contains the pixel wins, as if the triangles were painted
/// in order. GDI+ parity: unverified (overlapping fan triangles).
/// </para>
/// </remarks>
internal sealed class PathGradientDescription
{
	private readonly PointF[] points;
	private uint[] surroundColors = [0xFFFFFFFFu];
	private PointF? centerPoint;
	private PointF? centroid;
	private PointF focusScales;
	private PaintWrapMode wrapMode = PaintWrapMode.Clamp;
	private Matrix3x2 transform = Matrix3x2.Identity;

	/// <summary>Initializes a new instance of the <see cref="PathGradientDescription"/> class.</summary>
	/// <param name="points">The boundary polygon in brush space (closed implicitly).</param>
	/// <exception cref="OutOfMemoryException">Fewer than 2 points (GDI+ parity: unverified, the exception GDI+ gives).</exception>
	/// <exception cref="ArgumentException">A coordinate is not finite.</exception>
	public PathGradientDescription(PointF[] points)
		: this(new PathGradientOutline(points is null ? throw new ArgumentNullException(nameof(points)) : (PointF[])points.Clone()))
	{
	}

	/// <summary>Initializes a new instance of the <see cref="PathGradientDescription"/> class.</summary>
	/// <param name="outline">The boundary, which other descriptions may have too.</param>
	/// <exception cref="OutOfMemoryException">Fewer than 2 points.</exception>
	/// <exception cref="ArgumentException">A coordinate is not finite.</exception>
	public PathGradientDescription(PathGradientOutline outline)
	{
		if (outline.Points.Length < 2)
		{
			throw new OutOfMemoryException();
		}

		if (!outline.IsFinite)
		{
			throw new ArgumentException("Parameter is not valid.", "points");
		}

		this.Outline = outline;
		this.points = outline.Points;
		this.Rectangle = outline.Bounds;
	}

	/// <summary>Gets a copy of the boundary points.</summary>
	public PointF[] Points => (PointF[])this.points.Clone();

	/// <summary>Gets the bounding rectangle of the boundary (the tile of the tiling wrap modes).</summary>
	public RectangleF Rectangle { get; }

	/// <summary>Gets the area centroid of the boundary (the vertex average when the area is zero).</summary>
	/// <remarks>GDI+ parity: unverified (GDI+ documents "the centroid of the boundary path"; area versus vertex centroid).</remarks>
	public PointF Centroid => this.centroid ??= ComputeCentroid(this.points);

	/// <summary>Gets or sets the centre point; defaults to <see cref="Centroid"/>.</summary>
	/// <exception cref="ArgumentException">A coordinate is not finite.</exception>
	public PointF CenterPoint
	{
		get => this.centerPoint ?? this.Centroid;
		set
		{
			if (!MathCompat.IsFinite(value.X) || !MathCompat.IsFinite(value.Y))
			{
				throw new ArgumentException("Parameter is not valid.", nameof(value));
			}

			this.centerPoint = value;
		}
	}

	/// <summary>
	/// Gets or sets the <see cref="PathGradientPaint.ColorTable"/> of an earlier paint with the same colours, or
	/// <see langword="null"/> to calculate it.
	/// </summary>
	internal uint[]? ColorTable { get; set; }

	/// <summary>Gets or sets the straight ARGB centre colour.</summary>
	/// <remarks>Default opaque black. GDI+ parity: unverified (default CenterColor of a new PathGradientBrush).</remarks>
	public uint CenterColor { get; set; } = 0xFF000000u;

	/// <summary>
	/// Gets or sets the straight ARGB surround colours, one per boundary point; when there are fewer colours than points
	/// the last colour repeats (default: one white colour).
	/// </summary>
	/// <exception cref="ArgumentException">The array is empty or has more colours than points (GDI+ InvalidParameter).</exception>
	public uint[] SurroundColors
	{
		get => (uint[])this.surroundColors.Clone();
		set
		{
			Arguments.ThrowIfNull(value);
			if (value.Length == 0 || value.Length > this.points.Length)
			{
				throw new ArgumentException("Parameter is not valid.", nameof(value));
			}

			this.surroundColors = (uint[])value.Clone();
		}
	}

	/// <summary>Gets or sets the focus scales (0 to 1 each; values outside are clamped when painting).</summary>
	/// <remarks>GDI+ parity: unverified (GDI+ accepts any value; behaviour outside [0, 1]).</remarks>
	public PointF FocusScales
	{
		get => this.focusScales;
		set
		{
			if (!MathCompat.IsFinite(value.X) || !MathCompat.IsFinite(value.Y))
			{
				throw new ArgumentException("Parameter is not valid.", nameof(value));
			}

			this.focusScales = value;
		}
	}

	/// <summary>Gets or sets the blend (position 0 = boundary, 1 = centre); <c>null</c> is linear.</summary>
	public GradientBlend? Blend { get; set; }

	/// <summary>
	/// Gets or sets the interpolation colours (position 0 = boundary, 1 = centre); when not <c>null</c> they replace the
	/// centre and surround colours and the blend.
	/// </summary>
	public GradientColorBlend? InterpolationColors { get; set; }

	/// <summary>Gets or sets the wrap mode (Clamp by default).</summary>
	/// <exception cref="ArgumentException">The value is not a wrap mode.</exception>
	public PaintWrapMode WrapMode
	{
		get => this.wrapMode;
		set
		{
			PaintMath.ValidateWrapMode(value, nameof(value));
			this.wrapMode = value;
		}
	}

	/// <summary>Gets or sets the brush transform (identity by default).</summary>
	/// <exception cref="ArgumentException">The matrix is not invertible or not finite.</exception>
	public Matrix3x2 Transform
	{
		get => this.transform;
		set
		{
			PaintMath.ValidateBrushTransform(value, nameof(value));
			this.transform = value;
		}
	}

	/// <summary>Gets or sets a value indicating whether colours are interpolated in linear light.</summary>
	public bool GammaCorrection { get; set; }

	/// <summary>Gets the number of boundary points.</summary>
	internal PathGradientOutline Outline { get; }

	internal int PointCount => this.points.Length;

	/// <summary>Creates the paint source for one fill.</summary>
	/// <param name="worldToDevice">The Graphics world-to-device transform.</param>
	/// <param name="pixelOffset">0 for PixelOffsetMode None/HighSpeed/Default, 0.5 for Half/HighQuality.</param>
	public PathGradientPaint CreatePaint(Matrix3x2 worldToDevice, float pixelOffset) => new(this, worldToDevice, pixelOffset);

	/// <summary>Gets the surround colour of boundary point <paramref name="index"/>.</summary>
	internal uint SurroundColorAt(int index) => this.surroundColors[Math.Min(index, this.surroundColors.Length - 1)];

	/// <summary>Gets the boundary point <paramref name="index"/> without copying.</summary>
	internal PointF PointAt(int index) => this.points[index];

	private static PointF ComputeCentroid(PointF[] pts)
	{
		// Shoelace centroid relative to the first point for precision.
		double ox = pts[0].X, oy = pts[0].Y;
		double area2 = 0, cx = 0, cy = 0, sx = 0, sy = 0;
		for (int i = 0; i < pts.Length; i++)
		{
			double x0 = pts[i].X - ox, y0 = pts[i].Y - oy;
			PointF n = pts[(i + 1) % pts.Length];
			double x1 = n.X - ox, y1 = n.Y - oy;
			double cross = (x0 * y1) - (x1 * y0);
			area2 += cross;
			cx += (x0 + x1) * cross;
			cy += (y0 + y1) * cross;
			sx += x0;
			sy += y0;
		}

		double extent = 0;
		foreach (PointF p in pts)
		{
			extent = Math.Max(extent, Math.Max(Math.Abs(p.X - ox), Math.Abs(p.Y - oy)));
		}

		if (Math.Abs(area2) <= 1e-9 * extent * extent)
		{
			return new PointF((float)(ox + (sx / pts.Length)), (float)(oy + (sy / pts.Length)));
		}

		return new PointF((float)(ox + (cx / (3 * area2))), (float)(oy + (cy / (3 * area2))));
	}
}
