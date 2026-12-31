// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public sealed partial class Graphics
{
	/// <summary>
	/// Draws the outline of a <see cref="RectangleF" /> rectangle specified by <paramref name="rect"/>.
	/// </summary>
	/// <param name="pen">A <see cref="Pen" /> that determines the color, width, and style of the rectangle.</param>
	/// <param name="rect">A <see cref="RectangleF" /> structure that represents the rectangle to draw.</param>
	public void DrawRectangle(Pen pen, RectangleF rect)
	{
		Arguments.ThrowIfNull(pen);

		if (this.recorder is { } recorder)
		{
			recorder.DrawRects(this, pen, [rect]);
			return;
		}

		if (this.CanCalculateShapes && this.TryStrokeShape(pen, rect, SizeF.Empty))
		{
			return;
		}

		GraphicsPath path = this.RentPath();
		path.AddRectangle(rect);
		this.DrawPathCore(pen, path);
	}

	/// <summary>
	/// Draws the outline of a <see cref="Rectangle" /> rectangle specified by <paramref name="rect"/>.
	/// </summary>
	/// <param name="pen">A <see cref="Pen" /> that determines the color, width, and style of the rectangle.</param>
	/// <param name="rect">A <see cref="Rectangle" /> structure that represents the rectangle to draw.</param>
	public void DrawRectangle(Pen pen, Rectangle rect)
	{
		Arguments.ThrowIfNull(pen);

		if (this.recorder is { } recorder)
		{
			recorder.DrawRects(this, pen, [rect]);
			return;
		}

		if (this.CanCalculateShapes && this.TryStrokeShape(pen, rect, SizeF.Empty))
		{
			return;
		}

		GraphicsPath path = this.RentPath();
		path.AddRectangle(rect);
		this.DrawPathCore(pen, path);
	}

	/// <summary>
	/// Draws a rectangle specified by a coordinate pair, a width, and a height.
	/// </summary>
	/// <param name="pen">A <see cref="Pen" /> that determines the color, width, and style of the rectangle.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the rectangle to draw.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the rectangle to draw.</param>
	/// <param name="width">The width of the rectangle to draw.</param>
	/// <param name="height">The height of the rectangle to draw.</param>
	public void DrawRectangle(Pen pen, float x, float y, float width, float height)
		=> this.DrawRectangle(pen, new RectangleF(x, y, width, height));

	/// <summary>
	/// Draws a rectangle specified by a coordinate pair, a width, and a height.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the rectangle.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the rectangle to draw.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the rectangle to draw.</param>
	/// <param name="width">Width of the rectangle to draw.</param>
	/// <param name="height">Height of the rectangle to draw.</param>
	public void DrawRectangle(Pen pen, int x, int y, int width, int height)
		=> this.DrawRectangle(pen, new Rectangle(x, y, width, height));

	/// <summary>
	/// Draws a series of rectangles specified by <see cref="RectangleF"/> structures.
	/// </summary>
	/// <param name="pen">
	/// <see cref="Pen" /> that determines the color, width, and style of the rectangles.
	/// </param>
	/// <param name="rects">
	/// Array of <see cref="RectangleF"/> structures that represent the rectangles to draw.
	/// </param>
	public void DrawRectangles(Pen pen, RectangleF[] rects)
	{
		Arguments.ThrowIfNull(pen);
		Arguments.ThrowIfNull(rects);

		if (this.recorder is { } recorder)
		{
			recorder.DrawRects(this, pen, rects);
			return;
		}

		GraphicsPath path = this.RentPath();
		path.AddRectangles(rects);
		this.DrawPathCore(pen, path);
	}

	/// <summary>
	/// Draws a series of rectangles specified by <see cref="Rectangle"/> structures.
	/// </summary>
	/// <param name="pen">
	/// <see cref="Pen" /> that determines the color, width, and style of the rectangles.
	/// </param>
	/// <param name="rects">
	/// Array of <see cref="Rectangle"/> structures that represent the rectangles to draw.
	/// </param>
	public void DrawRectangles(Pen pen, Rectangle[] rects)
	{
		Arguments.ThrowIfNull(pen);
		Arguments.ThrowIfNull(rects);

		if (this.recorder is { } recorder)
		{
			recorder.DrawRects(this, pen, Array.ConvertAll(rects, r => (RectangleF)r));
			return;
		}

		GraphicsPath path = this.RentPath();
		path.AddRectangles(rects);
		this.DrawPathCore(pen, path);
	}
}
