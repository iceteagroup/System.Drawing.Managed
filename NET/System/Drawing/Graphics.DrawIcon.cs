// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing;

/// <content>
/// Icons: <see cref="DrawIcon(Icon, int, int)"/>, <see cref="DrawIcon(Icon, Rectangle)"/> and
/// <see cref="DrawIconUnstretched"/>.
/// </content>
/// <remarks>
/// A <see cref="Graphics"/> of SDM always draws on an image (or records a metafile), and GDI+ draws icons on an image
/// as images, to keep their alpha channel: the icon's bitmap goes through <see cref="DrawImage(Image, int, int)"/>,
/// <see cref="DrawImage(Image, Rectangle)"/> and <see cref="DrawImageUnscaled(Image, Rectangle)"/>, with the world
/// transformation, the clip and the interpolation mode of this <see cref="Graphics"/>.
/// GDI+ parity: unverified (corpus cases <c>icons/draw-*</c>; in particular that DrawIconUnstretched does not clip to
/// the rectangle on an image).
/// </remarks>
public sealed partial class Graphics
{
	/// <summary>
	/// Draws the image represented by the specified <see cref="Icon"/> at the specified coordinates.
	/// </summary>
	/// <param name="icon"><see cref="Icon"/> to draw.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the drawn image.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the drawn image.</param>
	/// <exception cref="ArgumentNullException"><paramref name="icon"/> is <see langword="null"/>.</exception>
	public void DrawIcon(Icon icon, int x, int y)
	{
		Arguments.ThrowIfNull(icon);
		this.DrawImage(icon.DrawingImage, x, y);
	}

	/// <summary>
	/// Draws the image represented by the specified <see cref="Icon"/> within the area specified by a
	/// <see cref="Rectangle"/> structure, stretched to fill it.
	/// </summary>
	/// <param name="icon"><see cref="Icon"/> to draw.</param>
	/// <param name="targetRect">The location and size of the resulting image on the display surface.</param>
	/// <exception cref="ArgumentNullException"><paramref name="icon"/> is <see langword="null"/>.</exception>
	public void DrawIcon(Icon icon, Rectangle targetRect)
	{
		Arguments.ThrowIfNull(icon);
		this.DrawImage(icon.DrawingImage, targetRect);
	}

	/// <summary>
	/// Draws the image represented by the specified <see cref="Icon"/> without scaling the image, at the location of
	/// <paramref name="targetRect"/>.
	/// </summary>
	/// <param name="icon"><see cref="Icon"/> to draw.</param>
	/// <param name="targetRect">The location of the resulting image (its size is not used).</param>
	/// <exception cref="ArgumentNullException"><paramref name="icon"/> is <see langword="null"/>.</exception>
	public void DrawIconUnstretched(Icon icon, Rectangle targetRect)
	{
		Arguments.ThrowIfNull(icon);
		this.DrawImageUnscaled(icon.DrawingImage, targetRect);
	}
}
