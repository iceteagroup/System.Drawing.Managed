// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public partial class Graphics
{
	/// <summary>
	/// Fills the interior of a pie section defined by an ellipse specified by a <see cref="Rectangle" /> structure and two radial lines.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="rect"><see cref="Rectangle" /> structure that represents the bounding rectangle that defines the ellipse from which the pie section comes.</param>
	/// <param name="startAngle">Angle in degrees measured clockwise from the x-axis to the first side of the pie section.</param>
	/// <param name="sweepAngle">Angle in degrees measured clockwise from the <paramref name="startAngle" /> parameter to the second side of the pie section.</param>
	public void FillPie(Brush brush, Rectangle rect, float startAngle, float sweepAngle)
		=> this.FillPie(brush, rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

	/// <summary>
	/// Fills the interior of a pie section defined by an ellipse specified by a <see cref="RectangleF" /> structure and two radial lines.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="rect"><see cref="RectangleF" /> structure that represents the bounding rectangle that defines the ellipse from which the pie section comes.</param>
	/// <param name="startAngle">Angle in degrees measured clockwise from the x-axis to the first side of the pie section.</param>
	/// <param name="sweepAngle">Angle in degrees measured clockwise from the <paramref name="startAngle" /> parameter to the second side of the pie section.</param>
	public void FillPie(Brush brush, RectangleF rect, float startAngle, float sweepAngle)
		=> this.FillPie(brush, rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

	/// <summary>
	/// Fills the interior of a pie section defined by an ellipse specified by a pair of coordinates, a width, a height, and two radial lines.
	/// </summary>n>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse from which the pie section comes.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse from which the pie section comes.</param>
	/// <param name="width">Width of the bounding rectangle that defines the ellipse from which the pie section comes.</param>
	/// <param name="height">Height of the bounding rectangle that defines the ellipse from which the pie section comes.</param>
	/// <param name="startAngle">Angle in degrees measured clockwise from the x-axis to the first side of the pie section.</param>
	/// <param name="sweepAngle">Angle in degrees measured clockwise from the <paramref name="startAngle" /> parameter to the second side of the pie section.</param>
	public void FillPie(Brush brush, float x, float y, float width, float height, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(brush);

		GraphicsPath path = this.RentPath();
		path.AddPie(x, y, width, height, startAngle, sweepAngle);
		if (this.recorder is { } recorder && IsRecordableEllipse(width, height, startAngle, sweepAngle))
		{
			recorder.Ellipse(this, Imaging.Metafiles.EmfPlus.EmfPlusRecordKind.FillPie, brush, null, new RectangleF(x, y, width, height), startAngle, sweepAngle);
			return;
		}

		this.FillPathCore(brush, path);
	}

	/// <summary>
	/// Fills the interior of a pie section defined by an ellipse specified by a pair of coordinates, a width, a height, and two radial lines.
	/// </summary>n>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse from which the pie section comes.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse from which the pie section comes.</param>
	/// <param name="width">Width of the bounding rectangle that defines the ellipse from which the pie section comes.</param>
	/// <param name="height">Height of the bounding rectangle that defines the ellipse from which the pie section comes.</param>
	/// <param name="startAngle">Angle in degrees measured clockwise from the x-axis to the first side of the pie section.</param>
	/// <param name="sweepAngle">Angle in degrees measured clockwise from the <paramref name="startAngle" /> parameter to the second side of the pie section.</param>
	public void FillPie(Brush brush, int x, int y, int width, int height, int startAngle, int sweepAngle)
		=> this.FillPie(brush, (float)x, (float)y, (float)width, (float)height, (float)startAngle, (float)sweepAngle);
}
