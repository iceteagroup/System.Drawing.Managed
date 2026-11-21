// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public partial class Graphics
{
	/// <summary>
	/// Returns whether a cardinal spline is recorded with its EMF+ record (whose players draw the segments only from
	/// valid arguments and a tension from 0 to 100); other splines are recorded as their path.
	/// </summary>
	/// <param name="count">The number of points.</param>
	/// <param name="offset">The first point.</param>
	/// <param name="segments">The number of segments (the point count for a closed curve).</param>
	/// <param name="tension">The tension.</param>
	/// <returns><see langword="true"/> for the EMF+ record.</returns>
	internal static bool IsRecordableCurve(int count, int offset, int segments, float tension)
		=> count >= (segments == count ? 3 : 2) && offset >= 0 && segments >= 1 && (segments == count || offset + segments <= count - 1)
			&& tension >= 0F && tension <= 100F;

	/// <summary>Returns floating point points: the same array.</summary>
	/// <param name="points">The floating point points.</param>
	/// <returns>The same array.</returns>
	private static PointF[] ToPointF(PointF[] points) => points;

	/// <summary>Converts integer points to floating point points.</summary>
	/// <param name="points">The integer points.</param>
	/// <returns>A new array.</returns>
	private static PointF[] ToPointF(Point[] points) => Array.ConvertAll(points, p => (PointF)p);

	/// <summary>
	/// Draws a curve defined by an array of points.
	/// </summary>
	/// <param name="pen">
	/// <see cref="Pen" /> that determines the color, width, and style of the curve.
	/// </param>
	/// <param name="points">
	/// An array of <see cref="PointF"/> structures that represents the points that define the curve.
	/// </param>
	public void DrawCurve(Pen pen, PointF[] points)
		=> this.DrawCurve(pen, points, .5F);

	/// <summary>
	/// Draws a curve defined by an array of points.
	/// </summary>
	/// <param name="pen">
	/// <see cref="Pen" /> that determines the color, width, and style of the curve.
	/// </param>
	/// <param name="points">
	/// An array of <see cref="PointF"/> structures that represents the points that define the curve.
	/// </param>
	/// <param name="tension">
	/// A value that specifies the amount that the curve bends between control points.
	/// Values greater than 1 produce unpredictable results.
	/// </param>
	public void DrawCurve(Pen pen, PointF[] points, float tension)
		=> this.DrawCurve(pen, points, 0, points?.Length - 1 ?? 0, tension);

	/// <summary>
	/// Draws a curve defined by an array of points.
	/// </summary>
	/// <param name="pen">
	/// <see cref="Pen" /> that determines the color, width, and style of the curve.
	/// </param>
	/// <param name="points">
	/// An array of <see cref="PointF"/> structures that represents the points that define the curve.
	/// </param>
	/// <param name="offset">
	/// The index of the element in the <paramref name="points"/> array that is used as the first point in the curve.
	/// </param>
	/// <param name="numberOfSegments">
	/// The number of segments used to draw the curve.
	/// A segment can be thought of as a line connecting two points.
	/// </param>
	public void DrawCurve(Pen pen, PointF[] points, int offset, int numberOfSegments)
		=> this.DrawCurve(pen, points, offset, numberOfSegments, .5F);

	/// <summary>
	/// Draws a curve defined by an array of points.
	/// </summary>
	/// <param name="pen">
	/// <see cref="Pen" /> that determines the color, width, and style of the curve.
	/// </param>
	/// <param name="points">
	/// An array of <see cref="PointF"/> structures that represents the points that define the curve.
	/// </param>
	/// <param name="offset">
	/// The index of the element in the <paramref name="points"/> array that is used as the first point in the curve.
	/// </param>
	/// <param name="numberOfSegments">
	/// The number of segments used to draw the curve.
	/// A segment can be thought of as a line connecting two points.
	/// </param>
	/// <param name="tension">
	/// A value that specifies the amount that the curve bends between control points.
	/// Values greater than 1 produce unpredictable results.
	/// </param>
	public void DrawCurve(Pen pen, PointF[] points, int offset, int numberOfSegments, float tension)
	{
		Arguments.ThrowIfNull(pen);
		Arguments.ThrowIfNull(points);

		GraphicsPath path = this.RentPath();
		path.AddCurve(points, offset, numberOfSegments, tension);
		if (this.recorder is { } recorder && IsRecordableCurve(points.Length, offset, numberOfSegments, tension))
		{
			recorder.DrawCurve(this, pen, ToPointF(points), offset, numberOfSegments, tension, path);
			return;
		}

		this.DrawPathCore(pen, path);
	}

	/// <summary>
	/// Draws a curve defined by an array of points.
	/// </summary>
	/// <param name="pen">
	/// <see cref="Pen" /> that determines the color, width, and style of the curve.
	/// </param>
	/// <param name="points">
	/// An array of <see cref="Point"/> structures that represents the points that define the curve.
	/// </param>
	public void DrawCurve(Pen pen, Point[] points)
		=> this.DrawCurve(pen, points, .5F);

	/// <summary>
	/// Draws a curve defined by an array of points.
	/// </summary>
	/// <param name="pen">
	/// <see cref="Pen" /> that determines the color, width, and style of the curve.
	/// </param>
	/// <param name="points">
	/// An array of <see cref="Point"/> structures that represents the points that define the curve.
	/// </param>
	/// <param name="tension">
	/// A value that specifies the amount that the curve bends between control points.
	/// Values greater than 1 produce unpredictable results.
	/// </param>
	public void DrawCurve(Pen pen, Point[] points, float tension)
		=> this.DrawCurve(pen, points, 0, points?.Length - 1 ?? 0, tension);

	/// <summary>
	/// Draws a curve defined by an array of points.
	/// </summary>
	/// <param name="pen">
	/// <see cref="Pen" /> that determines the color, width, and style of the curve.
	/// </param>
	/// <param name="points">
	/// An array of <see cref="PointF"/> structures that represents the points that define the curve.
	/// </param>
	/// <param name="offset">
	/// The index of the element in the <paramref name="points"/> array that is used as the first point in the curve.
	/// </param>
	/// <param name="numberOfSegments">
	/// The number of segments used to draw the curve.
	/// A segment can be thought of as a line connecting two points.
	/// </param>
	public void DrawCurve(Pen pen, Point[] points, int offset, int numberOfSegments)
		=> this.DrawCurve(pen, points, offset, numberOfSegments, .5F);

	/// <summary>
	/// Draws a curve defined by an array of points.
	/// </summary>
	/// <param name="pen">
	/// <see cref="Pen" /> that determines the color, width, and style of the curve.
	/// </param>
	/// <param name="points">
	/// An array of <see cref="Point"/> structures that represents the points that define the curve.
	/// </param>
	/// <param name="offset">
	/// The index of the element in the <paramref name="points"/> array that is used as the first point in the curve.
	/// </param>
	/// <param name="numberOfSegments">
	/// The number of segments used to draw the curve.
	/// A segment can be thought of as a line connecting two points.
	/// </param>
	/// <param name="tension">
	/// A value that specifies the amount that the curve bends between control points.
	/// Values greater than 1 produce unpredictable results.
	/// </param>
	public void DrawCurve(Pen pen, Point[] points, int offset, int numberOfSegments, float tension)
	{
		Arguments.ThrowIfNull(pen);
		Arguments.ThrowIfNull(points);

		GraphicsPath path = this.RentPath();
		path.AddCurve(points, offset, numberOfSegments, tension);
		if (this.recorder is { } recorder && IsRecordableCurve(points.Length, offset, numberOfSegments, tension))
		{
			recorder.DrawCurve(this, pen, ToPointF(points), offset, numberOfSegments, tension, path);
			return;
		}

		this.DrawPathCore(pen, path);
	}

	/// <summary>
	/// Draws a closed curve defined by an array of points.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the curve.</param>
	/// <param name="points">Array of <see cref="PointF"/> structures that define the spline.</param>
	public void DrawClosedCurve(Pen pen, PointF[] points)
		=> this.DrawClosedCurve(pen, points, .5F);

	/// <summary>
	/// Draws a closed curve defined by an array of points.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the curve.</param>
	/// <param name="points">Array of <see cref="PointF"/> structures that define the spline.</param>
	/// <param name="tension">Value greater than or equal to <c>0.0F</c> that specifies the tension of the curve.</param>
	public void DrawClosedCurve(Pen pen, PointF[] points, float tension)
	{
		Arguments.ThrowIfNull(pen);
		Arguments.ThrowIfNull(points);

		GraphicsPath path = this.RentPath();
		path.AddClosedCurve(points, tension);
		if (this.recorder is { } recorder && IsRecordableCurve(points.Length, 0, points.Length, tension))
		{
			recorder.ClosedCurve(this, null, pen, ToPointF(points), tension, false, path);
			return;
		}

		this.DrawPathCore(pen, path);
	}

	/// <summary>
	/// Draws a closed curve defined by an array of points.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the curve.</param>
	/// <param name="points">Array of <see cref="Point"/> structures that define the spline.</param>
	public void DrawClosedCurve(Pen pen, Point[] points)
		=> this.DrawClosedCurve(pen, points, .5F);

	/// <summary>
	/// Draws a closed curve defined by an array of points.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the curve.</param>
	/// <param name="points">Array of <see cref="Point"/> structures that define the spline.</param>
	/// <param name="tension">Value greater than or equal to <c>0.0F</c> that specifies the tension of the curve.</param>
	public void DrawClosedCurve(Pen pen, Point[] points, float tension)
	{
		Arguments.ThrowIfNull(pen);
		Arguments.ThrowIfNull(points);

		GraphicsPath path = this.RentPath();
		path.AddClosedCurve(points, tension);
		if (this.recorder is { } recorder && IsRecordableCurve(points.Length, 0, points.Length, tension))
		{
			recorder.ClosedCurve(this, null, pen, ToPointF(points), tension, false, path);
			return;
		}

		this.DrawPathCore(pen, path);
	}

	/// <summary>
	/// Draws a closed cardinal spline defined by an array of points with a tension. The fill mode does not change a
	/// stroke (as in GDI+).
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the curve.</param>
	/// <param name="points">Array of <see cref="PointF"/> structures that define the spline.</param>
	/// <param name="tension">Value greater than or equal to <c>0.0F</c> that specifies the tension of the curve.</param>
	/// <param name="fillmode">Member of the <see cref="FillMode"/> enumeration (not used by a stroke).</param>
	public void DrawClosedCurve(Pen pen, PointF[] points, float tension, FillMode fillmode)
		=> this.DrawClosedCurve(pen, points, tension);

	/// <summary>
	/// Draws a closed cardinal spline defined by an array of integer points with a tension. The fill mode does not
	/// change a stroke (as in GDI+).
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the curve.</param>
	/// <param name="points">Array of <see cref="Point"/> structures that define the spline.</param>
	/// <param name="tension">Value greater than or equal to <c>0.0F</c> that specifies the tension of the curve.</param>
	/// <param name="fillmode">Member of the <see cref="FillMode"/> enumeration (not used by a stroke).</param>
	public void DrawClosedCurve(Pen pen, Point[] points, float tension, FillMode fillmode)
		=> this.DrawClosedCurve(pen, points, tension);
}
