// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public sealed partial class Graphics
{
	/// <summary>
	/// Draws the outline of a pie shape.
	/// The pie shape is a section of an ellipse.
	/// The ellipse is specified by a <see cref="RectangleF" /> structure.
	/// Two radial lines indicate the start and end of the pie slice.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the pie shape.</param>
	/// <param name="rect"><see cref="RectangleF" /> structure that represents the bounding rectangle that defines the ellipse from which the pie shape comes.</param>
	/// <param name="startAngle">Angle measured in degrees clockwise from the x-axis to the first side of the pie shape.</param>
	/// <param name="sweepAngle">Angle measured in degrees clockwise from the <paramref name="startAngle" /> parameter to the second side of the pie shape.</param>
	public void DrawPie(Pen pen, RectangleF rect, float startAngle, float sweepAngle)
		=> this.DrawPie(pen, rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

	/// <summary>
	/// Draws the outline of a pie shape. The pie shape is a section of an ellipse.
	/// The ellipse is specified by a coordinate pair, a width, and a height.
	/// Two radial lines indicate the start and end of the pie slice.
	/// </summary>
	/// <exception cref="ArgumentNullException"><paramref name="pen" /> is <see langword="null" />.</exception>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the pie shape.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse from which the pie shape comes.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse from which the pie shape comes.</param>
	/// <param name="width">Width of the bounding rectangle that defines the ellipse from which the pie shape comes.</param>
	/// <param name="height">Height of the bounding rectangle that defines the ellipse from which the pie shape comes.</param>
	/// <param name="startAngle">Angle measured in degrees clockwise from the x-axis to the first side of the pie shape.</param>
	/// <param name="sweepAngle">Angle measured in degrees clockwise from the <paramref name="startAngle" /> parameter to the second side of the pie shape.</param>
	public void DrawPie(Pen pen, float x, float y, float width, float height, float startAngle, float sweepAngle)
	{
		Arguments.ThrowIfNull(pen);
		this.ThrowIfDisposed();
		if (this.recorder is { } emptyRecorder && sweepAngle == 0 && IsRecordableEllipse(width, height, startAngle, sweepAngle))
		{
			// GDI+ records the empty pie (the metafiles/record-pies-arcs golden); the players draw nothing for it.
			emptyRecorder.Ellipse(this, Imaging.Metafiles.EmfPlus.EmfPlusRecordKind.DrawPie, null, pen, new RectangleF(x, y, width, height), startAngle, sweepAngle);
			return;
		}

		if (sweepAngle == 0)
		{
			// GDI+ draws nothing for an empty pie, not its radius (real GDI+ 10.0.26100: the pies-arcs script of the
			// metafile interop checker).
			return;
		}

		GraphicsPath path = this.RentPath();
		path.AddPie(x, y, width, height, startAngle, sweepAngle);
		if (this.recorder is { } recorder && IsRecordableEllipse(width, height, startAngle, sweepAngle))
		{
			recorder.Ellipse(this, Imaging.Metafiles.EmfPlus.EmfPlusRecordKind.DrawPie, null, pen, new RectangleF(x, y, width, height), startAngle, sweepAngle);
			return;
		}

		this.DrawPathCore(pen, path);
	}

	/// <summary>
	/// Draws the outline of a pie shape.
	/// The pie shape is a section of an ellipse.
	/// The ellipse is specified by a <see cref="Rectangle" /> structure.
	/// Two radial lines indicate the start and end of the pie slice.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the pie shape.</param>
	/// <param name="rect"><see cref="Rectangle" /> structure that represents the bounding rectangle that defines the ellipse from which the pie shape comes.</param>
	/// <param name="startAngle">Angle measured in degrees clockwise from the x-axis to the first side of the pie shape.</param>
	/// <param name="sweepAngle">Angle measured in degrees clockwise from the <paramref name="startAngle" /> parameter to the second side of the pie shape.</param>
	public void DrawPie(Pen pen, Rectangle rect, float startAngle, float sweepAngle)
		=> this.DrawPie(pen, rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);

	/// <summary>
	/// Draws the outline of a pie shape. The pie shape is a section of an ellipse.
	/// The ellipse is specified by a coordinate pair, a width, and a height.
	/// Two radial lines indicate the start and end of the pie slice.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the pie shape.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse from which the pie shape comes.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse from which the pie shape comes.</param>
	/// <param name="width">Width of the bounding rectangle that defines the ellipse from which the pie shape comes.</param>
	/// <param name="height">Height of the bounding rectangle that defines the ellipse from which the pie shape comes.</param>
	/// <param name="startAngle">Angle measured in degrees clockwise from the x-axis to the first side of the pie shape.</param>
	/// <param name="sweepAngle">Angle measured in degrees clockwise from the <paramref name="startAngle" /> parameter to the second side of the pie shape.</param>
	public void DrawPie(Pen pen, int x, int y, int width, int height, int startAngle, int sweepAngle)
		=> this.DrawPie(pen, (float)x, (float)y, (float)width, (float)height, (float)startAngle, (float)sweepAngle);
}
