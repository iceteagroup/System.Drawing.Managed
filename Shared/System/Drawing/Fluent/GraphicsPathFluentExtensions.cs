// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing.Fluent;

/// <summary>
/// Fluent paths: the methods of <see cref="GraphicsPath"/> as extension methods that return the path, so that calls can be
/// chained. This is an extension of System.Drawing.Managed.
/// </summary>
/// <remarks>The shapes have the names of <see cref="GraphicsFluentExtensions"/>.</remarks>
public static class GraphicsPathFluentExtensions
{
	/// <summary>Adds a rectangle.</summary>
	/// <param name="path">The path.</param>
	/// <param name="rect">The rectangle.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddRectangle(Rectangle)"/>
	public static GraphicsPath Rectangle(this GraphicsPath path, Rectangle rect)
	{
		Arguments.ThrowIfNull(path);
		path.AddRectangle(rect);
		return path;
	}

	/// <summary>Adds a rectangle.</summary>
	/// <param name="path">The path.</param>
	/// <param name="rect">The rectangle.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddRectangle(RectangleF)"/>
	public static GraphicsPath Rectangle(this GraphicsPath path, RectangleF rect)
	{
		Arguments.ThrowIfNull(path);
		path.AddRectangle(rect);
		return path;
	}

	/// <summary>Adds rectangles.</summary>
	/// <param name="path">The path.</param>
	/// <param name="rects">The rectangles.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddRectangles(RectangleF[])"/>
	public static GraphicsPath Rectangles(this GraphicsPath path, RectangleF[] rects)
	{
		Arguments.ThrowIfNull(path);
		path.AddRectangles(rects);
		return path;
	}

	/// <summary>Adds rectangles.</summary>
	/// <param name="path">The path.</param>
	/// <param name="rects">The rectangles.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddRectangles(Rectangle[])"/>
	public static GraphicsPath Rectangles(this GraphicsPath path, Rectangle[] rects)
	{
		Arguments.ThrowIfNull(path);
		path.AddRectangles(rects);
		return path;
	}

	/// <summary>Adds rectangles.</summary>
	/// <param name="path">The path.</param>
	/// <param name="rects">The rectangles.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddRectangles(ReadOnlySpan{Rectangle})"/>
	public static GraphicsPath Rectangles(this GraphicsPath path, params ReadOnlySpan<Rectangle> rects)
	{
		Arguments.ThrowIfNull(path);
		path.AddRectangles(rects);
		return path;
	}

	/// <summary>Adds rectangles.</summary>
	/// <param name="path">The path.</param>
	/// <param name="rects">The rectangles.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddRectangles(ReadOnlySpan{RectangleF})"/>
	public static GraphicsPath Rectangles(this GraphicsPath path, params ReadOnlySpan<RectangleF> rects)
	{
		Arguments.ThrowIfNull(path);
		path.AddRectangles(rects);
		return path;
	}

	/// <summary>Adds a rectangle with rounded corners.</summary>
	/// <param name="path">The path.</param>
	/// <param name="rect">The rectangle.</param>
	/// <param name="radius">The width and height of the ellipse of the corners.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddRoundedRectangle(Rectangle, Size)"/>
	public static GraphicsPath RoundedRectangle(this GraphicsPath path, Rectangle rect, Size radius)
	{
		Arguments.ThrowIfNull(path);
		path.AddRoundedRectangle(rect, radius);
		return path;
	}

	/// <summary>Adds a rectangle with rounded corners.</summary>
	/// <param name="path">The path.</param>
	/// <param name="rect">The rectangle.</param>
	/// <param name="radius">The width and height of the ellipse of the corners.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddRoundedRectangle(RectangleF, SizeF)"/>
	public static GraphicsPath RoundedRectangle(this GraphicsPath path, RectangleF rect, SizeF radius)
	{
		Arguments.ThrowIfNull(path);
		path.AddRoundedRectangle(rect, radius);
		return path;
	}

	/// <summary>Adds an ellipse.</summary>
	/// <param name="path">The path.</param>
	/// <param name="rect">The rectangle.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddEllipse(Rectangle)"/>
	public static GraphicsPath Ellipse(this GraphicsPath path, Rectangle rect)
	{
		Arguments.ThrowIfNull(path);
		path.AddEllipse(rect);
		return path;
	}

	/// <summary>Adds an ellipse.</summary>
	/// <param name="path">The path.</param>
	/// <param name="rect">The rectangle.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddEllipse(RectangleF)"/>
	public static GraphicsPath Ellipse(this GraphicsPath path, RectangleF rect)
	{
		Arguments.ThrowIfNull(path);
		path.AddEllipse(rect);
		return path;
	}

	/// <summary>Adds an ellipse.</summary>
	/// <param name="path">The path.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddEllipse(float, float, float, float)"/>
	public static GraphicsPath Ellipse(this GraphicsPath path, float x, float y, float width, float height)
	{
		Arguments.ThrowIfNull(path);
		path.AddEllipse(x, y, width, height);
		return path;
	}

	/// <summary>Adds an ellipse.</summary>
	/// <param name="path">The path.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddEllipse(int, int, int, int)"/>
	public static GraphicsPath Ellipse(this GraphicsPath path, int x, int y, int width, int height)
	{
		Arguments.ThrowIfNull(path);
		path.AddEllipse(x, y, width, height);
		return path;
	}

	/// <summary>Adds a pie slice.</summary>
	/// <param name="path">The path.</param>
	/// <param name="rect">The rectangle.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddPie(Rectangle, float, float)"/>
	public static GraphicsPath Pie(this GraphicsPath path, Rectangle rect, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(path);
		path.AddPie(rect, startAngle, sweepAngle);
		return path;
	}

	/// <summary>Adds a pie slice.</summary>
	/// <param name="path">The path.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddPie(float, float, float, float, float, float)"/>
	public static GraphicsPath Pie(this GraphicsPath path, float x, float y, float width, float height, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(path);
		path.AddPie(x, y, width, height, startAngle, sweepAngle);
		return path;
	}

	/// <summary>Adds a pie slice.</summary>
	/// <param name="path">The path.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddPie(int, int, int, int, float, float)"/>
	public static GraphicsPath Pie(this GraphicsPath path, int x, int y, int width, int height, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(path);
		path.AddPie(x, y, width, height, startAngle, sweepAngle);
		return path;
	}

	/// <summary>Adds a polygon.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddPolygon(PointF[])"/>
	public static GraphicsPath Polygon(this GraphicsPath path, PointF[] points)
	{
		Arguments.ThrowIfNull(path);
		path.AddPolygon(points);
		return path;
	}

	/// <summary>Adds a polygon.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddPolygon(Point[])"/>
	public static GraphicsPath Polygon(this GraphicsPath path, Point[] points)
	{
		Arguments.ThrowIfNull(path);
		path.AddPolygon(points);
		return path;
	}

	/// <summary>Adds a polygon.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddPolygon(ReadOnlySpan{Point})"/>
	public static GraphicsPath Polygon(this GraphicsPath path, params ReadOnlySpan<Point> points)
	{
		Arguments.ThrowIfNull(path);
		path.AddPolygon(points);
		return path;
	}

	/// <summary>Adds a polygon.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddPolygon(ReadOnlySpan{PointF})"/>
	public static GraphicsPath Polygon(this GraphicsPath path, params ReadOnlySpan<PointF> points)
	{
		Arguments.ThrowIfNull(path);
		path.AddPolygon(points);
		return path;
	}

	/// <summary>Adds a closed curve through points.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddClosedCurve(PointF[], float)"/>
	public static GraphicsPath ClosedCurve(this GraphicsPath path, PointF[] points, float tension)
	{
		Arguments.ThrowIfNull(path);
		path.AddClosedCurve(points, tension);
		return path;
	}

	/// <summary>Adds a closed curve through points.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddClosedCurve(Point[], float)"/>
	public static GraphicsPath ClosedCurve(this GraphicsPath path, Point[] points, float tension)
	{
		Arguments.ThrowIfNull(path);
		path.AddClosedCurve(points, tension);
		return path;
	}

	/// <summary>Adds a closed curve through points.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddClosedCurve(ReadOnlySpan{Point}, float)"/>
	public static GraphicsPath ClosedCurve(this GraphicsPath path, ReadOnlySpan<Point> points, float tension)
	{
		Arguments.ThrowIfNull(path);
		path.AddClosedCurve(points, tension);
		return path;
	}

	/// <summary>Adds a closed curve through points.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddClosedCurve(ReadOnlySpan{PointF}, float)"/>
	public static GraphicsPath ClosedCurve(this GraphicsPath path, ReadOnlySpan<PointF> points, float tension)
	{
		Arguments.ThrowIfNull(path);
		path.AddClosedCurve(points, tension);
		return path;
	}

	/// <summary>Adds a closed curve through points.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddClosedCurve(PointF[])"/>
	public static GraphicsPath ClosedCurve(this GraphicsPath path, params PointF[] points)
	{
		Arguments.ThrowIfNull(path);
		path.AddClosedCurve(points);
		return path;
	}

	/// <summary>Adds a closed curve through points.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddClosedCurve(Point[])"/>
	public static GraphicsPath ClosedCurve(this GraphicsPath path, params Point[] points)
	{
		Arguments.ThrowIfNull(path);
		path.AddClosedCurve(points);
		return path;
	}

	/// <summary>Adds a closed curve through points.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddClosedCurve(ReadOnlySpan{Point})"/>
	public static GraphicsPath ClosedCurve(this GraphicsPath path, params ReadOnlySpan<Point> points)
	{
		Arguments.ThrowIfNull(path);
		path.AddClosedCurve(points);
		return path;
	}

	/// <summary>Adds a closed curve through points.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddClosedCurve(ReadOnlySpan{PointF})"/>
	public static GraphicsPath ClosedCurve(this GraphicsPath path, params ReadOnlySpan<PointF> points)
	{
		Arguments.ThrowIfNull(path);
		path.AddClosedCurve(points);
		return path;
	}

	/// <summary>Adds a line.</summary>
	/// <param name="path">The path.</param>
	/// <param name="pt1">The first point.</param>
	/// <param name="pt2">The second point.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddLine(Point, Point)"/>
	public static GraphicsPath Line(this GraphicsPath path, Point pt1, Point pt2)
	{
		Arguments.ThrowIfNull(path);
		path.AddLine(pt1, pt2);
		return path;
	}

	/// <summary>Adds a line.</summary>
	/// <param name="path">The path.</param>
	/// <param name="pt1">The first point.</param>
	/// <param name="pt2">The second point.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddLine(PointF, PointF)"/>
	public static GraphicsPath Line(this GraphicsPath path, PointF pt1, PointF pt2)
	{
		Arguments.ThrowIfNull(path);
		path.AddLine(pt1, pt2);
		return path;
	}

	/// <summary>Adds a line.</summary>
	/// <param name="path">The path.</param>
	/// <param name="x1">The x-coordinate of the first point.</param>
	/// <param name="y1">The y-coordinate of the first point.</param>
	/// <param name="x2">The x-coordinate of the second point.</param>
	/// <param name="y2">The y-coordinate of the second point.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddLine(float, float, float, float)"/>
	public static GraphicsPath Line(this GraphicsPath path, float x1, float y1, float x2, float y2)
	{
		Arguments.ThrowIfNull(path);
		path.AddLine(x1, y1, x2, y2);
		return path;
	}

	/// <summary>Adds a line.</summary>
	/// <param name="path">The path.</param>
	/// <param name="x1">The x-coordinate of the first point.</param>
	/// <param name="y1">The y-coordinate of the first point.</param>
	/// <param name="x2">The x-coordinate of the second point.</param>
	/// <param name="y2">The y-coordinate of the second point.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddLine(int, int, int, int)"/>
	public static GraphicsPath Line(this GraphicsPath path, int x1, int y1, int x2, int y2)
	{
		Arguments.ThrowIfNull(path);
		path.AddLine(x1, y1, x2, y2);
		return path;
	}

	/// <summary>Adds connected lines.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddLines(PointF[])"/>
	public static GraphicsPath Lines(this GraphicsPath path, PointF[] points)
	{
		Arguments.ThrowIfNull(path);
		path.AddLines(points);
		return path;
	}

	/// <summary>Adds connected lines.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddLines(Point[])"/>
	public static GraphicsPath Lines(this GraphicsPath path, Point[] points)
	{
		Arguments.ThrowIfNull(path);
		path.AddLines(points);
		return path;
	}

	/// <summary>Adds connected lines.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddLines(ReadOnlySpan{Point})"/>
	public static GraphicsPath Lines(this GraphicsPath path, params ReadOnlySpan<Point> points)
	{
		Arguments.ThrowIfNull(path);
		path.AddLines(points);
		return path;
	}

	/// <summary>Adds connected lines.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddLines(ReadOnlySpan{PointF})"/>
	public static GraphicsPath Lines(this GraphicsPath path, params ReadOnlySpan<PointF> points)
	{
		Arguments.ThrowIfNull(path);
		path.AddLines(points);
		return path;
	}

	/// <summary>Adds an arc of an ellipse.</summary>
	/// <param name="path">The path.</param>
	/// <param name="rect">The rectangle.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddArc(Rectangle, float, float)"/>
	public static GraphicsPath Arc(this GraphicsPath path, Rectangle rect, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(path);
		path.AddArc(rect, startAngle, sweepAngle);
		return path;
	}

	/// <summary>Adds an arc of an ellipse.</summary>
	/// <param name="path">The path.</param>
	/// <param name="rect">The rectangle.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddArc(RectangleF, float, float)"/>
	public static GraphicsPath Arc(this GraphicsPath path, RectangleF rect, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(path);
		path.AddArc(rect, startAngle, sweepAngle);
		return path;
	}

	/// <summary>Adds an arc of an ellipse.</summary>
	/// <param name="path">The path.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddArc(float, float, float, float, float, float)"/>
	public static GraphicsPath Arc(this GraphicsPath path, float x, float y, float width, float height, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(path);
		path.AddArc(x, y, width, height, startAngle, sweepAngle);
		return path;
	}

	/// <summary>Adds an arc of an ellipse.</summary>
	/// <param name="path">The path.</param>
	/// <param name="x">The x-coordinate of the upper-left corner.</param>
	/// <param name="y">The y-coordinate of the upper-left corner.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="startAngle">The angle of the start, in degrees clockwise from the x-axis.</param>
	/// <param name="sweepAngle">The angle between the start and the end, in degrees clockwise.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddArc(int, int, int, int, float, float)"/>
	public static GraphicsPath Arc(this GraphicsPath path, int x, int y, int width, int height, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(path);
		path.AddArc(x, y, width, height, startAngle, sweepAngle);
		return path;
	}

	/// <summary>Adds a Bézier curve.</summary>
	/// <param name="path">The path.</param>
	/// <param name="pt1">The first point.</param>
	/// <param name="pt2">The second point.</param>
	/// <param name="pt3">The third point.</param>
	/// <param name="pt4">The fourth point.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddBezier(Point, Point, Point, Point)"/>
	public static GraphicsPath Bezier(this GraphicsPath path, Point pt1, Point pt2, Point pt3, Point pt4)
	{
		Arguments.ThrowIfNull(path);
		path.AddBezier(pt1, pt2, pt3, pt4);
		return path;
	}

	/// <summary>Adds a Bézier curve.</summary>
	/// <param name="path">The path.</param>
	/// <param name="pt1">The first point.</param>
	/// <param name="pt2">The second point.</param>
	/// <param name="pt3">The third point.</param>
	/// <param name="pt4">The fourth point.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddBezier(PointF, PointF, PointF, PointF)"/>
	public static GraphicsPath Bezier(this GraphicsPath path, PointF pt1, PointF pt2, PointF pt3, PointF pt4)
	{
		Arguments.ThrowIfNull(path);
		path.AddBezier(pt1, pt2, pt3, pt4);
		return path;
	}

	/// <summary>Adds a Bézier curve.</summary>
	/// <param name="path">The path.</param>
	/// <param name="x1">The x-coordinate of the first point.</param>
	/// <param name="y1">The y-coordinate of the first point.</param>
	/// <param name="x2">The x-coordinate of the second point.</param>
	/// <param name="y2">The y-coordinate of the second point.</param>
	/// <param name="x3">The x-coordinate of the third point.</param>
	/// <param name="y3">The y-coordinate of the third point.</param>
	/// <param name="x4">The x-coordinate of the fourth point.</param>
	/// <param name="y4">The y-coordinate of the fourth point.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddBezier(float, float, float, float, float, float, float, float)"/>
	public static GraphicsPath Bezier(this GraphicsPath path, float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4)
	{
		Arguments.ThrowIfNull(path);
		path.AddBezier(x1, y1, x2, y2, x3, y3, x4, y4);
		return path;
	}

	/// <summary>Adds a Bézier curve.</summary>
	/// <param name="path">The path.</param>
	/// <param name="x1">The x-coordinate of the first point.</param>
	/// <param name="y1">The y-coordinate of the first point.</param>
	/// <param name="x2">The x-coordinate of the second point.</param>
	/// <param name="y2">The y-coordinate of the second point.</param>
	/// <param name="x3">The x-coordinate of the third point.</param>
	/// <param name="y3">The y-coordinate of the third point.</param>
	/// <param name="x4">The x-coordinate of the fourth point.</param>
	/// <param name="y4">The y-coordinate of the fourth point.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddBezier(int, int, int, int, int, int, int, int)"/>
	public static GraphicsPath Bezier(this GraphicsPath path, int x1, int y1, int x2, int y2, int x3, int y3, int x4, int y4)
	{
		Arguments.ThrowIfNull(path);
		path.AddBezier(x1, y1, x2, y2, x3, y3, x4, y4);
		return path;
	}

	/// <summary>Adds connected Bézier curves.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddBeziers(PointF[])"/>
	public static GraphicsPath Beziers(this GraphicsPath path, params PointF[] points)
	{
		Arguments.ThrowIfNull(path);
		path.AddBeziers(points);
		return path;
	}

	/// <summary>Adds connected Bézier curves.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddBeziers(Point[])"/>
	public static GraphicsPath Beziers(this GraphicsPath path, params Point[] points)
	{
		Arguments.ThrowIfNull(path);
		path.AddBeziers(points);
		return path;
	}

	/// <summary>Adds connected Bézier curves.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddBeziers(ReadOnlySpan{Point})"/>
	public static GraphicsPath Beziers(this GraphicsPath path, params ReadOnlySpan<Point> points)
	{
		Arguments.ThrowIfNull(path);
		path.AddBeziers(points);
		return path;
	}

	/// <summary>Adds connected Bézier curves.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddBeziers(ReadOnlySpan{PointF})"/>
	public static GraphicsPath Beziers(this GraphicsPath path, params ReadOnlySpan<PointF> points)
	{
		Arguments.ThrowIfNull(path);
		path.AddBeziers(points);
		return path;
	}

	/// <summary>Adds a curve through points.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddCurve(PointF[])"/>
	public static GraphicsPath Curve(this GraphicsPath path, PointF[] points)
	{
		Arguments.ThrowIfNull(path);
		path.AddCurve(points);
		return path;
	}

	/// <summary>Adds a curve through points.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddCurve(PointF[], float)"/>
	public static GraphicsPath Curve(this GraphicsPath path, PointF[] points, float tension)
	{
		Arguments.ThrowIfNull(path);
		path.AddCurve(points, tension);
		return path;
	}

	/// <summary>Adds a curve through points.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <param name="offset">The index of the first point of the curve.</param>
	/// <param name="numberOfSegments">The number of segments of the curve.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddCurve(PointF[], int, int, float)"/>
	public static GraphicsPath Curve(this GraphicsPath path, PointF[] points, int offset, int numberOfSegments, float tension)
	{
		Arguments.ThrowIfNull(path);
		path.AddCurve(points, offset, numberOfSegments, tension);
		return path;
	}

	/// <summary>Adds a curve through points.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddCurve(Point[])"/>
	public static GraphicsPath Curve(this GraphicsPath path, Point[] points)
	{
		Arguments.ThrowIfNull(path);
		path.AddCurve(points);
		return path;
	}

	/// <summary>Adds a curve through points.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddCurve(Point[], float)"/>
	public static GraphicsPath Curve(this GraphicsPath path, Point[] points, float tension)
	{
		Arguments.ThrowIfNull(path);
		path.AddCurve(points, tension);
		return path;
	}

	/// <summary>Adds a curve through points.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <param name="offset">The index of the first point of the curve.</param>
	/// <param name="numberOfSegments">The number of segments of the curve.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddCurve(Point[], int, int, float)"/>
	public static GraphicsPath Curve(this GraphicsPath path, Point[] points, int offset, int numberOfSegments, float tension)
	{
		Arguments.ThrowIfNull(path);
		path.AddCurve(points, offset, numberOfSegments, tension);
		return path;
	}

	/// <summary>Adds a curve through points.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddCurve(ReadOnlySpan{Point})"/>
	public static GraphicsPath Curve(this GraphicsPath path, ReadOnlySpan<Point> points)
	{
		Arguments.ThrowIfNull(path);
		path.AddCurve(points);
		return path;
	}

	/// <summary>Adds a curve through points.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddCurve(ReadOnlySpan{Point}, float)"/>
	public static GraphicsPath Curve(this GraphicsPath path, ReadOnlySpan<Point> points, float tension)
	{
		Arguments.ThrowIfNull(path);
		path.AddCurve(points, tension);
		return path;
	}

	/// <summary>Adds a curve through points.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve: 0 for straight lines.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddCurve(ReadOnlySpan{PointF}, float)"/>
	public static GraphicsPath Curve(this GraphicsPath path, ReadOnlySpan<PointF> points, float tension)
	{
		Arguments.ThrowIfNull(path);
		path.AddCurve(points, tension);
		return path;
	}

	/// <summary>Adds a curve through points.</summary>
	/// <param name="path">The path.</param>
	/// <param name="points">The points.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddCurve(ReadOnlySpan{PointF})"/>
	public static GraphicsPath Curve(this GraphicsPath path, params ReadOnlySpan<PointF> points)
	{
		Arguments.ThrowIfNull(path);
		path.AddCurve(points);
		return path;
	}

	/// <summary>Adds the outlines of a text.</summary>
	/// <param name="path">The path.</param>
	/// <param name="s">The text.</param>
	/// <param name="family">The font family.</param>
	/// <param name="style">The style of the font (<see cref="FontStyle"/>).</param>
	/// <param name="emSize">The size of the em square.</param>
	/// <param name="origin">The upper-left corner.</param>
	/// <param name="format">The format, or <see langword="null"/> for the default one.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddString(string, FontFamily, int, float, Point, StringFormat)"/>
	public static GraphicsPath Text(this GraphicsPath path, string s, FontFamily family, int style, float emSize, Point origin, StringFormat? format)
	{
		Arguments.ThrowIfNull(path);
		path.AddString(s, family, style, emSize, origin, format);
		return path;
	}

	/// <summary>Adds the outlines of a text.</summary>
	/// <param name="path">The path.</param>
	/// <param name="s">The text.</param>
	/// <param name="family">The font family.</param>
	/// <param name="style">The style of the font (<see cref="FontStyle"/>).</param>
	/// <param name="emSize">The size of the em square.</param>
	/// <param name="origin">The upper-left corner.</param>
	/// <param name="format">The format, or <see langword="null"/> for the default one.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddString(string, FontFamily, int, float, PointF, StringFormat)"/>
	public static GraphicsPath Text(this GraphicsPath path, string s, FontFamily family, int style, float emSize, PointF origin, StringFormat? format)
	{
		Arguments.ThrowIfNull(path);
		path.AddString(s, family, style, emSize, origin, format);
		return path;
	}

	/// <summary>Adds the outlines of a text.</summary>
	/// <param name="path">The path.</param>
	/// <param name="s">The text.</param>
	/// <param name="family">The font family.</param>
	/// <param name="style">The style of the font (<see cref="FontStyle"/>).</param>
	/// <param name="emSize">The size of the em square.</param>
	/// <param name="layoutRect">The rectangle of the text.</param>
	/// <param name="format">The format, or <see langword="null"/> for the default one.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddString(string, FontFamily, int, float, Rectangle, StringFormat)"/>
	public static GraphicsPath Text(this GraphicsPath path, string s, FontFamily family, int style, float emSize, Rectangle layoutRect, StringFormat? format)
	{
		Arguments.ThrowIfNull(path);
		path.AddString(s, family, style, emSize, layoutRect, format);
		return path;
	}

	/// <summary>Adds the outlines of a text.</summary>
	/// <param name="path">The path.</param>
	/// <param name="s">The text.</param>
	/// <param name="family">The font family.</param>
	/// <param name="style">The style of the font (<see cref="FontStyle"/>).</param>
	/// <param name="emSize">The size of the em square.</param>
	/// <param name="layoutRect">The rectangle of the text.</param>
	/// <param name="format">The format, or <see langword="null"/> for the default one.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddString(string, FontFamily, int, float, RectangleF, StringFormat)"/>
	public static GraphicsPath Text(this GraphicsPath path, string s, FontFamily family, int style, float emSize, RectangleF layoutRect, StringFormat? format)
	{
		Arguments.ThrowIfNull(path);
		path.AddString(s, family, style, emSize, layoutRect, format);
		return path;
	}

	/// <summary>Adds another path.</summary>
	/// <param name="path">The path.</param>
	/// <param name="addingPath">The path to add.</param>
	/// <param name="connect">Whether the first figure added continues the last figure of this path.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.AddPath(GraphicsPath, bool)"/>
	public static GraphicsPath Append(this GraphicsPath path, GraphicsPath addingPath, bool connect)
	{
		Arguments.ThrowIfNull(path);
		path.AddPath(addingPath, connect);
		return path;
	}

	/// <summary>Starts a new figure without closing the current one.</summary>
	/// <param name="path">The path.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.StartFigure()"/>
	public static GraphicsPath Start(this GraphicsPath path)
	{
		Arguments.ThrowIfNull(path);
		path.StartFigure();
		return path;
	}

	/// <summary>Closes the current figure and starts a new one.</summary>
	/// <param name="path">The path.</param>
	/// <returns><paramref name="path"/>.</returns>
	/// <seealso cref="GraphicsPath.CloseFigure()"/>
	public static GraphicsPath Close(this GraphicsPath path)
	{
		Arguments.ThrowIfNull(path);
		path.CloseFigure();
		return path;
	}

	/// <summary>Sets <see cref="GraphicsPath.FillMode"/>.</summary>
	/// <param name="path">The path.</param>
	/// <param name="value">The value.</param>
	/// <returns><paramref name="path"/>.</returns>
	public static GraphicsPath FillMode(this GraphicsPath path, FillMode value)
	{
		Arguments.ThrowIfNull(path);
		path.FillMode = value;
		return path;
	}
}
