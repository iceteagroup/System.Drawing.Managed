// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public sealed partial class Graphics
{
	/// <summary>
	/// Draws the outline of a polygon defined by an array of points.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the polygon.</param>
	/// <param name="points">Array of <see cref="PointF" /> points that represent the coordinates of the corners of the polygon</param>
	public void DrawPolygon(Pen pen, PointF[] points)
	{
		Arguments.ThrowIfNull(pen);
		Arguments.ThrowIfNull(points);

		GraphicsPath path = this.RentPath();
		path.AddPolygon(points);
		if (this.recorder is { } recorder && points.Length >= 3)
		{
			recorder.DrawLines(this, pen, points, true);
			return;
		}

		this.DrawPathCore(pen, path);
	}

	/// <summary>
	/// Draws the outline of a polygon defined by an array of points.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the polygon.</param>
	/// <param name="points">Array of <see cref="Point" /> points that represent the coordinates of the corners of the polygon</param>
	public void DrawPolygon(Pen pen, Point[] points)
	{
		Arguments.ThrowIfNull(pen);
		Arguments.ThrowIfNull(points);

		GraphicsPath path = this.RentPath();
		path.AddPolygon(points);
		if (this.recorder is { } recorder && points.Length >= 3)
		{
			recorder.DrawLines(this, pen, Array.ConvertAll(points, p => (PointF)p), true);
			return;
		}

		this.DrawPathCore(pen, path);
	}
}
