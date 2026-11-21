// Copyright (c) Ice Tea Group LLC.

using System.Numerics;

namespace System.Drawing.Engine.Geometry;

/// <summary>
/// The geometric part of a GDI+ <c>Pen</c>, as the stroker needs it. The coordinator fills it from
/// <c>System.Drawing.Pen</c>; validation of user values (exceptions) stays in the public API.
/// </summary>
internal sealed class PenDescription
{
	/// <summary>The built-in dash patterns, in pen widths (GDI+ <c>DashStyle</c>).</summary>
	private static readonly float[][] Patterns =
	{
		Array.Empty<float>(),
		new float[] { 3, 1 },
		new float[] { 1, 1 },
		new float[] { 3, 1, 1, 1 },
		new float[] { 3, 1, 1, 1, 1, 1 },
	};

	/// <summary>Gets or sets the width in world units; 0 is a one-device-pixel hairline.</summary>
	public float Width { get; set; } = 1;

	/// <summary>Gets or sets the line join.</summary>
	public JoinStyle LineJoin { get; set; } = JoinStyle.Miter;

	/// <summary>Gets or sets the miter limit (ratio of the miter length to the width; values below 1 act as 1).</summary>
	public float MiterLimit { get; set; } = 10;

	/// <summary>Gets or sets the cap at the start of open figures.</summary>
	public CapStyle StartCap { get; set; } = CapStyle.Flat;

	/// <summary>Gets or sets the cap at the end of open figures.</summary>
	public CapStyle EndCap { get; set; } = CapStyle.Flat;

	/// <summary>Gets or sets the custom start cap, used when <see cref="StartCap"/> is <see cref="CapStyle.Custom"/>.</summary>
	public CustomCapDescription? CustomStartCap { get; set; }

	/// <summary>Gets or sets the custom end cap, used when <see cref="EndCap"/> is <see cref="CapStyle.Custom"/>.</summary>
	public CustomCapDescription? CustomEndCap { get; set; }

	/// <summary>Gets or sets the cap of the inner dash ends.</summary>
	public DashCapStyle DashCap { get; set; } = DashCapStyle.Flat;

	/// <summary>Gets or sets the dash style.</summary>
	public DashPatternStyle DashStyle { get; set; } = DashPatternStyle.Solid;

	/// <summary>Gets or sets the custom dash pattern (alternating on/off lengths in pen widths), used with
	/// <see cref="DashPatternStyle.Custom"/>.</summary>
	public float[]? DashPattern { get; set; }

	/// <summary>Gets or sets the distance (pen widths) into the dash pattern where each figure starts.</summary>
	public float DashOffset { get; set; }

	/// <summary>Gets or sets the compound array: increasing pairs of positions in 0..1 across the width, each pair a
	/// parallel band that is drawn. Null or empty draws the whole width.</summary>
	public float[]? CompoundArray { get; set; }

	/// <summary>Gets or sets the alignment (only <see cref="PenAlign.Inset"/> differs from center, on closed
	/// figures).</summary>
	public PenAlign Alignment { get; set; } = PenAlign.Center;

	/// <summary>Gets or sets the pen transform (its linear part shapes the pen nib, in world space before the world
	/// transform; the translation is ignored).</summary>
	public Matrix3x2 Transform { get; set; } = Matrix3x2.Identity;

	/// <summary>
	/// Gets or sets a value indicating whether gets or sets whether a zero-length open figure draws its caps as a dot (round cap: disc, square cap: square,
	/// triangle: diamond). Off by default.
	/// </summary>
	// GDI+ parity: unverified (whether GDI+ DrawLine(p, p) with round or square caps draws a dot; believed not).
	public bool ZeroLengthCapsDrawDot { get; set; }

	/// <summary>Returns the effective dash pattern in pen widths, or an empty span for a solid pen.</summary>
	public ReadOnlySpan<float> GetDashPattern()
	{
		if (this.DashStyle == DashPatternStyle.Custom)
		{
			return this.DashPattern ?? ReadOnlySpan<float>.Empty;
		}

		int index = (int)this.DashStyle;
		return index > 0 && index < Patterns.Length ? Patterns[index] : ReadOnlySpan<float>.Empty;
	}

	/// <summary>Returns a copy.</summary>
	public PenDescription Clone() => (PenDescription)this.MemberwiseClone();
}

/// <summary>
/// A custom line cap (GDI+ <c>CustomLineCap</c> / <c>AdjustableArrowCap</c>), in cap space: the origin is the end
/// point of the line, +Y points outward along the line direction (away from the line), so the line itself lies on
/// the negative Y axis; units are pen widths times <see cref="WidthScale"/>.
/// </summary>
internal sealed class CustomCapDescription
{
	/// <summary>Gets or sets the filled outline of the cap (filled with the non-zero rule).</summary>
	public PathGeometry? FillPath { get; set; }

	/// <summary>Gets or sets the outline stroked with the pen's width.</summary>
	public PathGeometry? StrokePath { get; set; }

	/// <summary>Gets or sets the cap drawn at the (inset) end of the line under the custom cap.</summary>
	public CapStyle BaseCap { get; set; } = CapStyle.Flat;

	/// <summary>Gets or sets how far (in cap units) the line is shortened under the cap.</summary>
	public float BaseInset { get; set; }

	/// <summary>Gets or sets the scale of the cap relative to the pen width.</summary>
	public float WidthScale { get; set; } = 1;

	/// <summary>Gets or sets the join used to stroke <see cref="StrokePath"/>.</summary>
	public JoinStyle StrokeJoin { get; set; } = JoinStyle.Miter;

	/// <summary>Gets or sets the start cap used to stroke <see cref="StrokePath"/> (basic caps only).</summary>
	public CapStyle StrokeStartCap { get; set; } = CapStyle.Flat;

	/// <summary>Gets or sets the end cap used to stroke <see cref="StrokePath"/> (basic caps only).</summary>
	public CapStyle StrokeEndCap { get; set; } = CapStyle.Flat;

	/// <summary>
	/// Creates the cap of GDI+ <c>AdjustableArrowCap(width, height, filled)</c>: tip at the end point, base corners at
	/// (±width/2, −height), the middle of the base moved toward the tip by <paramref name="middleInset"/>. A filled
	/// arrow shortens the line to its base; an outline arrow is two strokes and the line runs to the tip.
	/// </summary>
	// GDI+ parity: unverified (base inset of filled/unfilled arrows; the unfilled arrow's shape).
	public static CustomCapDescription AdjustableArrow(float width, float height, bool filled = true, float middleInset = 0)
	{
		var shape = new PathGeometry(FillRule.NonZero);
		var cap = new CustomCapDescription { BaseCap = CapStyle.Flat };
		if (filled)
		{
			shape.AddPolygon(new PointF[] { new(0, 0), new(width / 2, -height), new(0, -height + middleInset), new(-width / 2, -height) });
			cap.FillPath = shape;
			cap.BaseInset = height - middleInset;
		}
		else
		{
			shape.AddLines(new PointF[] { new(-width / 2, -height), new(0, 0), new(width / 2, -height) });
			cap.StrokePath = shape;
		}

		return cap;
	}

	/// <summary>
	/// Returns the shape of an anchor cap (in pen widths): RoundAnchor a disc of radius 1, SquareAnchor a square of
	/// side 2, DiamondAnchor a square of half-diagonal 1 turned 45 degrees, all centered on the end point;
	/// ArrowAnchor a triangle with its tip on the end point, length 2 and base width 2 (the line ends at its base).
	/// NoAnchor and the basic caps return null.
	/// </summary>
	// GDI+ parity: unverified (anchor sizes relative to the pen width, and any minimum size for thin pens).
	public static CustomCapDescription? Anchor(CapStyle style)
	{
		var shape = new PathGeometry(FillRule.NonZero);
		var cap = new CustomCapDescription { FillPath = shape };
		switch (style)
		{
			case CapStyle.SquareAnchor:
				shape.AddRectangle(new RectangleF(-1, -1, 2, 2));
				break;
			case CapStyle.RoundAnchor:
				shape.AddEllipse(new RectangleF(-1, -1, 2, 2));
				break;
			case CapStyle.DiamondAnchor:
				shape.AddPolygon(new PointF[] { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) });
				break;
			case CapStyle.ArrowAnchor:
				shape.AddPolygon(new PointF[] { new(0, 0), new(1, -2), new(-1, -2) });
				cap.BaseInset = 2;
				break;
			default:
				return null;
		}

		return cap;
	}

	/// <summary>Returns the largest distance of the cap's outline from the origin, in cap units (for loose bounds).</summary>
	public float GetExtent()
	{
		float extent = this.BaseInset;
		foreach (PathGeometry? path in new[] { this.FillPath, this.StrokePath })
		{
			if (path == null)
			{
				continue;
			}

			foreach (PointF p in path.Points)
			{
				extent = Math.Max(extent, MathF.Sqrt((p.X * p.X) + (p.Y * p.Y)) + (path == this.StrokePath ? 0.5f / Math.Max(this.WidthScale, 1e-3f) : 0));
			}
		}

		return extent;
	}
}
