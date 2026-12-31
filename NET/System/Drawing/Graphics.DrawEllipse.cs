// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public partial class Graphics
{
	/// <summary>
	/// Draws the outline of an ellipse defined by a bounding rectangle.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the ellipse.</param>
	/// <param name="rect"><see cref="RectangleF" /> structure that defines the boundaries of the ellipse.</param>
	public void DrawEllipse(Pen pen, RectangleF rect)
		=> this.DrawEllipse(pen, rect.X, rect.Y, rect.Width, rect.Height);

	/// <summary>
	/// Draws the outline of an ellipse defined by a bounding rectangle.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the ellipse.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse.</param>
	/// <param name="width">Width of the bounding rectangle that defines the ellipse.</param>
	/// <param name="height">Height of the bounding rectangle that defines the ellipse.</param>
	public void DrawEllipse(Pen pen, float x, float y, float width, float height)
	{
		Arguments.ThrowIfNull(pen);
		if (this.CanCalculateShapes && this.TryStrokeShape(pen, new RectangleF(x, y, width, height), new SizeF(width, height)))
		{
			return;
		}

		GraphicsPath path = this.RentPath();
		path.AddEllipse(x, y, width, height);
		if (this.recorder is { } recorder && IsRecordableFullEllipse(width, height))
		{
			recorder.Ellipse(this, Imaging.Metafiles.EmfPlus.EmfPlusRecordKind.DrawEllipse, null, pen, new RectangleF(x, y, width, height), 0F, 0F);
			return;
		}

		this.DrawPathCore(pen, path);
	}

	/// <summary>
	/// Draws the outline of an ellipse specified by a bounding <see cref="Rectangle" /> structure.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the ellipse.</param>
	/// <param name="rect"><see cref="Rectangle" /> structure that defines the boundaries of the ellipse.</param>
	public void DrawEllipse(Pen pen, Rectangle rect)
		=> this.DrawEllipse(pen, rect.X, rect.Y, rect.Width, rect.Height);

	/// <summary>
	/// Draws the outline of an ellipse defined by a bounding rectangle specified by coordinates for the upper-left corner of the rectangle, a height, and a width.
	/// </summary>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the ellipse.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse.</param>
	/// <param name="width">Width of the bounding rectangle that defines the ellipse.</param>
	/// <param name="height">Height of the bounding rectangle that defines the ellipse.</param>
	public void DrawEllipse(Pen pen, int x, int y, int width, int height)
		=> this.DrawEllipse(pen, (float)x, (float)y, (float)width, (float)height);
}
