// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public sealed partial class Graphics
{
	/// <summary>
	/// Draws a Bezier spline defined by four ordered pairs of coordinates that represent points.
	/// </summary>
	/// <exception cref="ArgumentNullException"><paramref name="pen" /> is <see langword="null" />.</exception>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the curve.</param>
	/// <param name="x1">The x-coordinate of the starting point of the curve.</param>
	/// <param name="y1">The y-coordinate of the starting point of the curve.</param>
	/// <param name="x2">The x-coordinate of the first control point of the curve.</param>
	/// <param name="y2">The y-coordinate of the first control point of the curve.</param>
	/// <param name="x3">The x-coordinate of the second control point of the curve.</param>
	/// <param name="y3">The y-coordinate of the second control point of the curve.</param>
	/// <param name="x4">The x-coordinate of the ending point of the curve.</param>
	/// <param name="y4">The y-coordinate of the ending point of the curve.</param>
	public void DrawBezier(Pen pen, float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4)
	{
		Arguments.ThrowIfNull(pen);

		GraphicsPath path = this.RentPath();
		path.AddBezier(x1, y1, x2, y2, x3, y3, x4, y4);
		if (this.recorder is { } recorder)
		{
			recorder.DrawBeziers(this, pen, [new PointF(x1, y1), new PointF(x2, y2), new PointF(x3, y3), new PointF(x4, y4)]);
			return;
		}

		this.DrawPathCore(pen, path);
	}

	/// <summary>
	/// Draws a Bezier spline defined by four <see cref="PointF" /> structures.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the curve.</param>
	/// <param name="pt1"><see cref="PointF" /> structure that represents the starting point of the curve.</param>
	/// <param name="pt2"><see cref="PointF" /> structure that represents the first control point for the curve.</param>
	/// <param name="pt3"><see cref="PointF" /> structure that represents the second control point for the curve.</param>
	/// <param name="pt4"><see cref="PointF" /> structure that represents the ending point of the curve.</param>
	public void DrawBezier(Pen pen, PointF pt1, PointF pt2, PointF pt3, PointF pt4)
		=> this.DrawBezier(pen, pt1.X, pt1.Y, pt2.X, pt2.Y, pt3.X, pt3.Y, pt4.X, pt4.Y);

	/// <summary>
	/// Draws a Bezier spline defined by four <see cref="Point" /> structures.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> structure that determines the color, width, and style of the curve.</param>
	/// <param name="pt1"><see cref="Point" /> structure that represents the starting point of the curve.</param>
	/// <param name="pt2"><see cref="Point" /> structure that represents the first control point for the curve.</param>
	/// <param name="pt3"><see cref="Point" /> structure that represents the second control point for the curve.</param>
	/// <param name="pt4"><see cref="Point" /> structure that represents the ending point of the curve.</param>
	public void DrawBezier(Pen pen, Point pt1, Point pt2, Point pt3, Point pt4)
		=> this.DrawBezier(pen, pt1.X, pt1.Y, pt2.X, pt2.Y, pt3.X, pt3.Y, pt4.X, pt4.Y);

	/// <summary>
	/// Draws a series of cubic Bezier curves from an array of points.
	/// </summary>
	/// <param name="pen">
	/// <see cref="Pen" /> that determines the color, width, and style of the curve.</param>
	/// <param name="points">
	/// Array of <see cref="PointF"/> structures that represent the points that determine the curve.
	/// The number of points in the array should be a multiple of 3 plus 1, such as 4, 7, or 10.
	/// </param>
	public void DrawBeziers(Pen pen, PointF[] points)
	{
		Arguments.ThrowIfNull(pen);
		Arguments.ThrowIfNull(points);

		GraphicsPath path = this.RentPath();
		path.AddBeziers(points);
		if (this.recorder is { } recorder && points.Length >= 4 && (points.Length - 1) % 3 == 0)
		{
			recorder.DrawBeziers(this, pen, points);
			return;
		}

		this.DrawPathCore(pen, path);
	}

	/// <summary>
	/// Draws a series of cubic Bezier curves from an array of points.
	/// </summary>
	/// <param name="pen">
	/// <see cref="Pen" /> that determines the color, width, and style of the curve.</param>
	/// <param name="points">
	/// Array of <see cref="PointF"/> structures that represent the points that determine the curve.
	/// The number of points in the array should be a multiple of 3 plus 1, such as 4, 7, or 10.
	/// </param>
	public void DrawBeziers(Pen pen, Point[] points)
	{
		Arguments.ThrowIfNull(pen);
		Arguments.ThrowIfNull(points);

		GraphicsPath path = this.RentPath();
		path.AddBeziers(points);
		if (this.recorder is { } recorder && points.Length >= 4 && (points.Length - 1) % 3 == 0)
		{
			recorder.DrawBeziers(this, pen, Array.ConvertAll(points, p => (PointF)p));
			return;
		}

		this.DrawPathCore(pen, path);
	}
}
