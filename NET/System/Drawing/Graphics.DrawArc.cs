// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public sealed partial class Graphics
{
	/// <summary>
	/// Returns whether a pie or arc is recorded with its EMF+ record (which the players draw only with a positive size
	/// and a sweep from -3600 to 3600 degrees; a sweep of 0 draws nothing and is recorded, as GDI+ does: the
	/// metafiles/record-pies-arcs golden); other shapes are recorded as their path.
	/// </summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="startAngle">The start angle.</param>
	/// <param name="sweepAngle">The sweep angle.</param>
	/// <returns><see langword="true"/> for the EMF+ record.</returns>
	private static bool IsRecordableEllipse(float width, float height, float startAngle, float sweepAngle)
		=> width > 0 && height > 0 && MathCompat.IsFinite(width) && MathCompat.IsFinite(height) && MathCompat.IsFinite(startAngle)
			&& sweepAngle >= -3600F && sweepAngle <= 3600F;

	/// <summary>
	/// Returns whether a whole ellipse is recorded with its EMF+ record: any finite size that is not zero; GDI+ records
	/// and draws an ellipse with a negative width or height (the metafiles/record-ellipses golden).
	/// </summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns><see langword="true"/> for the EMF+ record.</returns>
	private static bool IsRecordableFullEllipse(float width, float height)
		=> width != 0 && height != 0 && MathCompat.IsFinite(width) && MathCompat.IsFinite(height);

	/// <summary>
	/// Draws an arc from the specified ellipse.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the arc.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the rectangle that defines the ellipse.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the rectangle that defines the ellipse.</param>
	/// <param name="width">Width of the rectangle that defines the ellipse.</param>
	/// <param name="height">Height of the rectangle that defines the ellipse.</param>
	/// <param name="startAngle">Angle in degrees measured clockwise from the x-axis to the starting point of the arc.</param>
	/// <param name="sweepAngle">Angle in degrees measured clockwise from the <paramref name="startAngle" /> parameter to ending point of the arc.</param>
	public void DrawArc(Pen pen, float x, float y, float width, float height, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(pen);

		GraphicsPath path = this.RentPath();
		path.AddArc(x, y, width, height, startAngle, sweepAngle);
		if (this.recorder is { } recorder && IsRecordableEllipse(width, height, startAngle, sweepAngle))
		{
			recorder.Ellipse(this, Imaging.Metafiles.EmfPlus.EmfPlusRecordKind.DrawArc, null, pen, new RectangleF(x, y, width, height), startAngle, sweepAngle);
			return;
		}

		this.DrawPathCore(pen, path);
	}

	/// <summary>
	/// Draws an arc from the specified ellipse.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the arc.</param>
	/// <param name="rect"><see cref="RectangleF" /> structure that defines the boundaries of the ellipse.</param>
	/// <param name="startAngle">Angle in degrees measured clockwise from the x-axis to the starting point of the arc.</param>
	/// <param name="sweepAngle">Angle in degrees measured clockwise from the <paramref name="startAngle" /> parameter to ending point of the arc.</param>
	public void DrawArc(Pen pen, RectangleF rect, float startAngle, float sweepAngle)
		=> this.DrawArc(pen, rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

	/// <summary>
	/// Draws an arc from the specified ellipse.
	/// </summary>
	/// <exception cref="ArgumentNullException"><paramref name="pen" /> is <see langword="null" />.</exception>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the arc.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the rectangle that defines the ellipse.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the rectangle that defines the ellipse.</param>
	/// <param name="width">Width of the rectangle that defines the ellipse.</param>
	/// <param name="height">Height of the rectangle that defines the ellipse.</param>
	/// <param name="startAngle">Angle in degrees measured clockwise from the x-axis to the starting point of the arc.</param>
	/// <param name="sweepAngle">Angle in degrees measured clockwise from the <paramref name="startAngle" /> parameter to ending point of the arc.</param>
	public void DrawArc(Pen pen, int x, int y, int width, int height, int startAngle, int sweepAngle)
		=> this.DrawArc(pen, (float)x, (float)y, (float)width, (float)height, (float)startAngle, (float)sweepAngle);

	/// <summary>
	/// Draws an arc from the specified ellipse.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the arc.</param>
	/// <param name="rect"><see cref="RectangleF" /> structure that defines the boundaries of the ellipse.</param>
	/// <param name="startAngle">Angle in degrees measured clockwise from the x-axis to the starting point of the arc.</param>
	/// <param name="sweepAngle">Angle in degrees measured clockwise from the <paramref name="startAngle" /> parameter to ending point of the arc.</param>
	public void DrawArc(Pen pen, Rectangle rect, float startAngle, float sweepAngle)
		=> this.DrawArc(pen, rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);
}
