// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public partial class Graphics
{
	/// <summary>
	/// Fills the interior of a <see cref="GraphicsPath" />.
	/// </summary>
	/// <exception cref="ArgumentNullException"><paramref name="brush" /> is <see langword="null" />.
	/// -or-
	/// <paramref name="path" /> is <see langword="null" />.</exception>
	/// <param name="brush"><see cref="Brush" /> that determines the characteristics of the fill.</param>
	/// <param name="path"><see cref="GraphicsPath" /> that represents the path to fill.</param>
	public void FillPath(Brush brush, GraphicsPath path)
	{
		Arguments.ThrowIfNull(brush);
		Arguments.ThrowIfNull(path);

		this.FillPathCore(brush, path);
	}
}
