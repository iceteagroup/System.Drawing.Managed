// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public partial class Graphics
{
	/// <summary>
	/// Fills the interior of an ellipse defined by a bounding rectangle specified by
	/// a <see cref="Rectangle" /> structure.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="rect"><see cref="Rectangle" /> structure that represents the bounding rectangle that defines the ellipse.</param>
	public void FillEllipse(Brush brush, Rectangle rect)
		=> this.FillEllipse(brush, rect.X, rect.Y, rect.Width, rect.Height);

	/// <summary>
	/// Fills the interior of an ellipse defined by a bounding rectangle specified by
	/// a <see cref="RectangleF" /> structure.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="rect">
	/// <see cref="RectangleF" /> structure that represents the bounding rectangle that defines the ellipse.
	/// </param>
	public void FillEllipse(Brush brush, RectangleF rect)
		=> this.FillEllipse(brush, rect.X, rect.Y, rect.Width, rect.Height);

	/// <summary>
	/// Fills the interior of an ellipse defined by a bounding rectangle specified by a pair of
	/// coordinates, a width, and a height.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse.</param>
	/// <param name="width">Width of the bounding rectangle that defines the ellipse.</param>
	/// <param name="height">Height of the bounding rectangle that defines the ellipse.</param>
	public void FillEllipse(Brush brush, int x, int y, int width, int height)
		=> this.FillEllipse(brush, (float)x, (float)y, (float)width, (float)height);

	/// <summary>
	/// Fills the interior of an ellipse defined by a bounding rectangle specified by a pair of coordinates, a width, and a height.
	/// </summary>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the bounding rectangle that defines the ellipse.</param>
	/// <param name="width">Width of the bounding rectangle that defines the ellipse.</param>
	/// <param name="height">Height of the bounding rectangle that defines the ellipse.</param>
	public void FillEllipse(Brush brush, float x, float y, float width, float height)
	{
		Arguments.ThrowIfNull(brush);
		if (this.CanCalculateEllipses && this.TryFillShape(brush, new RectangleF(x, y, width, height), new SizeF(width, height)))
		{
			return;
		}

		GraphicsPath path = this.RentPath();
		path.AddEllipse(x, y, width, height);
		if (this.recorder is { } recorder && IsRecordableFullEllipse(width, height))
		{
			recorder.Ellipse(this, Imaging.Metafiles.EmfPlus.EmfPlusRecordKind.FillEllipse, brush, null, new RectangleF(x, y, width, height), 0F, 0F);
			return;
		}

		this.FillPathCore(brush, path);
	}
}
