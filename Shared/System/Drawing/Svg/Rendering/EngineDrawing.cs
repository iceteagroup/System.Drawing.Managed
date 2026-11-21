// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Geometry;
using System.Drawing.Svg.Geometry;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Rendering;

/// <summary>
/// The renderer's direct line to the SDM engine: fills and strokes an <see cref="SvgPath"/> through
/// <see cref="Graphics.FillGeometry"/> and <see cref="Graphics.TryStrokeGeometry"/> without a
/// <see cref="GraphicsPath"/>, a <see cref="Pen"/> or a <see cref="SolidBrush"/> per element.
/// </summary>
/// <remarks>
/// <para>
/// The result is exactly that of <c>FillPath(new SolidBrush(color), path.ToGraphicsPath(mode))</c> and
/// <c>DrawPath(ShapePainter.CreatePen(...), path.ToGraphicsPath(FillMode.Winding))</c>: the same points and types go
/// into the same engine geometry (<see cref="SvgPath.WriteDrawingPoints"/>, as <see cref="SvgPath.ToGraphicsPath"/>),
/// and the pen description is filled with the values that <see cref="Pen.FillDescription"/> reads from such a pen.
/// A graphics that records a metafile gets a real <see cref="Pen"/> (its records need one).
/// </para>
/// <para>
/// One instance per render (it belongs to the <see cref="RenderContext"/>, which one thread uses); its buffers grow to
/// the largest path of the render and are dropped with it.
/// </para>
/// </remarks>
internal sealed class EngineDrawing
{
	private readonly PathGeometry geometry = new();
	private readonly PenDescription pen = new();
	private readonly SolidBrush solid = new(Color.Black);
	private PointF[] points = new PointF[64];
	private byte[] types = new byte[64];
	private float[] dashes = [];

	/// <summary>Fills <paramref name="path"/> (user space of the graphics' world transform) with a solid colour.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="color">The colour.</param>
	/// <param name="path">The path.</param>
	/// <param name="mode">The fill rule.</param>
	public void Fill(Graphics graphics, Color color, SvgPath path, FillMode mode)
	{
		this.solid.Color = color;
		this.Fill(graphics, this.solid, path, mode);
	}

	/// <summary>Fills <paramref name="path"/> (user space of the graphics' world transform) with a brush.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush.</param>
	/// <param name="path">The path.</param>
	/// <param name="mode">The fill rule.</param>
	public void Fill(Graphics graphics, Brush brush, SvgPath path, FillMode mode)
	{
		this.Load(path, mode);
		graphics.FillGeometry(brush, this.geometry);
	}

	/// <summary>Strokes <paramref name="path"/> with a solid colour and the SVG stroke properties of <paramref name="style"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="color">The colour.</param>
	/// <param name="width">The stroke width, in user units.</param>
	/// <param name="style">The style (caps, joins, miter limit).</param>
	/// <param name="dashes">The dash array in user units, or null for a solid stroke.</param>
	/// <param name="dashOffset">The dash offset in user units.</param>
	/// <param name="path">The path.</param>
	public void Stroke(Graphics graphics, Color color, float width, ComputedStyle style, float[]? dashes, float dashOffset, SvgPath path)
	{
		this.solid.Color = color;
		this.Stroke(graphics, this.solid, width, style, dashes, dashOffset, path);
	}

	/// <summary>Strokes <paramref name="path"/> with a brush and the SVG stroke properties of <paramref name="style"/>.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush.</param>
	/// <param name="width">The stroke width, in user units.</param>
	/// <param name="style">The style (caps, joins, miter limit).</param>
	/// <param name="dashes">The dash array in user units, or null for a solid stroke.</param>
	/// <param name="dashOffset">The dash offset in user units.</param>
	/// <param name="path">The path.</param>
	public void Stroke(Graphics graphics, Brush brush, float width, ComputedStyle style, float[]? dashes, float dashOffset, SvgPath path)
	{
		this.Load(path, FillMode.Winding);
		this.Describe(width, style, dashes, dashOffset);
		if (!graphics.TryStrokeGeometry(this.pen, brush, this.geometry))
		{
			// A metafile recording: its records take a pen.
			using Pen gdiPen = ShapePainter.CreatePen(brush, width, style, dashes, dashOffset);
			using GraphicsPath gp = path.ToGraphicsPath(FillMode.Winding);
			graphics.DrawPath(gdiPen, gp);
		}
	}

	/// <summary>Fills the pen description as <see cref="Pen.FillDescription"/> does for <see cref="ShapePainter.CreatePen(Brush, float, ComputedStyle, float[], float)"/>'s pen.</summary>
	private void Describe(float width, ComputedStyle style, float[]? dashes, float dashOffset)
	{
		ShapePainter.GetPenStyle(style, out LineCap cap, out DashCap dashCap, out LineJoin join, out float miterLimit);
		PenDescription d = this.pen;
		d.Width = width;
		d.LineJoin = (JoinStyle)join;
		d.MiterLimit = Math.Max(1F, miterLimit);
		d.StartCap = (CapStyle)cap;
		d.EndCap = (CapStyle)cap;
		d.CustomStartCap = null;
		d.CustomEndCap = null;
		d.DashCap = (DashCapStyle)dashCap;
		d.CompoundArray = null;
		d.Alignment = PenAlign.Center;
		d.Transform = Matrix3x2.Identity;
		d.ZeroLengthCapsDrawDot = false;
		if (dashes == null)
		{
			d.DashStyle = DashPatternStyle.Solid;
			d.DashPattern = null;
			d.DashOffset = 0F;
			return;
		}

		if (this.dashes.Length != dashes.Length)
		{
			this.dashes = new float[dashes.Length];
		}

		ShapePainter.ToPenDashes(dashes, width, this.dashes);
		d.DashStyle = DashPatternStyle.Custom;
		d.DashPattern = this.dashes;
		d.DashOffset = dashOffset / width;
	}

	/// <summary>Loads the points and types of <paramref name="path"/> into the engine geometry.</summary>
	private void Load(SvgPath path, FillMode mode)
	{
		int count = path.GetDrawingPointCount();
		if (count > this.points.Length)
		{
			int size = Math.Max(count, this.points.Length * 2);
			this.points = new PointF[size];
			this.types = new byte[size];
		}

		int written = path.WriteDrawingPoints(this.points, this.types);
		this.geometry.SetData(this.points.AsSpan(0, written), this.types.AsSpan(0, written));
		this.geometry.FillRule = (FillRule)mode;
	}
}
