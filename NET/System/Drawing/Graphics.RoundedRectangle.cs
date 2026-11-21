// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public partial class Graphics
{
	/// <summary>
	/// Fills the interior of a rounded rectangle (System.Drawing.Common 9 API, also available on net8.0).
	/// </summary>
	/// <param name="brush"><see cref="Brush"/> that determines the characteristics of the fill.</param>
	/// <param name="rect">The bounds of the rectangle.</param>
	/// <param name="radius">The size of the ellipse used to round the corners of the rectangle.</param>
	/// <exception cref="ArgumentNullException"><paramref name="brush"/> is <see langword="null"/>.</exception>
	public void FillRoundedRectangle(Brush brush, Rectangle rect, Size radius)
		=> this.FillRoundedRectangle(brush, (RectangleF)rect, (SizeF)radius);

	/// <summary>
	/// Fills the interior of a rounded rectangle (System.Drawing.Common 9 API, also available on net8.0).
	/// </summary>
	/// <param name="brush"><see cref="Brush"/> that determines the characteristics of the fill.</param>
	/// <param name="rect">The bounds of the rectangle.</param>
	/// <param name="radius">The size of the ellipse used to round the corners of the rectangle.</param>
	/// <exception cref="ArgumentNullException"><paramref name="brush"/> is <see langword="null"/>.</exception>
	/// <remarks>The shape is the figure of <see cref="GraphicsPath.AddRoundedRectangle(RectangleF, SizeF)"/>.</remarks>
	public void FillRoundedRectangle(Brush brush, RectangleF rect, SizeF radius)
	{
		Arguments.ThrowIfNull(brush);

		GraphicsPath path = this.RentPath();
		path.AddRoundedRectangle(rect, radius);
		this.FillPathCore(brush, path);
	}

	/// <summary>
	/// Draws the outline of a rounded rectangle (System.Drawing.Common 9 API, also available on net8.0).
	/// </summary>
	/// <param name="pen"><see cref="Pen"/> that determines the color, width, and style of the outline.</param>
	/// <param name="rect">The bounds of the rectangle.</param>
	/// <param name="radius">The size of the ellipse used to round the corners of the rectangle.</param>
	/// <exception cref="ArgumentNullException"><paramref name="pen"/> is <see langword="null"/>.</exception>
	public void DrawRoundedRectangle(Pen pen, Rectangle rect, Size radius)
		=> this.DrawRoundedRectangle(pen, (RectangleF)rect, (SizeF)radius);

	/// <summary>
	/// Draws the outline of a rounded rectangle (System.Drawing.Common 9 API, also available on net8.0).
	/// </summary>
	/// <param name="pen"><see cref="Pen"/> that determines the color, width, and style of the outline.</param>
	/// <param name="rect">The bounds of the rectangle.</param>
	/// <param name="radius">The size of the ellipse used to round the corners of the rectangle.</param>
	/// <exception cref="ArgumentNullException"><paramref name="pen"/> is <see langword="null"/>.</exception>
	/// <remarks>The shape is the figure of <see cref="GraphicsPath.AddRoundedRectangle(RectangleF, SizeF)"/>.</remarks>
	public void DrawRoundedRectangle(Pen pen, RectangleF rect, SizeF radius)
	{
		Arguments.ThrowIfNull(pen);

		GraphicsPath path = this.RentPath();
		path.AddRoundedRectangle(rect, radius);
		this.DrawPathCore(pen, path);
	}
}
