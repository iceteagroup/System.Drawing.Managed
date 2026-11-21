// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public partial class Graphics
{
	/// <summary>
	/// Fills the interior of a closed curve defined by an array of points.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="points">Array of <see cref="PointF"/> structures that define the spline.</param>
	public void FillClosedCurve(Brush brush, PointF[] points)
		=> this.FillClosedCurve(brush, points, .5F);

	/// <summary>
	/// Fills the interior of a closed curve defined by an array of points.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="points">Array of <see cref="PointF"/> structures that define the spline.</param>
	/// <param name="tension">Value greater than or equal to 0.0F that specifies the tension of the curve.</param>
	public void FillClosedCurve(Brush brush, PointF[] points, float tension)
		=> this.FillClosedCurve(brush, points, FillMode.Alternate, tension);

	/// <summary>
	/// Fills the interior of a closed curve defined by an array of points.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="points">Array of <see cref="PointF"/> structures that define the spline.</param>
	/// <param name="fillMode">Member of the <see cref="FillMode"/> enumeration that determines how the curve is filled.</param>
	public void FillClosedCurve(Brush brush, PointF[] points, FillMode fillMode)
		=> this.FillClosedCurve(brush, points, fillMode, .5F);

	/// <summary>
	/// Fills the interior of a closed curve defined by an array of points.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="points">Array of <see cref="PointF"/> structures that define the spline.</param>
	/// <param name="fillMode">Member of the <see cref="FillMode"/> enumeration that determines how the curve is filled.</param>
	/// <param name="tension">Value greater than or equal to 0.0F that specifies the tension of the curve.</param>
	public void FillClosedCurve(Brush brush, PointF[] points, FillMode fillMode, float tension)
	{
		Arguments.ThrowIfNull(brush);
		Arguments.ThrowIfNull(points);

		GraphicsPath path = this.RentPath();
		path.FillMode = fillMode;
		path.AddClosedCurve(points, tension);
		if (this.recorder is { } recorder && IsRecordableCurve(points.Length, 0, points.Length, tension))
		{
			recorder.ClosedCurve(this, brush, null, ToPointF(points), tension, fillMode == FillMode.Winding, path);
			return;
		}

		this.FillPathCore(brush, path);
	}

	/// <summary>
	/// Fills the interior of a closed curve defined by an array of points.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="points">Array of <see cref="Point"/> structures that define the spline.</param>
	public void FillClosedCurve(Brush brush, Point[] points)
		=> this.FillClosedCurve(brush, points, .5F);

	/// <summary>
	/// Fills the interior of a closed curve defined by an array of points.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="points">Array of <see cref="Point"/> structures that define the spline.</param>
	/// <param name="tension">Value greater than or equal to 0.0F that specifies the tension of the curve.</param>
	public void FillClosedCurve(Brush brush, Point[] points, float tension)
		=> this.FillClosedCurve(brush, points, FillMode.Alternate, tension);

	/// <summary>
	/// Fills the interior of a closed curve defined by an array of points.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="points">Array of <see cref="Point"/> structures that define the spline.</param>
	/// <param name="fillMode">Member of the <see cref="FillMode"/> enumeration that determines how the curve is filled.</param>
	public void FillClosedCurve(Brush brush, Point[] points, FillMode fillMode)
		=> this.FillClosedCurve(brush, points, fillMode, .5F);

	/// <summary>
	/// Fills the interior of a closed curve defined by an array of points.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="points">Array of <see cref="Point"/> structures that define the spline.</param>
	/// <param name="fillMode">Member of the <see cref="FillMode"/> enumeration that determines how the curve is filled.</param>
	/// <param name="tension">Value greater than or equal to 0.0F that specifies the tension of the curve.</param>
	public void FillClosedCurve(Brush brush, Point[] points, FillMode fillMode, float tension)
	{
		Arguments.ThrowIfNull(brush);
		Arguments.ThrowIfNull(points);

		GraphicsPath path = this.RentPath();
		path.FillMode = fillMode;
		path.AddClosedCurve(points, tension);
		if (this.recorder is { } recorder && IsRecordableCurve(points.Length, 0, points.Length, tension))
		{
			recorder.ClosedCurve(this, brush, null, ToPointF(points), tension, fillMode == FillMode.Winding, path);
			return;
		}

		this.FillPathCore(brush, path);
	}
}
