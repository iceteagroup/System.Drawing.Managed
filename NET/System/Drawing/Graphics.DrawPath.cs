// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public partial class Graphics
{
	/// <summary>
	/// Draws a <see cref="GraphicsPath" />.
	/// </summary>
	/// <exception cref="ArgumentNullException"><paramref name="pen" /> is <see langword="null" />.
	/// -or-
	/// <paramref name="path" /> is <see langword="null" />.</exception>
	/// <param name="pen"><see cref="Pen" /> that determines the color, width, and style of the path.</param>
	/// <param name="path"><see cref="GraphicsPath" /> to draw.</param>
	public void DrawPath(Pen pen, GraphicsPath path)
	{
		Arguments.ThrowIfNull(pen);
		Arguments.ThrowIfNull(path);

		this.DrawPathCore(pen, path);
	}
}
