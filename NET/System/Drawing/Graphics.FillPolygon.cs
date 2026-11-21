// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public partial class Graphics
{
	/// <summary>
	/// Fills the interior of a polygon defined by an array of points.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="points">Array of <see cref="PointF" /> points that represent the coordinates of the corners of the polygon</param>
	public void FillPolygon(Brush brush, PointF[] points)
	{
		Arguments.ThrowIfNull(brush);
		Arguments.ThrowIfNull(points);

		GraphicsPath path = this.RentPath();
		path.AddPolygon(points);
		if (this.recorder is { } recorder && points.Length >= 3)
		{
			recorder.FillPolygon(this, brush, points, false);
			return;
		}

		this.FillPathCore(brush, path);
	}

	/// <summary>
	/// Fills the interior of a polygon defined by an array of points.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="points">Array of <see cref="PointF" /> points that represent the coordinates of the corners of the polygon</param>
	public void FillPolygon(Brush brush, Point[] points)
	{
		Arguments.ThrowIfNull(brush);
		Arguments.ThrowIfNull(points);

		GraphicsPath path = this.RentPath();
		path.AddPolygon(points);
		if (this.recorder is { } recorder && points.Length >= 3)
		{
			recorder.FillPolygon(this, brush, Array.ConvertAll(points, p => (PointF)p), false);
			return;
		}

		this.FillPathCore(brush, path);
	}

	/// <summary>
	/// Fills the interior of a polygon defined by an array of points using the specified fill mode.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="points">Array of <see cref="PointF"/> structures that represent the vertices of the polygon to fill.</param>
	/// <param name="fillMode">Member of the <see cref="FillMode"/> enumeration that determines the style of the fill.</param>
	public void FillPolygon(Brush brush, PointF[] points, FillMode fillMode)
	{
		Arguments.ThrowIfNull(brush);
		Arguments.ThrowIfNull(points);

		GraphicsPath path = this.RentPath();
		path.FillMode = fillMode;
		path.AddPolygon(points);
		if (this.recorder is { } recorder && points.Length >= 3)
		{
			recorder.FillPolygon(this, brush, points, fillMode == FillMode.Winding);
			return;
		}

		this.FillPathCore(brush, path);
	}

	/// <summary>
	/// Fills the interior of a polygon defined by an array of points using the specified fill mode.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="points">Array of <see cref="Point"/> structures that represent the vertices of the polygon to fill.</param>
	/// <param name="fillMode">Member of the <see cref="FillMode"/> enumeration that determines the style of the fill.</param>
	public void FillPolygon(Brush brush, Point[] points, FillMode fillMode)
	{
		Arguments.ThrowIfNull(brush);
		Arguments.ThrowIfNull(points);

		GraphicsPath path = this.RentPath();
		path.FillMode = fillMode;
		path.AddPolygon(points);
		if (this.recorder is { } recorder && points.Length >= 3)
		{
			recorder.FillPolygon(this, brush, Array.ConvertAll(points, p => (PointF)p), fillMode == FillMode.Winding);
			return;
		}

		this.FillPathCore(brush, path);
	}
}
