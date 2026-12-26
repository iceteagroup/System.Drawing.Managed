// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Markup;

#if NET9_0_OR_GREATER
using System.Drawing.Imaging.Effects;
#endif

namespace System.Drawing.Fluent;

/// <summary>
/// Fluent drawing: the methods of <see cref="Graphics"/> as extension methods that return the graphics, so that calls
/// can be chained. This is an extension of System.Drawing.Managed.
/// </summary>
/// <remarks>
/// A method has the name of what it draws: with a <see cref="Pen"/> it draws the outline of a shape, with a
/// <see cref="Brush"/> it fills it. Each one calls the method of <see cref="Graphics"/> with the same parameters.
/// </remarks>
public static partial class GraphicsFluentExtensions
{
	/// <summary>Draws the outline of a rectangle.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="rect">The rectangle.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawRectangle(Pen, Rectangle)"/>
	public static Graphics Rectangle(this Graphics graphics, Pen pen, Rectangle rect)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawRectangle(pen, rect);
		return graphics;
	}

	/// <summary>Draws the outline of a rectangle.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="rect">The rectangle.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawRectangle(Pen, RectangleF)"/>
	public static Graphics Rectangle(this Graphics graphics, Pen pen, RectangleF rect)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawRectangle(pen, rect);
		return graphics;
	}

	/// <summary>Draws the outline of a rectangle.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawRectangle(Pen, float, float, float, float)"/>
	public static Graphics Rectangle(this Graphics graphics, Pen pen, float x, float y, float width, float height)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawRectangle(pen, x, y, width, height);
		return graphics;
	}

	/// <summary>Draws the outline of a rectangle.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawRectangle(Pen, int, int, int, int)"/>
	public static Graphics Rectangle(this Graphics graphics, Pen pen, int x, int y, int width, int height)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawRectangle(pen, x, y, width, height);
		return graphics;
	}

	/// <summary>Fills a rectangle.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="rect">The rectangle.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillRectangle(Brush, Rectangle)"/>
	public static Graphics Rectangle(this Graphics graphics, Brush brush, Rectangle rect)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillRectangle(brush, rect);
		return graphics;
	}

	/// <summary>Fills a rectangle.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="rect">The rectangle.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillRectangle(Brush, RectangleF)"/>
	public static Graphics Rectangle(this Graphics graphics, Brush brush, RectangleF rect)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillRectangle(brush, rect);
		return graphics;
	}

	/// <summary>Fills a rectangle.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillRectangle(Brush, float, float, float, float)"/>
	public static Graphics Rectangle(this Graphics graphics, Brush brush, float x, float y, float width, float height)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillRectangle(brush, x, y, width, height);
		return graphics;
	}

	/// <summary>Fills a rectangle.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillRectangle(Brush, int, int, int, int)"/>
	public static Graphics Rectangle(this Graphics graphics, Brush brush, int x, int y, int width, int height)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillRectangle(brush, x, y, width, height);
		return graphics;
	}

	/// <summary>Draws the outline of rectangles.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="rects">The rectangles.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawRectangles(Pen, RectangleF[])"/>
	public static Graphics Rectangles(this Graphics graphics, Pen pen, RectangleF[] rects)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawRectangles(pen, rects);
		return graphics;
	}

	/// <summary>Draws the outline of rectangles.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="rects">The rectangles.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawRectangles(Pen, Rectangle[])"/>
	public static Graphics Rectangles(this Graphics graphics, Pen pen, Rectangle[] rects)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawRectangles(pen, rects);
		return graphics;
	}

	/// <summary>Draws the outline of rectangles.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="rects">The rectangles.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawRectangles(Pen, ReadOnlySpan{Rectangle})"/>
	public static Graphics Rectangles(this Graphics graphics, Pen pen, params ReadOnlySpan<Rectangle> rects)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawRectangles(pen, rects);
		return graphics;
	}

	/// <summary>Draws the outline of rectangles.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="rects">The rectangles.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawRectangles(Pen, ReadOnlySpan{RectangleF})"/>
	public static Graphics Rectangles(this Graphics graphics, Pen pen, params ReadOnlySpan<RectangleF> rects)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawRectangles(pen, rects);
		return graphics;
	}

	/// <summary>Fills rectangles.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="rects">The rectangles.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillRectangles(Brush, RectangleF[])"/>
	public static Graphics Rectangles(this Graphics graphics, Brush brush, RectangleF[] rects)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillRectangles(brush, rects);
		return graphics;
	}

	/// <summary>Fills rectangles.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="rects">The rectangles.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillRectangles(Brush, Rectangle[])"/>
	public static Graphics Rectangles(this Graphics graphics, Brush brush, Rectangle[] rects)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillRectangles(brush, rects);
		return graphics;
	}

	/// <summary>Fills rectangles.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="rects">The rectangles.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillRectangles(Brush, ReadOnlySpan{Rectangle})"/>
	public static Graphics Rectangles(this Graphics graphics, Brush brush, params ReadOnlySpan<Rectangle> rects)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillRectangles(brush, rects);
		return graphics;
	}

	/// <summary>Fills rectangles.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="rects">The rectangles.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillRectangles(Brush, ReadOnlySpan{RectangleF})"/>
	public static Graphics Rectangles(this Graphics graphics, Brush brush, params ReadOnlySpan<RectangleF> rects)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillRectangles(brush, rects);
		return graphics;
	}

	/// <summary>Draws the outline of a rectangle with rounded corners.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="rect">The rectangle.</param>
	/// <param name="radius">The width and height of the ellipse of the corners.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawRoundedRectangle(Pen, Rectangle, Size)"/>
	public static Graphics RoundedRectangle(this Graphics graphics, Pen pen, Rectangle rect, Size radius)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawRoundedRectangle(pen, rect, radius);
		return graphics;
	}

	/// <summary>Draws the outline of a rectangle with rounded corners.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="rect">The rectangle.</param>
	/// <param name="radius">The width and height of the ellipse of the corners.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawRoundedRectangle(Pen, RectangleF, SizeF)"/>
	public static Graphics RoundedRectangle(this Graphics graphics, Pen pen, RectangleF rect, SizeF radius)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawRoundedRectangle(pen, rect, radius);
		return graphics;
	}

	/// <summary>Fills a rectangle with rounded corners.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="rect">The rectangle.</param>
	/// <param name="radius">The width and height of the ellipse of the corners.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillRoundedRectangle(Brush, Rectangle, Size)"/>
	public static Graphics RoundedRectangle(this Graphics graphics, Brush brush, Rectangle rect, Size radius)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillRoundedRectangle(brush, rect, radius);
		return graphics;
	}

	/// <summary>Fills a rectangle with rounded corners.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="rect">The rectangle.</param>
	/// <param name="radius">The width and height of the ellipse of the corners.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillRoundedRectangle(Brush, RectangleF, SizeF)"/>
	public static Graphics RoundedRectangle(this Graphics graphics, Brush brush, RectangleF rect, SizeF radius)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillRoundedRectangle(brush, rect, radius);
		return graphics;
	}

	/// <summary>Draws the outline of an ellipse.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="rect">The rectangle.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawEllipse(Pen, Rectangle)"/>
	public static Graphics Ellipse(this Graphics graphics, Pen pen, Rectangle rect)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawEllipse(pen, rect);
		return graphics;
	}

	/// <summary>Draws the outline of an ellipse.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="rect">The rectangle.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawEllipse(Pen, RectangleF)"/>
	public static Graphics Ellipse(this Graphics graphics, Pen pen, RectangleF rect)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawEllipse(pen, rect);
		return graphics;
	}

	/// <summary>Draws the outline of an ellipse.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawEllipse(Pen, float, float, float, float)"/>
	public static Graphics Ellipse(this Graphics graphics, Pen pen, float x, float y, float width, float height)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawEllipse(pen, x, y, width, height);
		return graphics;
	}

	/// <summary>Draws the outline of an ellipse.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawEllipse(Pen, int, int, int, int)"/>
	public static Graphics Ellipse(this Graphics graphics, Pen pen, int x, int y, int width, int height)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawEllipse(pen, x, y, width, height);
		return graphics;
	}

	/// <summary>Fills an ellipse.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="rect">The rectangle.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillEllipse(Brush, Rectangle)"/>
	public static Graphics Ellipse(this Graphics graphics, Brush brush, Rectangle rect)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillEllipse(brush, rect);
		return graphics;
	}

	/// <summary>Fills an ellipse.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="rect">The rectangle.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillEllipse(Brush, RectangleF)"/>
	public static Graphics Ellipse(this Graphics graphics, Brush brush, RectangleF rect)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillEllipse(brush, rect);
		return graphics;
	}

	/// <summary>Fills an ellipse.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillEllipse(Brush, float, float, float, float)"/>
	public static Graphics Ellipse(this Graphics graphics, Brush brush, float x, float y, float width, float height)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillEllipse(brush, x, y, width, height);
		return graphics;
	}

	/// <summary>Fills an ellipse.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillEllipse(Brush, int, int, int, int)"/>
	public static Graphics Ellipse(this Graphics graphics, Brush brush, int x, int y, int width, int height)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillEllipse(brush, x, y, width, height);
		return graphics;
	}

	/// <summary>Draws the outline of a pie slice.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="rect">The rectangle.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawPie(Pen, Rectangle, float, float)"/>
	public static Graphics Pie(this Graphics graphics, Pen pen, Rectangle rect, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawPie(pen, rect, startAngle, sweepAngle);
		return graphics;
	}

	/// <summary>Draws the outline of a pie slice.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="rect">The rectangle.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawPie(Pen, RectangleF, float, float)"/>
	public static Graphics Pie(this Graphics graphics, Pen pen, RectangleF rect, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawPie(pen, rect, startAngle, sweepAngle);
		return graphics;
	}

	/// <summary>Draws the outline of a pie slice.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawPie(Pen, float, float, float, float, float, float)"/>
	public static Graphics Pie(this Graphics graphics, Pen pen, float x, float y, float width, float height, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawPie(pen, x, y, width, height, startAngle, sweepAngle);
		return graphics;
	}

	/// <summary>Draws the outline of a pie slice.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawPie(Pen, int, int, int, int, int, int)"/>
	public static Graphics Pie(this Graphics graphics, Pen pen, int x, int y, int width, int height, int startAngle, int sweepAngle)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawPie(pen, x, y, width, height, startAngle, sweepAngle);
		return graphics;
	}

	/// <summary>Fills a pie slice.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="rect">The rectangle.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillPie(Brush, Rectangle, float, float)"/>
	public static Graphics Pie(this Graphics graphics, Brush brush, Rectangle rect, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillPie(brush, rect, startAngle, sweepAngle);
		return graphics;
	}

	/// <summary>Fills a pie slice.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="rect">The rectangle.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillPie(Brush, RectangleF, float, float)"/>
	public static Graphics Pie(this Graphics graphics, Brush brush, RectangleF rect, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillPie(brush, rect, startAngle, sweepAngle);
		return graphics;
	}

	/// <summary>Fills a pie slice.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillPie(Brush, float, float, float, float, float, float)"/>
	public static Graphics Pie(this Graphics graphics, Brush brush, float x, float y, float width, float height, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillPie(brush, x, y, width, height, startAngle, sweepAngle);
		return graphics;
	}

	/// <summary>Fills a pie slice.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillPie(Brush, int, int, int, int, int, int)"/>
	public static Graphics Pie(this Graphics graphics, Brush brush, int x, int y, int width, int height, int startAngle, int sweepAngle)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillPie(brush, x, y, width, height, startAngle, sweepAngle);
		return graphics;
	}

	/// <summary>Draws the outline of a polygon.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawPolygon(Pen, PointF[])"/>
	public static Graphics Polygon(this Graphics graphics, Pen pen, PointF[] points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawPolygon(pen, points);
		return graphics;
	}

	/// <summary>Draws the outline of a polygon.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawPolygon(Pen, Point[])"/>
	public static Graphics Polygon(this Graphics graphics, Pen pen, Point[] points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawPolygon(pen, points);
		return graphics;
	}

	/// <summary>Draws the outline of a polygon.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawPolygon(Pen, ReadOnlySpan{Point})"/>
	public static Graphics Polygon(this Graphics graphics, Pen pen, params ReadOnlySpan<Point> points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawPolygon(pen, points);
		return graphics;
	}

	/// <summary>Draws the outline of a polygon.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawPolygon(Pen, ReadOnlySpan{PointF})"/>
	public static Graphics Polygon(this Graphics graphics, Pen pen, params ReadOnlySpan<PointF> points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawPolygon(pen, points);
		return graphics;
	}

	/// <summary>Fills a polygon.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillPolygon(Brush, PointF[])"/>
	public static Graphics Polygon(this Graphics graphics, Brush brush, PointF[] points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillPolygon(brush, points);
		return graphics;
	}

	/// <summary>Fills a polygon.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <param name="fillMode">How the interior is found.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillPolygon(Brush, PointF[], FillMode)"/>
	public static Graphics Polygon(this Graphics graphics, Brush brush, PointF[] points, FillMode fillMode)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillPolygon(brush, points, fillMode);
		return graphics;
	}

	/// <summary>Fills a polygon.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillPolygon(Brush, Point[])"/>
	public static Graphics Polygon(this Graphics graphics, Brush brush, Point[] points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillPolygon(brush, points);
		return graphics;
	}

	/// <summary>Fills a polygon.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <param name="fillMode">How the interior is found.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillPolygon(Brush, Point[], FillMode)"/>
	public static Graphics Polygon(this Graphics graphics, Brush brush, Point[] points, FillMode fillMode)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillPolygon(brush, points, fillMode);
		return graphics;
	}

	/// <summary>Fills a polygon.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <param name="fillMode">How the interior is found.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillPolygon(Brush, ReadOnlySpan{Point}, FillMode)"/>
	public static Graphics Polygon(this Graphics graphics, Brush brush, ReadOnlySpan<Point> points, FillMode fillMode)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillPolygon(brush, points, fillMode);
		return graphics;
	}

	/// <summary>Fills a polygon.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <param name="fillMode">How the interior is found.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillPolygon(Brush, ReadOnlySpan{PointF}, FillMode)"/>
	public static Graphics Polygon(this Graphics graphics, Brush brush, ReadOnlySpan<PointF> points, FillMode fillMode)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillPolygon(brush, points, fillMode);
		return graphics;
	}

	/// <summary>Fills a polygon.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillPolygon(Brush, ReadOnlySpan{Point})"/>
	public static Graphics Polygon(this Graphics graphics, Brush brush, params ReadOnlySpan<Point> points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillPolygon(brush, points);
		return graphics;
	}

	/// <summary>Fills a polygon.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillPolygon(Brush, ReadOnlySpan{PointF})"/>
	public static Graphics Polygon(this Graphics graphics, Brush brush, params ReadOnlySpan<PointF> points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillPolygon(brush, points);
		return graphics;
	}

	/// <summary>Draws the outline of a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawClosedCurve(Pen, PointF[])"/>
	public static Graphics ClosedCurve(this Graphics graphics, Pen pen, PointF[] points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawClosedCurve(pen, points);
		return graphics;
	}

	/// <summary>Draws the outline of a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawClosedCurve(Pen, PointF[], float)"/>
	public static Graphics ClosedCurve(this Graphics graphics, Pen pen, PointF[] points, float tension)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawClosedCurve(pen, points, tension);
		return graphics;
	}

	/// <summary>Draws the outline of a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <param name="fillMode">How the interior is found.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawClosedCurve(Pen, PointF[], float, FillMode)"/>
	public static Graphics ClosedCurve(this Graphics graphics, Pen pen, PointF[] points, float tension, FillMode fillMode)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawClosedCurve(pen, points, tension, fillMode);
		return graphics;
	}

	/// <summary>Draws the outline of a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawClosedCurve(Pen, Point[])"/>
	public static Graphics ClosedCurve(this Graphics graphics, Pen pen, Point[] points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawClosedCurve(pen, points);
		return graphics;
	}

	/// <summary>Draws the outline of a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawClosedCurve(Pen, Point[], float)"/>
	public static Graphics ClosedCurve(this Graphics graphics, Pen pen, Point[] points, float tension)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawClosedCurve(pen, points, tension);
		return graphics;
	}

	/// <summary>Draws the outline of a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <param name="fillMode">How the interior is found.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawClosedCurve(Pen, Point[], float, FillMode)"/>
	public static Graphics ClosedCurve(this Graphics graphics, Pen pen, Point[] points, float tension, FillMode fillMode)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawClosedCurve(pen, points, tension, fillMode);
		return graphics;
	}

	/// <summary>Draws the outline of a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <param name="fillMode">How the interior is found.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawClosedCurve(Pen, ReadOnlySpan{Point}, float, FillMode)"/>
	public static Graphics ClosedCurve(this Graphics graphics, Pen pen, ReadOnlySpan<Point> points, float tension, FillMode fillMode)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawClosedCurve(pen, points, tension, fillMode);
		return graphics;
	}

	/// <summary>Draws the outline of a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <param name="fillMode">How the interior is found.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawClosedCurve(Pen, ReadOnlySpan{PointF}, float, FillMode)"/>
	public static Graphics ClosedCurve(this Graphics graphics, Pen pen, ReadOnlySpan<PointF> points, float tension, FillMode fillMode)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawClosedCurve(pen, points, tension, fillMode);
		return graphics;
	}

	/// <summary>Draws the outline of a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawClosedCurve(Pen, ReadOnlySpan{Point})"/>
	public static Graphics ClosedCurve(this Graphics graphics, Pen pen, params ReadOnlySpan<Point> points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawClosedCurve(pen, points);
		return graphics;
	}

	/// <summary>Draws the outline of a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawClosedCurve(Pen, ReadOnlySpan{PointF})"/>
	public static Graphics ClosedCurve(this Graphics graphics, Pen pen, params ReadOnlySpan<PointF> points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawClosedCurve(pen, points);
		return graphics;
	}

	/// <summary>Fills a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillClosedCurve(Brush, PointF[])"/>
	public static Graphics ClosedCurve(this Graphics graphics, Brush brush, PointF[] points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillClosedCurve(brush, points);
		return graphics;
	}

	/// <summary>Fills a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <param name="fillMode">How the interior is found.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillClosedCurve(Brush, PointF[], FillMode)"/>
	public static Graphics ClosedCurve(this Graphics graphics, Brush brush, PointF[] points, FillMode fillMode)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillClosedCurve(brush, points, fillMode);
		return graphics;
	}

	/// <summary>Fills a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <param name="fillMode">How the interior is found.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillClosedCurve(Brush, PointF[], FillMode, float)"/>
	public static Graphics ClosedCurve(this Graphics graphics, Brush brush, PointF[] points, FillMode fillMode, float tension)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillClosedCurve(brush, points, fillMode, tension);
		return graphics;
	}

	/// <summary>Fills a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillClosedCurve(Brush, PointF[], float)"/>
	public static Graphics ClosedCurve(this Graphics graphics, Brush brush, PointF[] points, float tension)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillClosedCurve(brush, points, tension);
		return graphics;
	}

	/// <summary>Fills a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillClosedCurve(Brush, Point[])"/>
	public static Graphics ClosedCurve(this Graphics graphics, Brush brush, Point[] points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillClosedCurve(brush, points);
		return graphics;
	}

	/// <summary>Fills a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <param name="fillMode">How the interior is found.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillClosedCurve(Brush, Point[], FillMode)"/>
	public static Graphics ClosedCurve(this Graphics graphics, Brush brush, Point[] points, FillMode fillMode)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillClosedCurve(brush, points, fillMode);
		return graphics;
	}

	/// <summary>Fills a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <param name="fillMode">How the interior is found.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillClosedCurve(Brush, Point[], FillMode, float)"/>
	public static Graphics ClosedCurve(this Graphics graphics, Brush brush, Point[] points, FillMode fillMode, float tension)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillClosedCurve(brush, points, fillMode, tension);
		return graphics;
	}

	/// <summary>Fills a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillClosedCurve(Brush, Point[], float)"/>
	public static Graphics ClosedCurve(this Graphics graphics, Brush brush, Point[] points, float tension)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillClosedCurve(brush, points, tension);
		return graphics;
	}

	/// <summary>Fills a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <param name="fillMode">How the interior is found.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillClosedCurve(Brush, ReadOnlySpan{Point}, FillMode)"/>
	public static Graphics ClosedCurve(this Graphics graphics, Brush brush, ReadOnlySpan<Point> points, FillMode fillMode)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillClosedCurve(brush, points, fillMode);
		return graphics;
	}

	/// <summary>Fills a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <param name="fillMode">How the interior is found.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillClosedCurve(Brush, ReadOnlySpan{Point}, FillMode, float)"/>
	public static Graphics ClosedCurve(this Graphics graphics, Brush brush, ReadOnlySpan<Point> points, FillMode fillMode, float tension)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillClosedCurve(brush, points, fillMode, tension);
		return graphics;
	}

	/// <summary>Fills a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <param name="fillMode">How the interior is found.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillClosedCurve(Brush, ReadOnlySpan{PointF}, FillMode)"/>
	public static Graphics ClosedCurve(this Graphics graphics, Brush brush, ReadOnlySpan<PointF> points, FillMode fillMode)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillClosedCurve(brush, points, fillMode);
		return graphics;
	}

	/// <summary>Fills a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <param name="fillMode">How the interior is found.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillClosedCurve(Brush, ReadOnlySpan{PointF}, FillMode, float)"/>
	public static Graphics ClosedCurve(this Graphics graphics, Brush brush, ReadOnlySpan<PointF> points, FillMode fillMode, float tension)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillClosedCurve(brush, points, fillMode, tension);
		return graphics;
	}

	/// <summary>Fills a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillClosedCurve(Brush, ReadOnlySpan{Point})"/>
	public static Graphics ClosedCurve(this Graphics graphics, Brush brush, params ReadOnlySpan<Point> points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillClosedCurve(brush, points);
		return graphics;
	}

	/// <summary>Fills a closed curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillClosedCurve(Brush, ReadOnlySpan{PointF})"/>
	public static Graphics ClosedCurve(this Graphics graphics, Brush brush, params ReadOnlySpan<PointF> points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillClosedCurve(brush, points);
		return graphics;
	}

	/// <summary>Draws the outline of a path.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen that draws the outline.</param>
	/// <param name="path">The path.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawPath(Pen, GraphicsPath)"/>
	public static Graphics Path(this Graphics graphics, Pen pen, GraphicsPath path)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawPath(pen, path);
		return graphics;
	}

	/// <summary>Fills a path.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="path">The path.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillPath(Brush, GraphicsPath)"/>
	public static Graphics Path(this Graphics graphics, Brush brush, GraphicsPath path)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillPath(brush, path);
		return graphics;
	}

	/// <summary>Fills a region.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="brush">The brush that fills the shape.</param>
	/// <param name="region">The region.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.FillRegion(Brush, Region)"/>
	public static Graphics Region(this Graphics graphics, Brush brush, Region region)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.FillRegion(brush, region);
		return graphics;
	}

	/// <summary>Draws a line.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="pt1">The first point.</param>
	/// <param name="pt2">The second point.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawLine(Pen, Point, Point)"/>
	public static Graphics Line(this Graphics graphics, Pen pen, Point pt1, Point pt2)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawLine(pen, pt1, pt2);
		return graphics;
	}

	/// <summary>Draws a line.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="pt1">The first point.</param>
	/// <param name="pt2">The second point.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawLine(Pen, PointF, PointF)"/>
	public static Graphics Line(this Graphics graphics, Pen pen, PointF pt1, PointF pt2)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawLine(pen, pt1, pt2);
		return graphics;
	}

	/// <summary>Draws a line.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="x1">The x-coordinate of the first point.</param>
	/// <param name="y1">The y-coordinate of the first point.</param>
	/// <param name="x2">The x-coordinate of the second point.</param>
	/// <param name="y2">The y-coordinate of the second point.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawLine(Pen, float, float, float, float)"/>
	public static Graphics Line(this Graphics graphics, Pen pen, float x1, float y1, float x2, float y2)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawLine(pen, x1, y1, x2, y2);
		return graphics;
	}

	/// <summary>Draws a line.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="x1">The x-coordinate of the first point.</param>
	/// <param name="y1">The y-coordinate of the first point.</param>
	/// <param name="x2">The x-coordinate of the second point.</param>
	/// <param name="y2">The y-coordinate of the second point.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawLine(Pen, int, int, int, int)"/>
	public static Graphics Line(this Graphics graphics, Pen pen, int x1, int y1, int x2, int y2)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawLine(pen, x1, y1, x2, y2);
		return graphics;
	}

	/// <summary>Draws connected lines.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawLines(Pen, PointF[])"/>
	public static Graphics Lines(this Graphics graphics, Pen pen, PointF[] points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawLines(pen, points);
		return graphics;
	}

	/// <summary>Draws connected lines.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawLines(Pen, Point[])"/>
	public static Graphics Lines(this Graphics graphics, Pen pen, Point[] points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawLines(pen, points);
		return graphics;
	}

	/// <summary>Draws connected lines.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawLines(Pen, ReadOnlySpan{Point})"/>
	public static Graphics Lines(this Graphics graphics, Pen pen, params ReadOnlySpan<Point> points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawLines(pen, points);
		return graphics;
	}

	/// <summary>Draws connected lines.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawLines(Pen, ReadOnlySpan{PointF})"/>
	public static Graphics Lines(this Graphics graphics, Pen pen, params ReadOnlySpan<PointF> points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawLines(pen, points);
		return graphics;
	}

	/// <summary>Draws an arc of an ellipse.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="rect">The rectangle.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawArc(Pen, Rectangle, float, float)"/>
	public static Graphics Arc(this Graphics graphics, Pen pen, Rectangle rect, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawArc(pen, rect, startAngle, sweepAngle);
		return graphics;
	}

	/// <summary>Draws an arc of an ellipse.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="rect">The rectangle.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawArc(Pen, RectangleF, float, float)"/>
	public static Graphics Arc(this Graphics graphics, Pen pen, RectangleF rect, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawArc(pen, rect, startAngle, sweepAngle);
		return graphics;
	}

	/// <summary>Draws an arc of an ellipse.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawArc(Pen, float, float, float, float, float, float)"/>
	public static Graphics Arc(this Graphics graphics, Pen pen, float x, float y, float width, float height, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawArc(pen, x, y, width, height, startAngle, sweepAngle);
		return graphics;
	}

	/// <summary>Draws an arc of an ellipse.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawArc(Pen, int, int, int, int, int, int)"/>
	public static Graphics Arc(this Graphics graphics, Pen pen, int x, int y, int width, int height, int startAngle, int sweepAngle)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawArc(pen, x, y, width, height, startAngle, sweepAngle);
		return graphics;
	}

	/// <summary>Draws a Bézier curve.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="pt1">The first point.</param>
	/// <param name="pt2">The second point.</param>
	/// <param name="pt3">The third point.</param>
	/// <param name="pt4">The fourth point.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawBezier(Pen, Point, Point, Point, Point)"/>
	public static Graphics Bezier(this Graphics graphics, Pen pen, Point pt1, Point pt2, Point pt3, Point pt4)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawBezier(pen, pt1, pt2, pt3, pt4);
		return graphics;
	}

	/// <summary>Draws a Bézier curve.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="pt1">The first point.</param>
	/// <param name="pt2">The second point.</param>
	/// <param name="pt3">The third point.</param>
	/// <param name="pt4">The fourth point.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawBezier(Pen, PointF, PointF, PointF, PointF)"/>
	public static Graphics Bezier(this Graphics graphics, Pen pen, PointF pt1, PointF pt2, PointF pt3, PointF pt4)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawBezier(pen, pt1, pt2, pt3, pt4);
		return graphics;
	}

	/// <summary>Draws a Bézier curve.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="x1">The x-coordinate of the first point.</param>
	/// <param name="y1">The y-coordinate of the first point.</param>
	/// <param name="x2">The x-coordinate of the second point.</param>
	/// <param name="y2">The y-coordinate of the second point.</param>
	/// <param name="x3">The x-coordinate of the third point.</param>
	/// <param name="y3">The y-coordinate of the third point.</param>
	/// <param name="x4">The x-coordinate of the fourth point.</param>
	/// <param name="y4">The y-coordinate of the fourth point.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawBezier(Pen, float, float, float, float, float, float, float, float)"/>
	public static Graphics Bezier(this Graphics graphics, Pen pen, float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawBezier(pen, x1, y1, x2, y2, x3, y3, x4, y4);
		return graphics;
	}

	/// <summary>Draws connected Bézier curves.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawBeziers(Pen, PointF[])"/>
	public static Graphics Beziers(this Graphics graphics, Pen pen, PointF[] points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawBeziers(pen, points);
		return graphics;
	}

	/// <summary>Draws connected Bézier curves.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawBeziers(Pen, Point[])"/>
	public static Graphics Beziers(this Graphics graphics, Pen pen, Point[] points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawBeziers(pen, points);
		return graphics;
	}

	/// <summary>Draws connected Bézier curves.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawBeziers(Pen, ReadOnlySpan{Point})"/>
	public static Graphics Beziers(this Graphics graphics, Pen pen, params ReadOnlySpan<Point> points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawBeziers(pen, points);
		return graphics;
	}

	/// <summary>Draws connected Bézier curves.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawBeziers(Pen, ReadOnlySpan{PointF})"/>
	public static Graphics Beziers(this Graphics graphics, Pen pen, params ReadOnlySpan<PointF> points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawBeziers(pen, points);
		return graphics;
	}

	/// <summary>Draws a curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawCurve(Pen, PointF[])"/>
	public static Graphics Curve(this Graphics graphics, Pen pen, PointF[] points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawCurve(pen, points);
		return graphics;
	}

	/// <summary>Draws a curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawCurve(Pen, PointF[], float)"/>
	public static Graphics Curve(this Graphics graphics, Pen pen, PointF[] points, float tension)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawCurve(pen, points, tension);
		return graphics;
	}

	/// <summary>Draws a curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <param name="offset">The index of the first point of the curve.</param>
	/// <param name="numberOfSegments">The number of segments of the curve.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawCurve(Pen, PointF[], int, int)"/>
	public static Graphics Curve(this Graphics graphics, Pen pen, PointF[] points, int offset, int numberOfSegments)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawCurve(pen, points, offset, numberOfSegments);
		return graphics;
	}

	/// <summary>Draws a curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <param name="offset">The index of the first point of the curve.</param>
	/// <param name="numberOfSegments">The number of segments of the curve.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawCurve(Pen, PointF[], int, int, float)"/>
	public static Graphics Curve(this Graphics graphics, Pen pen, PointF[] points, int offset, int numberOfSegments, float tension)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawCurve(pen, points, offset, numberOfSegments, tension);
		return graphics;
	}

	/// <summary>Draws a curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawCurve(Pen, Point[])"/>
	public static Graphics Curve(this Graphics graphics, Pen pen, Point[] points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawCurve(pen, points);
		return graphics;
	}

	/// <summary>Draws a curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawCurve(Pen, Point[], float)"/>
	public static Graphics Curve(this Graphics graphics, Pen pen, Point[] points, float tension)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawCurve(pen, points, tension);
		return graphics;
	}

	/// <summary>Draws a curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <param name="offset">The index of the first point of the curve.</param>
	/// <param name="numberOfSegments">The number of segments of the curve.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawCurve(Pen, Point[], int, int)"/>
	public static Graphics Curve(this Graphics graphics, Pen pen, Point[] points, int offset, int numberOfSegments)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawCurve(pen, points, offset, numberOfSegments);
		return graphics;
	}

	/// <summary>Draws a curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <param name="offset">The index of the first point of the curve.</param>
	/// <param name="numberOfSegments">The number of segments of the curve.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawCurve(Pen, Point[], int, int, float)"/>
	public static Graphics Curve(this Graphics graphics, Pen pen, Point[] points, int offset, int numberOfSegments, float tension)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawCurve(pen, points, offset, numberOfSegments, tension);
		return graphics;
	}

	/// <summary>Draws a curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawCurve(Pen, ReadOnlySpan{Point}, float)"/>
	public static Graphics Curve(this Graphics graphics, Pen pen, ReadOnlySpan<Point> points, float tension)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawCurve(pen, points, tension);
		return graphics;
	}

	/// <summary>Draws a curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <param name="offset">The index of the first point of the curve.</param>
	/// <param name="numberOfSegments">The number of segments of the curve.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawCurve(Pen, ReadOnlySpan{Point}, int, int, float)"/>
	public static Graphics Curve(this Graphics graphics, Pen pen, ReadOnlySpan<Point> points, int offset, int numberOfSegments, float tension)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawCurve(pen, points, offset, numberOfSegments, tension);
		return graphics;
	}

	/// <summary>Draws a curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawCurve(Pen, ReadOnlySpan{PointF}, float)"/>
	public static Graphics Curve(this Graphics graphics, Pen pen, ReadOnlySpan<PointF> points, float tension)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawCurve(pen, points, tension);
		return graphics;
	}

	/// <summary>Draws a curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <param name="offset">The index of the first point of the curve.</param>
	/// <param name="numberOfSegments">The number of segments of the curve.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawCurve(Pen, ReadOnlySpan{PointF}, int, int)"/>
	public static Graphics Curve(this Graphics graphics, Pen pen, ReadOnlySpan<PointF> points, int offset, int numberOfSegments)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawCurve(pen, points, offset, numberOfSegments);
		return graphics;
	}

	/// <summary>Draws a curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <param name="offset">The index of the first point of the curve.</param>
	/// <param name="numberOfSegments">The number of segments of the curve.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawCurve(Pen, ReadOnlySpan{PointF}, int, int, float)"/>
	public static Graphics Curve(this Graphics graphics, Pen pen, ReadOnlySpan<PointF> points, int offset, int numberOfSegments, float tension)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawCurve(pen, points, offset, numberOfSegments, tension);
		return graphics;
	}

	/// <summary>Draws a curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawCurve(Pen, ReadOnlySpan{Point})"/>
	public static Graphics Curve(this Graphics graphics, Pen pen, params ReadOnlySpan<Point> points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawCurve(pen, points);
		return graphics;
	}

	/// <summary>Draws a curve through points.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawCurve(Pen, ReadOnlySpan{PointF})"/>
	public static Graphics Curve(this Graphics graphics, Pen pen, params ReadOnlySpan<PointF> points)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawCurve(pen, points);
		return graphics;
	}

	/// <summary>Draws a text.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The brush of the text.</param>
	/// <param name="point">The upper-left corner.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawString(ReadOnlySpan{char}, Font, Brush, PointF)"/>
	public static Graphics Text(this Graphics graphics, ReadOnlySpan<char> s, Font font, Brush brush, PointF point)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawString(s, font, brush, point);
		return graphics;
	}

	/// <summary>Draws a text.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The brush of the text.</param>
	/// <param name="point">The upper-left corner.</param>
	/// <param name="format">The format, or <see langword="null"/> for the default one.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawString(ReadOnlySpan{char}, Font, Brush, PointF, StringFormat)"/>
	public static Graphics Text(this Graphics graphics, ReadOnlySpan<char> s, Font font, Brush brush, PointF point, StringFormat? format)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawString(s, font, brush, point, format);
		return graphics;
	}

	/// <summary>Draws a text.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The brush of the text.</param>
	/// <param name="layoutRectangle">The rectangle of the text.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawString(ReadOnlySpan{char}, Font, Brush, RectangleF)"/>
	public static Graphics Text(this Graphics graphics, ReadOnlySpan<char> s, Font font, Brush brush, RectangleF layoutRectangle)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawString(s, font, brush, layoutRectangle);
		return graphics;
	}

	/// <summary>Draws a text.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The brush of the text.</param>
	/// <param name="layoutRectangle">The rectangle of the text.</param>
	/// <param name="format">The format, or <see langword="null"/> for the default one.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawString(ReadOnlySpan{char}, Font, Brush, RectangleF, StringFormat)"/>
	public static Graphics Text(this Graphics graphics, ReadOnlySpan<char> s, Font font, Brush brush, RectangleF layoutRectangle, StringFormat? format)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawString(s, font, brush, layoutRectangle, format);
		return graphics;
	}

	/// <summary>Draws a text.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The brush of the text.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawString(ReadOnlySpan{char}, Font, Brush, float, float)"/>
	public static Graphics Text(this Graphics graphics, ReadOnlySpan<char> s, Font font, Brush brush, float x, float y)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawString(s, font, brush, x, y);
		return graphics;
	}

	/// <summary>Draws a text.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The brush of the text.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="format">The format, or <see langword="null"/> for the default one.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawString(ReadOnlySpan{char}, Font, Brush, float, float, StringFormat)"/>
	public static Graphics Text(this Graphics graphics, ReadOnlySpan<char> s, Font font, Brush brush, float x, float y, StringFormat? format)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawString(s, font, brush, x, y, format);
		return graphics;
	}

	/// <summary>Draws a text.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The brush of the text.</param>
	/// <param name="point">The upper-left corner.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawString(string, Font, Brush, PointF)"/>
	public static Graphics Text(this Graphics graphics, string? s, Font font, Brush brush, PointF point)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawString(s, font, brush, point);
		return graphics;
	}

	/// <summary>Draws a text.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The brush of the text.</param>
	/// <param name="point">The upper-left corner.</param>
	/// <param name="format">The format, or <see langword="null"/> for the default one.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawString(string, Font, Brush, PointF, StringFormat)"/>
	public static Graphics Text(this Graphics graphics, string? s, Font font, Brush brush, PointF point, StringFormat? format)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawString(s, font, brush, point, format);
		return graphics;
	}

	/// <summary>Draws a text.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The brush of the text.</param>
	/// <param name="layoutRectangle">The rectangle of the text.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawString(string, Font, Brush, RectangleF)"/>
	public static Graphics Text(this Graphics graphics, string? s, Font font, Brush brush, RectangleF layoutRectangle)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawString(s, font, brush, layoutRectangle);
		return graphics;
	}

	/// <summary>Draws a text.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The brush of the text.</param>
	/// <param name="layoutRectangle">The rectangle of the text.</param>
	/// <param name="format">The format, or <see langword="null"/> for the default one.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawString(string, Font, Brush, RectangleF, StringFormat)"/>
	public static Graphics Text(this Graphics graphics, string? s, Font font, Brush brush, RectangleF layoutRectangle, StringFormat? format)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawString(s, font, brush, layoutRectangle, format);
		return graphics;
	}

	/// <summary>Draws a text.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The brush of the text.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawString(string, Font, Brush, float, float)"/>
	public static Graphics Text(this Graphics graphics, string? s, Font font, Brush brush, float x, float y)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawString(s, font, brush, x, y);
		return graphics;
	}

	/// <summary>Draws a text.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="s">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The brush of the text.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="format">The format, or <see langword="null"/> for the default one.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawString(string, Font, Brush, float, float, StringFormat)"/>
	public static Graphics Text(this Graphics graphics, string? s, Font font, Brush brush, float x, float y, StringFormat? format)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawString(s, font, brush, x, y, format);
		return graphics;
	}

	/// <summary>Draws a Markdown text.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="text">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="bounds">The rectangle the lines wrap in.</param>
	/// <param name="style">The look, or <see langword="null"/> for the default one.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawMarkdown(string, Font, RectangleF, MarkupStyle)"/>
	public static Graphics Markdown(this Graphics graphics, string? text, Font font, RectangleF bounds, MarkupStyle? style = null)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawMarkdown(text, font, bounds, style);
		return graphics;
	}

	/// <summary>Draws an HTML text.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="html">The HTML text.</param>
	/// <param name="font">The font.</param>
	/// <param name="bounds">The rectangle the lines wrap in.</param>
	/// <param name="style">The look, or <see langword="null"/> for the default one.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawHtml(string, Font, RectangleF, MarkupStyle)"/>
	public static Graphics Html(this Graphics graphics, string? html, Font font, RectangleF bounds, MarkupStyle? style = null)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawHtml(html, font, bounds, style);
		return graphics;
	}

	/// <summary>Draws an icon.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="icon">The icon.</param>
	/// <param name="targetRect">The rectangle the icon is drawn in.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawIcon(Icon, Rectangle)"/>
	public static Graphics Icon(this Graphics graphics, Icon icon, Rectangle targetRect)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawIcon(icon, targetRect);
		return graphics;
	}

	/// <summary>Draws an icon.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="icon">The icon.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawIcon(Icon, int, int)"/>
	public static Graphics Icon(this Graphics graphics, Icon icon, int x, int y)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawIcon(icon, x, y);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="point">The upper-left corner.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, Point)"/>
	public static Graphics Image(this Graphics graphics, Image image, Point point)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, point);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="point">The upper-left corner.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, PointF)"/>
	public static Graphics Image(this Graphics graphics, Image image, PointF point)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, point);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="destPoints">The upper-left, upper-right and lower-left corners of the parallelogram the image is drawn in.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, PointF[])"/>
	public static Graphics Image(this Graphics graphics, Image image, PointF[] destPoints)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, destPoints);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="destPoints">The upper-left, upper-right and lower-left corners of the parallelogram the image is drawn in.</param>
	/// <param name="srcRect">The part of the image to draw.</param>
	/// <param name="srcUnit">The unit of the part of the image.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, PointF[], RectangleF, GraphicsUnit)"/>
	public static Graphics Image(this Graphics graphics, Image image, PointF[] destPoints, RectangleF srcRect, GraphicsUnit srcUnit)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, destPoints, srcRect, srcUnit);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="destPoints">The upper-left, upper-right and lower-left corners of the parallelogram the image is drawn in.</param>
	/// <param name="srcRect">The part of the image to draw.</param>
	/// <param name="srcUnit">The unit of the part of the image.</param>
	/// <param name="imageAttr">The color adjustments, or <see langword="null"/> for none.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, PointF[], RectangleF, GraphicsUnit, ImageAttributes)"/>
	public static Graphics Image(this Graphics graphics, Image image, PointF[] destPoints, RectangleF srcRect, GraphicsUnit srcUnit, ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, destPoints, srcRect, srcUnit, imageAttr);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="destPoints">The upper-left, upper-right and lower-left corners of the parallelogram the image is drawn in.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, Point[])"/>
	public static Graphics Image(this Graphics graphics, Image image, Point[] destPoints)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, destPoints);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="destPoints">The upper-left, upper-right and lower-left corners of the parallelogram the image is drawn in.</param>
	/// <param name="srcRect">The part of the image to draw.</param>
	/// <param name="srcUnit">The unit of the part of the image.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, Point[], Rectangle, GraphicsUnit)"/>
	public static Graphics Image(this Graphics graphics, Image image, Point[] destPoints, Rectangle srcRect, GraphicsUnit srcUnit)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, destPoints, srcRect, srcUnit);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="destPoints">The upper-left, upper-right and lower-left corners of the parallelogram the image is drawn in.</param>
	/// <param name="srcRect">The part of the image to draw.</param>
	/// <param name="srcUnit">The unit of the part of the image.</param>
	/// <param name="imageAttr">The color adjustments, or <see langword="null"/> for none.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, Point[], Rectangle, GraphicsUnit, ImageAttributes)"/>
	public static Graphics Image(this Graphics graphics, Image image, Point[] destPoints, Rectangle srcRect, GraphicsUnit srcUnit, ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, destPoints, srcRect, srcUnit, imageAttr);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="destRect">The rectangle the image is drawn in.</param>
	/// <param name="srcRect">The part of the image to draw.</param>
	/// <param name="srcUnit">The unit of the part of the image.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, Rectangle, Rectangle, GraphicsUnit)"/>
	public static Graphics Image(this Graphics graphics, Image image, Rectangle destRect, Rectangle srcRect, GraphicsUnit srcUnit)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, destRect, srcRect, srcUnit);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="destRect">The rectangle the image is drawn in.</param>
	/// <param name="srcX">The x-coordinate of the part of the image to draw.</param>
	/// <param name="srcY">The y-coordinate of the part of the image to draw.</param>
	/// <param name="srcWidth">The width of the part of the image to draw.</param>
	/// <param name="srcHeight">The height of the part of the image to draw.</param>
	/// <param name="srcUnit">The unit of the part of the image.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, Rectangle, float, float, float, float, GraphicsUnit)"/>
	public static Graphics Image(this Graphics graphics, Image image, Rectangle destRect, float srcX, float srcY, float srcWidth, float srcHeight, GraphicsUnit srcUnit)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, destRect, srcX, srcY, srcWidth, srcHeight, srcUnit);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="destRect">The rectangle the image is drawn in.</param>
	/// <param name="srcX">The x-coordinate of the part of the image to draw.</param>
	/// <param name="srcY">The y-coordinate of the part of the image to draw.</param>
	/// <param name="srcWidth">The width of the part of the image to draw.</param>
	/// <param name="srcHeight">The height of the part of the image to draw.</param>
	/// <param name="srcUnit">The unit of the part of the image.</param>
	/// <param name="imageAttr">The color adjustments, or <see langword="null"/> for none.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, Rectangle, float, float, float, float, GraphicsUnit, ImageAttributes)"/>
	public static Graphics Image(this Graphics graphics, Image image, Rectangle destRect, float srcX, float srcY, float srcWidth, float srcHeight, GraphicsUnit srcUnit, ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, destRect, srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttr);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="destRect">The rectangle the image is drawn in.</param>
	/// <param name="srcX">The x-coordinate of the part of the image to draw.</param>
	/// <param name="srcY">The y-coordinate of the part of the image to draw.</param>
	/// <param name="srcWidth">The width of the part of the image to draw.</param>
	/// <param name="srcHeight">The height of the part of the image to draw.</param>
	/// <param name="srcUnit">The unit of the part of the image.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, Rectangle, int, int, int, int, GraphicsUnit)"/>
	public static Graphics Image(this Graphics graphics, Image image, Rectangle destRect, int srcX, int srcY, int srcWidth, int srcHeight, GraphicsUnit srcUnit)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, destRect, srcX, srcY, srcWidth, srcHeight, srcUnit);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="destRect">The rectangle the image is drawn in.</param>
	/// <param name="srcX">The x-coordinate of the part of the image to draw.</param>
	/// <param name="srcY">The y-coordinate of the part of the image to draw.</param>
	/// <param name="srcWidth">The width of the part of the image to draw.</param>
	/// <param name="srcHeight">The height of the part of the image to draw.</param>
	/// <param name="srcUnit">The unit of the part of the image.</param>
	/// <param name="imageAttr">The color adjustments, or <see langword="null"/> for none.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, Rectangle, int, int, int, int, GraphicsUnit, ImageAttributes)"/>
	public static Graphics Image(this Graphics graphics, Image image, Rectangle destRect, int srcX, int srcY, int srcWidth, int srcHeight, GraphicsUnit srcUnit, ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, destRect, srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttr);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="rect">The rectangle.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, Rectangle)"/>
	public static Graphics Image(this Graphics graphics, Image image, Rectangle rect)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, rect);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="destRect">The rectangle the image is drawn in.</param>
	/// <param name="srcRect">The part of the image to draw.</param>
	/// <param name="srcUnit">The unit of the part of the image.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, RectangleF, RectangleF, GraphicsUnit)"/>
	public static Graphics Image(this Graphics graphics, Image image, RectangleF destRect, RectangleF srcRect, GraphicsUnit srcUnit)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, destRect, srcRect, srcUnit);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="rect">The rectangle.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, RectangleF)"/>
	public static Graphics Image(this Graphics graphics, Image image, RectangleF rect)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, rect);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, float, float)"/>
	public static Graphics Image(this Graphics graphics, Image image, float x, float y)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, x, y);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="srcRect">The part of the image to draw.</param>
	/// <param name="srcUnit">The unit of the part of the image.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, float, float, RectangleF, GraphicsUnit)"/>
	public static Graphics Image(this Graphics graphics, Image image, float x, float y, RectangleF srcRect, GraphicsUnit srcUnit)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, x, y, srcRect, srcUnit);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, float, float, float, float)"/>
	public static Graphics Image(this Graphics graphics, Image image, float x, float y, float width, float height)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, x, y, width, height);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, int, int)"/>
	public static Graphics Image(this Graphics graphics, Image image, int x, int y)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, x, y);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="srcRect">The part of the image to draw.</param>
	/// <param name="srcUnit">The unit of the part of the image.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, int, int, Rectangle, GraphicsUnit)"/>
	public static Graphics Image(this Graphics graphics, Image image, int x, int y, Rectangle srcRect, GraphicsUnit srcUnit)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, x, y, srcRect, srcUnit);
		return graphics;
	}

	/// <summary>Draws an image.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, int, int, int, int)"/>
	public static Graphics Image(this Graphics graphics, Image image, int x, int y, int width, int height)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, x, y, width, height);
		return graphics;
	}

#if NET9_0_OR_GREATER
	/// <summary>Draws an image with an effect.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="effect">The effect applied to the image.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, Effect)"/>
	public static Graphics Image(this Graphics graphics, Image image, Effect effect)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, effect);
		return graphics;
	}

	/// <summary>Draws an image with an effect.</summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="effect">The effect applied to the image.</param>
	/// <param name="srcRect">The part of the image to draw.</param>
	/// <param name="transform">The transform from <paramref name="srcRect"/> to the destination, or <see langword="null"/> for none.</param>
	/// <param name="srcUnit">The unit of the part of the image.</param>
	/// <param name="imageAttr">The color adjustments, or <see langword="null"/> for none.</param>
	/// <returns><paramref name="graphics"/>.</returns>
	/// <seealso cref="Graphics.DrawImage(Image, Effect, RectangleF, Matrix, GraphicsUnit, ImageAttributes)"/>
	public static Graphics Image(this Graphics graphics, Image image, Effect effect, RectangleF srcRect = default, Matrix? transform = null, GraphicsUnit srcUnit = GraphicsUnit.Pixel, ImageAttributes? imageAttr = null)
	{
		Arguments.ThrowIfNull(graphics);
		graphics.DrawImage(image, effect, srcRect, transform, srcUnit, imageAttr);
		return graphics;
	}
#endif
}
