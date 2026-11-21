// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
/// <remarks>
/// The <c>DrawImage</c> overloads that take a <see cref="DrawImageAbort"/> callback. The callback is called once, after
/// the arguments are validated and before anything is drawn, with the callback data (<see cref="IntPtr.Zero"/> for the
/// overloads without it). When it returns <see langword="true"/> nothing is drawn and the call throws
/// <see cref="ExternalException"/> ("Function was ended.", the GDI+ <c>Aborted</c> status). A
/// <see langword="null"/> callback draws like the overload without it.
/// </remarks>
// GDI+ parity: verified by the drawimage/abort-callback-* goldens (System.Drawing.Common 9.0.23): the callback runs once
// per call for a 40 and a 1200 pixel image alike, and an abort throws ExternalException from all four overload
// families with nothing drawn.
public partial class Graphics
{
	/// <summary>
	/// Provides a callback method for deciding when the <c>DrawImage</c> method should prematurely cancel execution
	/// and stop drawing an image.
	/// </summary>
	/// <param name="callbackdata">
	/// Data for the callback method: the value given to <c>DrawImage</c>, or <see cref="IntPtr.Zero"/> for the
	/// overloads that take no callback data.
	/// </param>
	/// <returns><see langword="true"/> to stop drawing; <see langword="false"/> to continue.</returns>
	public delegate bool DrawImageAbort(IntPtr callbackdata);

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image"/> into the parallelogram defined by three points.
	/// </summary>
	/// <param name="image"><see cref="Image"/> to draw.</param>
	/// <param name="destPoints">Array of three <see cref="PointF"/> structures that define a parallelogram.</param>
	/// <param name="srcRect">The portion of <paramref name="image"/> to draw.</param>
	/// <param name="srcUnit">The units of <paramref name="srcRect"/>.</param>
	/// <param name="imageAttr">Recoloring and gamma information for <paramref name="image"/>, or <see langword="null"/>.</param>
	/// <param name="callback">Called before drawing; returning <see langword="true"/> cancels the draw and throws <see cref="ExternalException"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> or <paramref name="destPoints"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The number of points is not 3.</exception>
	public void DrawImage(Image image, PointF[] destPoints, RectangleF srcRect, GraphicsUnit srcUnit, ImageAttributes? imageAttr, DrawImageAbort? callback)
		=> this.DrawImage(image, destPoints, srcRect, srcUnit, imageAttr, callback, 0);

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image"/> into the parallelogram defined by three points.
	/// </summary>
	/// <param name="image"><see cref="Image"/> to draw.</param>
	/// <param name="destPoints">Array of three <see cref="PointF"/> structures that define a parallelogram.</param>
	/// <param name="srcRect">The portion of <paramref name="image"/> to draw.</param>
	/// <param name="srcUnit">The units of <paramref name="srcRect"/>.</param>
	/// <param name="imageAttr">Recoloring and gamma information for <paramref name="image"/>, or <see langword="null"/>.</param>
	/// <param name="callback">Called before drawing; returning <see langword="true"/> cancels the draw and throws <see cref="ExternalException"/>.</param>
	/// <param name="callbackData">The value passed to <paramref name="callback"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> or <paramref name="destPoints"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The number of points is not 3.</exception>
	public void DrawImage(Image image, PointF[] destPoints, RectangleF srcRect, GraphicsUnit srcUnit, ImageAttributes? imageAttr, DrawImageAbort? callback, int callbackData)
	{
		Arguments.ThrowIfNull(image);
		ValidateDestPoints(destPoints);
		if (!Aborted(callback, (IntPtr)callbackData))
		{
			this.DrawImage(image, destPoints, srcRect, srcUnit, imageAttr);
		}
	}

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image"/> into the parallelogram defined by three points.
	/// </summary>
	/// <param name="image"><see cref="Image"/> to draw.</param>
	/// <param name="destPoints">Array of three <see cref="Point"/> structures that define a parallelogram.</param>
	/// <param name="srcRect">The portion of <paramref name="image"/> to draw.</param>
	/// <param name="srcUnit">The units of <paramref name="srcRect"/>.</param>
	/// <param name="imageAttr">Recoloring and gamma information for <paramref name="image"/>, or <see langword="null"/>.</param>
	/// <param name="callback">Called before drawing; returning <see langword="true"/> cancels the draw and throws <see cref="ExternalException"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> or <paramref name="destPoints"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The number of points is not 3.</exception>
	public void DrawImage(Image image, Point[] destPoints, Rectangle srcRect, GraphicsUnit srcUnit, ImageAttributes? imageAttr, DrawImageAbort? callback)
		=> this.DrawImage(image, destPoints, srcRect, srcUnit, imageAttr, callback, 0);

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image"/> into the parallelogram defined by three points.
	/// </summary>
	/// <param name="image"><see cref="Image"/> to draw.</param>
	/// <param name="destPoints">Array of three <see cref="Point"/> structures that define a parallelogram.</param>
	/// <param name="srcRect">The portion of <paramref name="image"/> to draw.</param>
	/// <param name="srcUnit">The units of <paramref name="srcRect"/>.</param>
	/// <param name="imageAttr">Recoloring and gamma information for <paramref name="image"/>, or <see langword="null"/>.</param>
	/// <param name="callback">Called before drawing; returning <see langword="true"/> cancels the draw and throws <see cref="ExternalException"/>.</param>
	/// <param name="callbackData">The value passed to <paramref name="callback"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> or <paramref name="destPoints"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The number of points is not 3.</exception>
	public void DrawImage(Image image, Point[] destPoints, Rectangle srcRect, GraphicsUnit srcUnit, ImageAttributes? imageAttr, DrawImageAbort? callback, int callbackData)
	{
		Arguments.ThrowIfNull(image);
		Arguments.ThrowIfNull(destPoints);
		if (destPoints.Length != 3)
		{
			throw new ArgumentException("Invalid number of points. Must be 3 or 4.", nameof(destPoints));
		}

		if (!Aborted(callback, (IntPtr)callbackData))
		{
			this.DrawImage(image, destPoints, srcRect, srcUnit, imageAttr);
		}
	}

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image"/> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image"/> to draw.</param>
	/// <param name="destRect">The location and size of the drawn image; the image is scaled to fit it.</param>
	/// <param name="srcX">The x-coordinate of the upper-left corner of the portion of the source image to draw.</param>
	/// <param name="srcY">The y-coordinate of the upper-left corner of the portion of the source image to draw.</param>
	/// <param name="srcWidth">Width of the portion of the source image to draw.</param>
	/// <param name="srcHeight">Height of the portion of the source image to draw.</param>
	/// <param name="srcUnit">The units of the source rectangle.</param>
	/// <param name="imageAttrs">Recoloring and gamma information for <paramref name="image"/>, or <see langword="null"/>.</param>
	/// <param name="callback">Called before drawing; returning <see langword="true"/> cancels the draw and throws <see cref="ExternalException"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
	public void DrawImage(Image image, Rectangle destRect, float srcX, float srcY, float srcWidth, float srcHeight, GraphicsUnit srcUnit, ImageAttributes? imageAttrs, DrawImageAbort? callback)
		=> this.DrawImage(image, destRect, srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttrs, callback, IntPtr.Zero);

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image"/> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image"/> to draw.</param>
	/// <param name="destRect">The location and size of the drawn image; the image is scaled to fit it.</param>
	/// <param name="srcX">The x-coordinate of the upper-left corner of the portion of the source image to draw.</param>
	/// <param name="srcY">The y-coordinate of the upper-left corner of the portion of the source image to draw.</param>
	/// <param name="srcWidth">Width of the portion of the source image to draw.</param>
	/// <param name="srcHeight">Height of the portion of the source image to draw.</param>
	/// <param name="srcUnit">The units of the source rectangle.</param>
	/// <param name="imageAttrs">Recoloring and gamma information for <paramref name="image"/>, or <see langword="null"/>.</param>
	/// <param name="callback">Called before drawing; returning <see langword="true"/> cancels the draw and throws <see cref="ExternalException"/>.</param>
	/// <param name="callbackData">The value passed to <paramref name="callback"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
	public void DrawImage(Image image, Rectangle destRect, float srcX, float srcY, float srcWidth, float srcHeight, GraphicsUnit srcUnit, ImageAttributes? imageAttrs, DrawImageAbort? callback, IntPtr callbackData)
	{
		Arguments.ThrowIfNull(image);
		if (!Aborted(callback, (IntPtr)callbackData))
		{
			this.DrawImage(image, destRect, srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttrs);
		}
	}

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image"/> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image"/> to draw.</param>
	/// <param name="destRect">The location and size of the drawn image; the image is scaled to fit it.</param>
	/// <param name="srcX">The x-coordinate of the upper-left corner of the portion of the source image to draw.</param>
	/// <param name="srcY">The y-coordinate of the upper-left corner of the portion of the source image to draw.</param>
	/// <param name="srcWidth">Width of the portion of the source image to draw.</param>
	/// <param name="srcHeight">Height of the portion of the source image to draw.</param>
	/// <param name="srcUnit">The units of the source rectangle.</param>
	/// <param name="imageAttr">Recoloring and gamma information for <paramref name="image"/>, or <see langword="null"/>.</param>
	/// <param name="callback">Called before drawing; returning <see langword="true"/> cancels the draw and throws <see cref="ExternalException"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
	public void DrawImage(Image image, Rectangle destRect, int srcX, int srcY, int srcWidth, int srcHeight, GraphicsUnit srcUnit, ImageAttributes? imageAttr, DrawImageAbort? callback)
		=> this.DrawImage(image, destRect, srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttr, callback, IntPtr.Zero);

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image"/> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image"/> to draw.</param>
	/// <param name="destRect">The location and size of the drawn image; the image is scaled to fit it.</param>
	/// <param name="srcX">The x-coordinate of the upper-left corner of the portion of the source image to draw.</param>
	/// <param name="srcY">The y-coordinate of the upper-left corner of the portion of the source image to draw.</param>
	/// <param name="srcWidth">Width of the portion of the source image to draw.</param>
	/// <param name="srcHeight">Height of the portion of the source image to draw.</param>
	/// <param name="srcUnit">The units of the source rectangle.</param>
	/// <param name="imageAttrs">Recoloring and gamma information for <paramref name="image"/>, or <see langword="null"/>.</param>
	/// <param name="callback">Called before drawing; returning <see langword="true"/> cancels the draw and throws <see cref="ExternalException"/>.</param>
	/// <param name="callbackData">The value passed to <paramref name="callback"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
	public void DrawImage(Image image, Rectangle destRect, int srcX, int srcY, int srcWidth, int srcHeight, GraphicsUnit srcUnit, ImageAttributes? imageAttrs, DrawImageAbort? callback, IntPtr callbackData)
	{
		Arguments.ThrowIfNull(image);
		if (!Aborted(callback, (IntPtr)callbackData))
		{
			this.DrawImage(image, destRect, srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttrs);
		}
	}

	/// <summary>Calls the abort callback, if any, and throws when it cancels the draw, as GDI+ does.</summary>
	/// <param name="callback">The callback, or <see langword="null"/>.</param>
	/// <param name="callbackData">The data passed to it.</param>
	/// <returns><see langword="false"/> (the draw goes on).</returns>
	/// <exception cref="ExternalException">The callback returned <see langword="true"/>.</exception>
	private static bool Aborted(DrawImageAbort? callback, IntPtr callbackData)
	{
		if (callback is not null && callback(callbackData))
		{
			throw new ExternalException("Function was ended.");
		}

		return false;
	}

	/// <summary>Throws the exceptions of <c>DrawImage(Image, PointF[], ...)</c> for invalid destination points.</summary>
	/// <param name="destPoints">The points.</param>
	private static void ValidateDestPoints(PointF[] destPoints)
	{
		Arguments.ThrowIfNull(destPoints);
		if (destPoints.Length != 3)
		{
			throw new ArgumentException("Invalid number of points. Must be 3 or 4.", nameof(destPoints));
		}
	}
}
