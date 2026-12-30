// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Raster;
using System.Numerics;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public sealed partial class Graphics
{
	/// <summary>
	/// Fills the interior of a rectangle specified by a <see cref="RectangleF" /> structure with a <see cref= 'Brush' />.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="rect"><see cref="Rectangle" /> structure that represents the rectangle to fill.</param>
	public void FillRectangle(Brush brush, RectangleF rect)
	{
		Arguments.ThrowIfNull(brush);
		if (this.recorder is { } recorder)
		{
			recorder.FillRects(this, brush, [rect]);
			return;
		}

		this.FillRectangleCore(brush, rect);
	}

	/// <summary>
	/// Fills the interior of a rectangle specified by a <see cref="Rectangle" /> structure with a <see cref='Brush'/>,
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="rect"><see cref="Rectangle" /> structure that represents the rectangle to fill.</param>
	public void FillRectangle(Brush brush, Rectangle rect)
	{
		Arguments.ThrowIfNull(brush);
		if (this.recorder is { } recorder)
		{
			recorder.FillRects(this, brush, [rect]);
			return;
		}

		this.FillRectangleCore(brush, rect);
	}

	/// <summary>
	/// Fills the interior of a rectangle specified by a pair of coordinates, a width, and a height with a <see cref='Brush'/>
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the rectangle to fill.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the rectangle to fill.</param>
	/// <param name="width">Width of the rectangle to fill.</param>
	/// <param name="height">Height of the rectangle to fill.</param>
	public void FillRectangle(Brush brush, int x, int y, int width, int height)
		=> this.FillRectangle(brush, new Rectangle(x, y, width, height));

	/// <summary>
	/// Fills the interior of a rectangle specified by a pair of coordinates, a width, and a height with a <see cref='Brush'/>
	/// </summary>
	/// <exception cref="ArgumentNullException"><paramref name="brush" /> is <see langword="null" />.</exception>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the rectangle to fill.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the rectangle to fill.</param>
	/// <param name="width">Width of the rectangle to fill.</param>
	/// <param name="height">Height of the rectangle to fill.</param>
	public void FillRectangle(Brush brush, float x, float y, float width, float height)
		=> this.FillRectangle(brush, new RectangleF(x, y, width, height));

	/// <summary>
	/// Fills the interiors of a series of rectangles with a <see cref='Brush'/>.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="rects">An array of <see cref="RectangleF" /> rectangles to be filled.</param>
	/// <remarks>
	/// As GDI+ does, the rectangles are filled one after the other: where they overlap, a translucent brush is
	/// composited once per rectangle (real GDI+ 10.0.26100: the fill-rects script of the metafile interop checker).
	/// </remarks>
	public void FillRectangles(Brush brush, RectangleF[] rects)
	{
		Arguments.ThrowIfNull(brush);
		Arguments.ThrowIfNull(rects);
		if (this.recorder is { } recorder)
		{
			recorder.FillRects(this, brush, rects);
			return;
		}

		foreach (RectangleF rect in rects)
		{
			this.FillRectangleCore(brush, rect);
		}
	}

	/// <summary>
	/// Fills the interiors of a series of rectangles with a <see cref='Brush'/>.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="rects">An array of <see cref="Rectangle" /> rectangles to be filled.</param>
	/// <remarks>
	/// As GDI+ does, the rectangles are filled one after the other: where they overlap, a translucent brush is
	/// composited once per rectangle.
	/// </remarks>
	public void FillRectangles(Brush brush, Rectangle[] rects)
	{
		Arguments.ThrowIfNull(brush);
		Arguments.ThrowIfNull(rects);
		if (this.recorder is { } recorder)
		{
			recorder.FillRects(this, brush, Array.ConvertAll(rects, r => (RectangleF)r));
			return;
		}

		foreach (Rectangle rect in rects)
		{
			this.FillRectangleCore(brush, rect);
		}
	}

	private bool TryFillRectangle(Brush brush, RectangleF rect)
	{
		bool calculated = this.CanCalculateShapes;
		return (calculated && this.blurRadius > 0F && this.TryFillShape(brush, rect, SizeF.Empty)) || this.TryFillAxisRectangle(brush, rect)
			|| (calculated && this.TryFillShape(brush, rect, SizeF.Empty));
	}

	/// <summary>Fills one rectangle: without a path when it stays axis-aligned, else as a path.</summary>
	/// <param name="brush">The brush.</param>
	/// <param name="rect">The rectangle, in world coordinates.</param>
	private void FillRectangleCore(Brush brush, RectangleF rect)
	{
		if (Engine.DrawingExtras.Used ? this.TryFillRectangle(brush, rect) : this.TryFillAxisRectangle(brush, rect))
		{
			return;
		}

		GraphicsPath path = this.RentPath();
		path.AddRectangle(rect);
		this.FillPathCore(brush, path);
	}

	/// <summary>
	/// Fills a rectangle without a path when the world-to-device transformation keeps it axis-aligned (no rotation or
	/// shear): the compositor produces the coverage the rasterizers would give its polygon. Returns false when the
	/// rectangle must be filled as a path.
	/// </summary>
	private bool TryFillAxisRectangle(Brush brush, RectangleF rect)
	{
		this.ThrowIfDisposed();
		Matrix3x2 worldToDevice = this.GetWorldToDevice();
		if (worldToDevice.M12 != 0 || worldToDevice.M21 != 0)
		{
			return false;
		}

		if (rect.Width == 0 || rect.Height == 0)
		{
			// GraphicsPath.AddRectangle adds nothing: nothing is drawn.
			return true;
		}

		// The corners as the path flattener maps them.
		PointF a = GeometryMath.Transform(worldToDevice, new PointF(rect.X, rect.Y));
		PointF b = GeometryMath.Transform(worldToDevice, new PointF(rect.Right, rect.Bottom));
		if (!MathCompat.IsFinite(a.X) || !MathCompat.IsFinite(a.Y) || !MathCompat.IsFinite(b.X) || !MathCompat.IsFinite(b.Y) || a.X == b.X || a.Y == b.Y)
		{
			return false;
		}

		float center = this.FillPixelCenter;
		Compositor compositor = this.GetCompositor(center);
		bool antialias = this.Antialias;
		if (antialias && !compositor.BoxFilter && !IsOnPixelGrid(a, b, center))
		{
			return false;
		}

		if (!this.SetSource(compositor, brush, worldToDevice))
		{
			return true;
		}

		return compositor.FillAxisRectangle(a.X, a.Y, b.X, b.Y, antialias, center);
	}

	/// <summary>Gets whether a device rectangle lies on the pixel grid of the exact-area rasterizer.</summary>
	private static bool IsOnPixelGrid(PointF a, PointF b, float center)
	{
		double shift = 0.5 - center;
		return IsWhole(a.X + shift) && IsWhole(a.Y + shift) && IsWhole(b.X + shift) && IsWhole(b.Y + shift);

		static bool IsWhole(double v) => v == Math.Floor(v);
	}
}
