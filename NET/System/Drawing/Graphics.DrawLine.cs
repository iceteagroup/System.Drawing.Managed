// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public partial class Graphics
{
	/// <summary>
	/// Draws a line connecting the two points specified by the coordinate pairs.
	/// </summary>
	/// <exception cref="ArgumentNullException"><paramref name="pen" /> is <see langword="null" />.</exception>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the line.</param>
	/// <param name="x1">The x-coordinate of the first point.</param>
	/// <param name="y1">The y-coordinate of the first point.</param>
	/// <param name="x2">The x-coordinate of the second point.</param>
	/// <param name="y2">The y-coordinate of the second point.</param>
	public void DrawLine(Pen pen, int x1, int y1, int x2, int y2)
		=> this.DrawLine(pen, (float)x1, (float)y1, (float)x2, (float)y2);

	/// <summary>
	/// Draws a line connecting the two points specified by the coordinate pairs.
	/// </summary>
	/// <exception cref="ArgumentNullException"><paramref name="pen" /> is <see langword="null" />.</exception>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the line.</param>
	/// <param name="x1">The x-coordinate of the first point.</param>
	/// <param name="y1">The y-coordinate of the first point.</param>
	/// <param name="x2">The x-coordinate of the second point.</param>
	/// <param name="y2">The y-coordinate of the second point.</param>
	public void DrawLine(Pen pen, float x1, float y1, float x2, float y2)
	{
		Arguments.ThrowIfNull(pen);
		if (this.CanCalculateShapes && this.TryStrokeLine(pen, new PointF(x1, y1), new PointF(x2, y2)))
		{
			return;
		}

		GraphicsPath path = this.RentPath();
		path.AddLine(x1, y1, x2, y2);
		if (this.recorder is { } recorder)
		{
			recorder.DrawLines(this, pen, [new PointF(x1, y1), new PointF(x2, y2)], false);
			return;
		}

		this.DrawPathCore(pen, path);
	}

	/// <summary>
	/// Draws a line connecting two <see cref="PointF" /> structures.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the line.</param>
	/// <param name="pt1"><see cref="Point" /> structure that represents the first point to connect.</param>
	/// <param name="pt2"><see cref="Point" /> structure that represents the second point to connect.</param>
	public void DrawLine(Pen pen, Point pt1, Point pt2)
		=> this.DrawLine(pen, pt1.X, pt1.Y, pt2.X, pt2.Y);

	/// <summary>
	/// Draws a line connecting two <see cref="PointF" /> structures.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the line.</param>
	/// <param name="pt1"><see cref="PointF" /> structure that represents the first point to connect.</param>
	/// <param name="pt2"><see cref="PointF" /> structure that represents the second point to connect.</param>
	public void DrawLine(Pen pen, PointF pt1, PointF pt2)
		=> this.DrawLine(pen, pt1.X, pt1.Y, pt2.X, pt2.Y);

	/// <summary>
	/// Draws a series of line segments that connect an array of points.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the line.</param>
	/// <param name="points">Array of <see cref="Point"/> structures that represent the points to connect.</param>
	public void DrawLines(Pen pen, Point[] points)
	{
		Arguments.ThrowIfNull(pen);
		Arguments.ThrowIfNull(points);

		GraphicsPath path = this.RentPath();
		path.AddLines(points);
		if (this.recorder is { } recorder && points.Length >= 2)
		{
			recorder.DrawLines(this, pen, Array.ConvertAll(points, p => (PointF)p), false);
			return;
		}

		this.DrawPathCore(pen, path);
	}

	/// <summary>
	/// Draws a series of line segments that connect an array of points.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the line.</param>
	/// <param name="points">Array of <see cref="PointF"/> structures that represent the points to connect.</param>
	public void DrawLines(Pen pen, PointF[] points)
	{
		Arguments.ThrowIfNull(pen);
		Arguments.ThrowIfNull(points);

		GraphicsPath path = this.RentPath();
		path.AddLines(points);
		if (this.recorder is { } recorder && points.Length >= 2)
		{
			recorder.DrawLines(this, pen, points, false);
			return;
		}

		this.DrawPathCore(pen, path);
	}
}
