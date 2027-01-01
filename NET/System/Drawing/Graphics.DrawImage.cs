// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public partial class Graphics
{
	/// <summary>
	/// Draws the specified image at the specified location.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="point"><see cref="Point"/> structure that represents the location of the upper-left corner of the drawn image.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	public void DrawImage(Image image, PointF point)
		=> this.DrawImage(image, point.X, point.Y);

	/// <summary>
	/// Draws the specified image, using its original physical size, at the location specified by a coordinate pair.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the drawn image.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the drawn image.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	public void DrawImage(Image image, float x, float y)
	{
		Arguments.ThrowIfNull(image);

		SizeF size = this.GetDpiAwareImageSize(image);
		this.DrawImage(image, new RectangleF(x, y, size.Width, size.Height));
	}

	/// <summary>
	/// Draws the specified <see cref="Image" /> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="rect"><see cref="Rectangle" /> structure that specifies the location and size of the drawn image.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	public void DrawImage(Image image, RectangleF rect)
	{
		Arguments.ThrowIfNull(image);

		this.DrawImageCore(image, rect, new RectangleF(0, 0, image.Width, image.Height), null);
	}

	/// <summary>
	/// Draws the specified <see cref="Image" /> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the drawn image.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the drawn image.</param>
	/// <param name="width">Width of the drawn image.</param>
	/// <param name="height">Height of the drawn image.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	public void DrawImage(Image image, float x, float y, float width, float height)
		=> this.DrawImage(image, new RectangleF(x, y, width, height));

	/// <summary>
	/// Draws the specified <see cref="Image"/>, using its original physical size, at the specified location.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="point"><see cref="Point"/> structure that represents the location of the upper-left corner of the drawn image.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	public void DrawImage(Image image, Point point)
		=> this.DrawImage(image, point.X, point.Y);

	/// <summary>
	/// Draws the specified image, using its original physical size, at the location specified by a coordinate pair.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the drawn image.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the drawn image.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	public void DrawImage(Image image, int x, int y)
		=> this.DrawImage(image, (float)x, (float)y);

	/// <summary>
	/// Draws the specified <see cref="Image" /> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="rect"><see cref="Rectangle" /> structure that specifies the location and size of the drawn image.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	public void DrawImage(Image image, Rectangle rect)
		=> this.DrawImage(image, (RectangleF)rect);

	/// <summary>
	/// Draws the specified <see cref="Image" /> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the drawn image.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the drawn image.</param>
	/// <param name="width">Width of the drawn image.</param>
	/// <param name="height">Height of the drawn image.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	public void DrawImage(Image image, int x, int y, int width, int height)
		=> this.DrawImage(image, new Rectangle(x, y, width, height));

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image"/> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="destPoints">Array of three <see cref="PointF"/> structures that define a parallelogram.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="destPoints"/> is <see langword="null" />.</exception>
	/// <exception cref="ArgumentException">The number of points is not 3 or 4.</exception>
	public void DrawImage(
		Image image,
		PointF[] destPoints)
	{
		Arguments.ThrowIfNull(image);

		this.DrawImage(image, destPoints, new RectangleF(0, 0, image.Width, image.Height), GraphicsUnit.Pixel);
	}

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image"/> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="destPoints">Array of three <see cref="PointF"/> structures that define a parallelogram.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="destPoints"/> is <see langword="null" />.</exception>
	/// <exception cref="ArgumentException">The number of points is not 3 or 4.</exception>
	public void DrawImage(
		Image image,
		Point[] destPoints)
	{
		Arguments.ThrowIfNull(image);

		this.DrawImage(image, destPoints, new Rectangle(0, 0, image.Width, image.Height), GraphicsUnit.Pixel);
	}

	/// <summary>
	/// Draws a portion of an image at a specified location.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the drawn image.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the drawn image.</param>
	/// <param name="srcRect"><see cref="RectangleF" /> structure that specifies the portion of the <paramref name="image" /> object to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit" /> enumeration that specifies the units of measure used by the <paramref name="srcRect" /> parameter.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	public void DrawImage(
		Image image,
		float x,
		float y,
		RectangleF srcRect,
		GraphicsUnit srcUnit)
	{
		Arguments.ThrowIfNull(image);

		// Like GDI+, the destination size is the size of the source rectangle at the resolution of this Graphics.
		RectangleF src = ConvertSrcToPixelRect(srcRect, srcUnit, image);
		SizeF size = this.GetNaturalSize(image, src.Width, src.Height);
		this.DrawImageCore(image, new RectangleF(x, y, size.Width, size.Height), src, null);
	}

	/// <summary>
	/// Draws a portion of an image at a specified location.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the drawn image.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the drawn image.</param>
	/// <param name="srcRect"><see cref="RectangleF" /> structure that specifies the portion of the <paramref name="image" /> object to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit" /> enumeration that specifies the units of measure used by the <paramref name="srcRect" /> parameter.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	public void DrawImage(
		Image image,
		int x,
		int y,
		Rectangle srcRect,
		GraphicsUnit srcUnit)
		=> this.DrawImage(image, (float)x, (float)y, (RectangleF)srcRect, srcUnit);

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image" /> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="destRect"><see cref="RectangleF" /> structure that specifies the location and size of the drawn image. The image is scaled to fit the rectangle.</param>
	/// <param name="srcRect"><see cref="RectangleF" /> structure that specifies the portion of the <paramref name="image" /> object to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit" /> enumeration that specifies the units of measure used by the <paramref name="srcRect" /> parameter.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	public void DrawImage(
		Image image,
		RectangleF destRect,
		RectangleF srcRect,
		GraphicsUnit srcUnit)
	{
		Arguments.ThrowIfNull(image);

		this.DrawImageCore(image, destRect, ConvertSrcToPixelRect(srcRect, srcUnit, image), null);
	}

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image" /> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="destRect"><see cref="Rectangle" /> structure that specifies the location and size of the drawn image. The image is scaled to fit the rectangle.</param>
	/// <param name="srcRect"><see cref="Rectangle" /> structure that specifies the portion of the <paramref name="image" /> object to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit" /> enumeration that specifies the units of measure used by the <paramref name="srcRect" /> parameter.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	public void DrawImage(
		Image image,
		Rectangle destRect,
		Rectangle srcRect,
		GraphicsUnit srcUnit)
		=> this.DrawImage(image, (RectangleF)destRect, (RectangleF)srcRect, srcUnit);

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image"/> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="destPoints">Array of three <see cref="PointF"/> structures that define a parallelogram.</param>
	/// <param name="srcRect"><see cref="Rectangle"/> structure that specifies the portion of the <paramref name="image"/> object to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit" /> enumeration that specifies the units of measure used to determine the source rectangle.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	public void DrawImage(
		Image image,
		PointF[] destPoints,
		RectangleF srcRect,
		GraphicsUnit srcUnit)
		=> this.DrawImage(image, destPoints, srcRect, srcUnit, null);

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image"/> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="destPoints">Array of three <see cref="PointF"/> structures that define a parallelogram.</param>
	/// <param name="srcRect"><see cref="Rectangle"/> structure that specifies the portion of the <paramref name="image"/> object to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit" /> enumeration that specifies the units of measure used to determine the source rectangle.</param>
	/// <param name="imageAttr"><see cref="ImageAttributes" /> that specifies recoloring and gamma information for the <paramref name="image" /> object.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	public void DrawImage(
		Image image,
		PointF[] destPoints,
		RectangleF srcRect,
		GraphicsUnit srcUnit,
		ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(image);
		Arguments.ThrowIfNull(destPoints);

		if (destPoints.Length != 3)
		{
			throw new ArgumentException("Invalid number of points. Must be 3 or 4.", nameof(destPoints));
		}

		// destPoints[0], [1] and [2] receive the upper-left, upper-right and lower-left corners of the source rectangle.
		this.DrawImageCore(image, destPoints[0], destPoints[1], destPoints[2], ConvertSrcToPixelRect(srcRect, srcUnit, image), imageAttr);
	}

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image"/> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="destPoints">Array of three <see cref="Point"/> structures that define a parallelogram.</param>
	/// <param name="srcRect"><see cref="Rectangle"/> structure that specifies the portion of the <paramref name="image"/> object to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit" /> enumeration that specifies the units of measure used to determine the source rectangle.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="destPoints"/> is <see langword="null" />.</exception>
	/// <exception cref="ArgumentException">The number of points is not 3 or 4.</exception>
	public void DrawImage(
		Image image,
		Point[] destPoints,
		Rectangle srcRect,
		GraphicsUnit srcUnit)
		=> this.DrawImage(image, destPoints, srcRect, srcUnit, null);

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image"/> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="destPoints">Array of three <see cref="Point"/> structures that define a parallelogram.</param>
	/// <param name="srcRect"><see cref="Rectangle"/> structure that specifies the portion of the <paramref name="image"/> object to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit" /> enumeration that specifies the units of measure used to determine the source rectangle.</param>
	/// <param name="imageAttr"><see cref="ImageAttributes" /> that specifies recoloring and gamma information for the <paramref name="image" /> object.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="destPoints"/> is <see langword="null" />.</exception>
	/// <exception cref="ArgumentException">The number of points is not 3 or 4.</exception>
	public void DrawImage(
		Image image,
		Point[] destPoints,
		Rectangle srcRect,
		GraphicsUnit srcUnit,
		ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(destPoints);

		if (destPoints.Length != 3)
		{
			throw new ArgumentException("Invalid number of points. Must be 3 or 4.", nameof(destPoints));
		}

		this.DrawImage(image, new PointF[] { destPoints[0], destPoints[1], destPoints[2] }, (RectangleF)srcRect, srcUnit, imageAttr);
	}

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image" /> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="destRect"><see cref="Rectangle" /> structure that specifies the location and size of the drawn image. The image is scaled to fit the rectangle.</param>
	/// <param name="srcX">The x-coordinate of the upper-left corner of the portion of the source image to draw.</param>
	/// <param name="srcY">The y-coordinate of the upper-left corner of the portion of the source image to draw.</param>
	/// <param name="srcWidth">Width of the portion of the source image to draw.</param>
	/// <param name="srcHeight">Height of the portion of the source image to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit" /> enumeration that specifies the units of measure used to determine the source rectangle.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	public void DrawImage(
		Image image,
		Rectangle destRect,
		float srcX,
		float srcY,
		float srcWidth,
		float srcHeight,
		GraphicsUnit srcUnit)
		=> this.DrawImage(image, destRect, srcX, srcY, srcWidth, srcHeight, srcUnit, null);

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image" /> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="destRect"><see cref="Rectangle" /> structure that specifies the location and size of the drawn image. The image is scaled to fit the rectangle.</param>
	/// <param name="srcX">The x-coordinate of the upper-left corner of the portion of the source image to draw.</param>
	/// <param name="srcY">The y-coordinate of the upper-left corner of the portion of the source image to draw.</param>
	/// <param name="srcWidth">Width of the portion of the source image to draw.</param>
	/// <param name="srcHeight">Height of the portion of the source image to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit" /> enumeration that specifies the units of measure used to determine the source rectangle.</param>
	/// <param name="imageAttr"><see cref="ImageAttributes" /> that specifies recoloring and gamma information for the <paramref name="image" /> object.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	public void DrawImage(
		Image image,
		Rectangle destRect,
		float srcX,
		float srcY,
		float srcWidth,
		float srcHeight,
		GraphicsUnit srcUnit,
		ImageAttributes? imageAttr)
	{
		Arguments.ThrowIfNull(image);

		RectangleF src = ConvertSrcToPixelRect(new RectangleF(srcX, srcY, srcWidth, srcHeight), srcUnit, image);
		this.DrawImageCore(image, destRect, src, imageAttr);
	}

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image" /> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="destRect"><see cref="Rectangle" /> structure that specifies the location and size of the drawn image. The image is scaled to fit the rectangle.</param>
	/// <param name="srcX">The x-coordinate of the upper-left corner of the portion of the source image to draw.</param>
	/// <param name="srcY">The y-coordinate of the upper-left corner of the portion of the source image to draw.</param>
	/// <param name="srcWidth">Width of the portion of the source image to draw.</param>
	/// <param name="srcHeight">Height of the portion of the source image to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit" /> enumeration that specifies the units of measure used to determine the source rectangle.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	public void DrawImage(
		Image image,
		Rectangle destRect,
		int srcX,
		int srcY,
		int srcWidth,
		int srcHeight,
		GraphicsUnit srcUnit)
		=> this.DrawImage(image, destRect, srcX, srcY, srcWidth, srcHeight, srcUnit, null);

	/// <summary>
	/// Draws the specified portion of the specified <see cref="Image" /> at the specified location and with the specified size.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="destRect"><see cref="Rectangle" /> structure that specifies the location and size of the drawn image. The image is scaled to fit the rectangle.</param>
	/// <param name="srcX">The x-coordinate of the upper-left corner of the portion of the source image to draw.</param>
	/// <param name="srcY">The y-coordinate of the upper-left corner of the portion of the source image to draw.</param>
	/// <param name="srcWidth">Width of the portion of the source image to draw.</param>
	/// <param name="srcHeight">Height of the portion of the source image to draw.</param>
	/// <param name="srcUnit">Member of the <see cref="GraphicsUnit" /> enumeration that specifies the units of measure used to determine the source rectangle.</param>
	/// <param name="imageAttr"><see cref="ImageAttributes" /> that specifies recoloring and gamma information for the <paramref name="image" /> object.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image" /> is <see langword="null" />.</exception>
	public void DrawImage(
		Image image,
		Rectangle destRect,
		int srcX,
		int srcY,
		int srcWidth,
		int srcHeight,
		GraphicsUnit srcUnit,
		ImageAttributes? imageAttr)
		=> this.DrawImage(image, destRect, (float)srcX, srcY, srcWidth, srcHeight, srcUnit, imageAttr);

#if NET
	/// <summary>Draws a <see cref="CachedBitmap"/> at a position, one image pixel per device pixel.</summary>
	/// <param name="cachedBitmap">The cached bitmap.</param>
	/// <param name="x">The left of the image.</param>
	/// <param name="y">The top of the image.</param>
	/// <exception cref="ArgumentNullException"><paramref name="cachedBitmap"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="cachedBitmap"/> is disposed.</exception>
	/// <exception cref="InvalidOperationException">
	/// The transformation from world to device coordinates is not a translation (GDI+ draws cached bitmaps only so).
	/// </exception>
	// GDI+ parity: unverified (the error GDI+ gives for a scaled page unit).
	public void DrawCachedBitmap(CachedBitmap cachedBitmap, int x, int y)
	{
		Arguments.ThrowIfNull(cachedBitmap);
		this.ThrowIfDisposed();
		Bitmap bitmap = cachedBitmap.Bitmap ?? throw new ArgumentException("Parameter is not valid.", nameof(cachedBitmap));
		Matrix3x2 m = this.GetWorldToDevice();
		if (m.M11 != 1F || m.M22 != 1F || m.M12 != 0F || m.M21 != 0F)
		{
			throw new InvalidOperationException("Object is currently in use elsewhere.");
		}

		this.DrawImage(bitmap, new Rectangle(x, y, bitmap.Width, bitmap.Height), 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel);
	}
#endif

	/// <summary>
	/// Draws the specified image using its original physical size at the location specified by a coordinate pair.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the drawn image.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the drawn image.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/></exception>
	public void DrawImageUnscaled(Image image, int x, int y)
		=> this.DrawImage(image, x, y);

	/// <summary>
	/// Draws a specified image using its original physical size at a specified location.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="x">The x-coordinate of the upper-left corner of the drawn image.</param>
	/// <param name="y">The y-coordinate of the upper-left corner of the drawn image.</param>
	/// <param name="width">Not used.</param>
	/// <param name="height">Not used</param>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/></exception>
	public void DrawImageUnscaled(Image image, int x, int y, int width, int height)
		=> this.DrawImageUnscaled(image, x, y);

	/// <summary>
	/// Draws a specified image using its original physical size at a specified location.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="point"><see cref="Point"/> structure that specifies the upper-left corner of the drawn image.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/></exception>
	public void DrawImageUnscaled(Image image, Point point)
		=> this.DrawImageUnscaled(image, point.X, point.Y);

	/// <summary>
	/// Draws a specified image using its original physical size at a specified location.
	/// </summary>
	/// <param name="image"><see cref="Image" /> to draw.</param>
	/// <param name="rect">
	/// <see cref="Rectangle"/> that specifies the upper-left corner of the drawn image. The X and Y properties of the
	/// rectangle specify the upper-left corner. The Width and Height properties are ignored.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/></exception>
	public void DrawImageUnscaled(Image image, Rectangle rect)
		=> this.DrawImageUnscaled(image, rect.X, rect.Y);

	/// <summary>
	/// Draws the specified image without scaling and clips it, if necessary, to fit in the specified rectangle.
	/// </summary>
	/// <param name="image">The <see cref="Image" /> to draw</param>
	/// <param name="rect">The <see cref="Rectangle"/> in which to draw the image.</param>
	/// <exception cref="ArgumentException"><paramref name="image"/> is <see langword="null"/>.</exception>
	public void DrawImageUnscaledAndClipped(Image image, Rectangle rect)
	{
		Arguments.ThrowIfNull(image);

		// Same as System.Drawing: the top-left part of the image that fits the rectangle is drawn into the rectangle.
		int width = Math.Min(rect.Width, image.Width);
		int height = Math.Min(rect.Height, image.Height);
		this.DrawImage(image, rect, 0, 0, width, height, GraphicsUnit.Pixel);
	}

	/// <summary>
	/// Converts a source rectangle specified in an arbitrary <see cref="GraphicsUnit"/> into
	/// source-pixel coordinates using the image's DPI.
	/// </summary>
	/// <param name="srcRect">The source rectangle in <paramref name="unit"/>.</param>
	/// <param name="unit">The unit of measure of <paramref name="srcRect"/>.</param>
	/// <param name="image">The source image.</param>
	/// <returns>The source rectangle in (fractional) source pixels.</returns>
	/// <remarks>
	/// Conversion uses only the image DPI. The destination <see cref="Graphics"/> DPI or page unit
	/// must not be involved. Like GDI+, the rectangle is not rounded: the image is resampled.
	/// </remarks>
	private static RectangleF ConvertSrcToPixelRect(RectangleF srcRect, GraphicsUnit unit, Image image)
	{
		if (unit == GraphicsUnit.Pixel)
		{
			return srcRect;
		}

		float dpiX = image.HorizontalResolution;
		float dpiY = image.VerticalResolution;
		return new RectangleF(
			GraphicsUnitConverter.Convert(unit, GraphicsUnit.Pixel, srcRect.X, dpiX, GraphicsType.Screen),
			GraphicsUnitConverter.Convert(unit, GraphicsUnit.Pixel, srcRect.Y, dpiY, GraphicsType.Screen),
			GraphicsUnitConverter.Convert(unit, GraphicsUnit.Pixel, srcRect.Width, dpiX, GraphicsType.Screen),
			GraphicsUnitConverter.Convert(unit, GraphicsUnit.Pixel, srcRect.Height, dpiY, GraphicsType.Screen));
	}

	/// <summary>
	/// Returns the size of the image at the resolution of this <see cref="Graphics"/>.
	/// The DrawImage method draws an image using its physical size, so the image will have its correct
	/// size in inches regardless of the resolution (dots per inch) of the display device. For example, suppose
	/// an image has a pixel width of 216 and a horizontal resolution of 72 dots per inch.
	/// If you call DrawImage to draw that image on a device that has a resolution of 96 dots per inch,
	/// the pixel width of the rendered image will be (216/72)*96 = 288.
	/// </summary>
	/// <param name="image">The source image.</param>
	/// <returns>
	/// The size of the image in pixels, based on the current resolution of the graphics object.
	/// </returns>
	private SizeF GetDpiAwareImageSize(Image image) => this.GetNaturalSize(image, image.Width, image.Height);

	/// <summary>
	/// Returns the size, in world units, at which GDI+ draws <paramref name="width"/> x <paramref name="height"/>
	/// pixels of <paramref name="image"/> when no destination size is given: the physical size of those pixels (at
	/// the image's resolution) in device pixels of this Graphics, converted to page units by the page unit and scale
	/// (GDI+ goldens drawimage/pageunit-mm).
	/// </summary>
	/// <param name="image">The image.</param>
	/// <param name="width">The width in image pixels.</param>
	/// <param name="height">The height in image pixels.</param>
	/// <returns>The size in world units.</returns>
	internal SizeF GetNaturalSize(Image image, float width, float height)
	{
		Vector2 page = this.GetPageScale();
		return new(
			width * this.DpiX / image.HorizontalResolution / page.X,
			height * this.DpiY / image.VerticalResolution / page.Y);
	}

	/// <summary>
	/// Draws the <paramref name="srcRect"/> portion of the image into the destination rectangle.
	/// </summary>
	/// <param name="image">The image to draw.</param>
	/// <param name="destRect">The destination rectangle in world coordinates.</param>
	/// <param name="srcRect">The source rectangle in source pixels.</param>
	/// <param name="imageAttr">The optional image attributes.</param>
	private void DrawImageCore(Image image, RectangleF destRect, RectangleF srcRect, ImageAttributes? imageAttr)
		=> this.DrawImageCore(
			image,
			destRect.Location,
			new PointF(destRect.Right, destRect.Top),
			new PointF(destRect.Left, destRect.Bottom),
			srcRect,
			imageAttr);

	/// <summary>
	/// Draws the <paramref name="srcRect"/> portion of the image into the parallelogram defined by three points
	/// in world coordinates. The whole result is mapped to the device by the world transformation.
	/// </summary>
	/// <param name="image">The image to draw.</param>
	/// <param name="upperLeft">The destination of the upper-left corner of the source rectangle.</param>
	/// <param name="upperRight">The destination of the upper-right corner of the source rectangle.</param>
	/// <param name="lowerLeft">The destination of the lower-left corner of the source rectangle.</param>
	/// <param name="srcRect">The source rectangle in source pixels.</param>
	/// <param name="imageAttr">The optional image attributes.</param>
	/// <remarks>
	/// The image is resampled by the engine's <see cref="ImageSampler"/> per <see cref="InterpolationMode"/> and
	/// <see cref="PixelOffsetMode"/>, with the GDI+ pixel-centre rules. Samples outside the source rectangle follow
	/// the wrap mode of <paramref name="imageAttr"/>; without attributes they are transparent, like GDI+
	/// (WrapModeClamp). The parallelogram is then filled by the engine's compositor (<c>FillPolygon</c>), with the
	/// clip and compositing mode like any fill.
	/// A <see cref="Metafile"/> is played as vectors (see <see cref="DrawMetafile"/>); with image attributes it is
	/// rasterized at its size in pixels first and the attributes apply to that raster. An
	/// <see cref="Svg.SvgImage"/> is rendered as vectors (see <see cref="DrawSvgImage"/>).
	/// </remarks>
	private void DrawImageCore(Image image, PointF upperLeft, PointF upperRight, PointF lowerLeft, RectangleF srcRect, ImageAttributes? imageAttr)
	{
		this.ThrowIfDisposed();
		if (this.recorder is { } recorder && !(imageAttr == null && (image is Pdf.PdfImage || (recorder.PlaysVectorImages && image is Metafile or Svg.SvgImage))))
		{
			// Every image is recorded as an image object: bitmaps (and SVG images, by their raster) as PNG, metafiles as
			// they are.
			if (srcRect.Width != 0 && srcRect.Height != 0)
			{
				recorder.DrawImage(this, image, upperLeft, upperRight, lowerLeft, srcRect, imageAttr);
			}

			return;
		}

		if (image is Svg.SvgImage svg && this.DrawSvgImage(svg, upperLeft, upperRight, lowerLeft, srcRect, imageAttr))
		{
			return;
		}

		if (image is Pdf.PdfImage pdf && this.DrawPdfImage(pdf, upperLeft, upperRight, lowerLeft, srcRect, imageAttr))
		{
			return;
		}

		bool playMetafile = image is Metafile && imageAttr == null;

		// A JPEG not decoded yet is decoded below, at full size or reduced when this draw reduces it enough.
		bool pending = !playMetafile && image.IsDecodePending();
		PixelBuffer? source = playMetafile || pending ? null : image.Raster;
		if (srcRect.Width == 0 || srcRect.Height == 0)
		{
			return;
		}

		if (!this.TryGetSourceToDevice(upperLeft, upperRight, lowerLeft, srcRect, out Matrix3x2 sourceToDevice, out Matrix3x2 deviceToSource))
		{
			return;
		}

		// A metafile is played as vectors. With image attributes, its raster is drawn like a bitmap's (below).
		if (playMetafile)
		{
			this.DrawMetafile((Metafile)image, sourceToDevice, srcRect);
			return;
		}

		InterpolationKind interpolation = this.InterpolationMode == InterpolationMode.Invalid
			? InterpolationKind.Default
			: (InterpolationKind)this.InterpolationMode;

		// The pixel-centre convention of DrawImage (ImagePixelConvention): GDI+ samples the source and the device at
		// the pixel offset mode's centres and does not antialias the image edges; the legacy convention puts both at
		// +0.5 and antialiases the edges (except with nearest neighbour interpolation).
		bool gdiplus = this.ImagePixelConvention == ImagePixelConvention.GdiPlus;
		float pixelCenter = gdiplus ? RasterSettings.PixelCenter((Engine.Raster.PixelOffsetMode)this.PixelOffsetMode) : 0.5F;
		bool halfPixel = pixelCenter != 0F;
		ColorTransform? adjuster = imageAttr?.GetColorAdjuster(ColorAdjustType.Bitmap);

		// Reduced decode: a high-quality filter that shrinks the image enough averages boxes of texels anyway, so a
		// JPEG not decoded yet is decoded at 1/2, 1/4 or 1/8 scale (each texel the mean of the full-size ones) and
		// resampled from there. Colour adjustments are not linear, so they always see the full-size texels.
		RectangleF sampleRect = srcRect;
		Matrix3x2 sampleTransform = deviceToSource;
		if (source == null)
		{
			int factor = adjuster == null ? ImageSampler.ReducedSourceScale(deviceToSource, interpolation) : 1;
			if (factor > 1 && image.GetReducedRaster(factor) is PixelBuffer reduced)
			{
				source = reduced;
				sampleTransform = deviceToSource * ImageSampler.ReducedSourceTransform(factor, halfPixel);
				sampleRect = new RectangleF(srcRect.X / factor, srcRect.Y / factor, srcRect.Width / factor, srcRect.Height / factor);
			}
			else
			{
				source = image.Raster;
			}
		}

		// An unscaled image at whole pixels with integer source coordinates is a copy in every convention (never a
		// reduced source: those are drawn reduced at least 8 times). With image attributes too, when the source
		// rectangle lies inside the image (the wrap mode then reads nothing): each row is converted and colour-adjusted
		// as the sampler would convert its texels, without the adjusted copy of the source and without resampling.
		if (this.TryDrawImageCopy(source, srcRect, sourceToDevice, adjuster, inside: imageAttr != null))
		{
			return;
		}

		// The destination parallelogram on the device.
		PointF[] corners =
		[
			ToPoint(Vector2.Transform(new Vector2(srcRect.Left, srcRect.Top), sourceToDevice)),
			ToPoint(Vector2.Transform(new Vector2(srcRect.Right, srcRect.Top), sourceToDevice)),
			ToPoint(Vector2.Transform(new Vector2(srcRect.Right, srcRect.Bottom), sourceToDevice)),
			ToPoint(Vector2.Transform(new Vector2(srcRect.Left, srcRect.Bottom), sourceToDevice)),
		];

		bool antialiasEdges = !gdiplus && this.InterpolationMode != InterpolationMode.NearestNeighbor;

		WrapModeKind wrap = (WrapModeKind)(imageAttr?.WrapMode ?? WrapMode.Clamp);
		uint border = unchecked((uint)(imageAttr?.WrapColor ?? Color.Empty).ToArgb());

		// Colour adjustments apply to the source texels before resampling.
		if (adjuster != null)
		{
			(source, sampleRect) = AdjustedSource(source, srcRect, adjuster);
			sampleTransform = deviceToSource * Matrix3x2.CreateTranslation(-srcRect.X + sampleRect.X, -srcRect.Y + sampleRect.Y);
		}

		// Fill the parallelogram with the resampled image, using the clip and compositing mode like any fill.
		Compositor compositor = this.GetCompositor(pixelCenter, ShapeEffects.Blending);
		KeepSource(compositor, source, Math.Abs(sampleRect.Width * sampleRect.Height));
		using ImageSampler sampler = new(source, sampleRect, sampleTransform, interpolation, halfPixel, wrap, border, snapshot: ReferenceEquals(source, compositor.Target), remote: compositor.Canvas is PictureCanvas && !ReferenceEquals(source, compositor.Target));
		Polygon polygon = new(FillRule.NonZero);
		polygon.Contours.Add(corners);
		compositor.FillPolygon(polygon, sampler, antialiasEdges, pixelCenter, this.Acceleration);
	}

	/// <summary>
	/// Returns the mapping of source pixels to device pixels for drawing the <paramref name="srcRect"/> portion of an
	/// image into the parallelogram defined by three points in world coordinates.
	/// </summary>
	/// <param name="upperLeft">The destination of the upper-left corner of the source rectangle.</param>
	/// <param name="upperRight">The destination of the upper-right corner of the source rectangle.</param>
	/// <param name="lowerLeft">The destination of the lower-left corner of the source rectangle.</param>
	/// <param name="srcRect">The source rectangle in source pixels; its width and height are not 0.</param>
	/// <param name="sourceToDevice">The mapping of source pixels to device pixels.</param>
	/// <param name="deviceToSource">The inverse mapping.</param>
	/// <returns><see langword="false"/> when the mapping is not finite or degenerate (nothing is drawn).</returns>
	private bool TryGetSourceToDevice(PointF upperLeft, PointF upperRight, PointF lowerLeft, RectangleF srcRect, out Matrix3x2 sourceToDevice, out Matrix3x2 deviceToSource)
	{
		// Map source pixel coordinates to world coordinates.
		float m11 = (upperRight.X - upperLeft.X) / srcRect.Width;
		float m12 = (upperRight.Y - upperLeft.Y) / srcRect.Width;
		float m21 = (lowerLeft.X - upperLeft.X) / srcRect.Height;
		float m22 = (lowerLeft.Y - upperLeft.Y) / srcRect.Height;
		Matrix3x2 sourceToWorld = new(
			m11,
			m12,
			m21,
			m22,
			upperLeft.X - (srcRect.X * m11) - (srcRect.Y * m21),
			upperLeft.Y - (srcRect.X * m12) - (srcRect.Y * m22));

		// Then map the world coordinates to the device.
		sourceToDevice = sourceToWorld * this.GetWorldToDevice();
		deviceToSource = default;
		return IsFinite(sourceToDevice)
			&& !IsDegenerate(sourceToDevice)
			&& Matrix3x2.Invert(sourceToDevice, out deviceToSource)
			&& IsFinite(deviceToSource);
	}

	/// <summary>
	/// Plays the <paramref name="srcRect"/> portion of a metafile, whose frame spans the source rectangle
	/// (0, 0, Width, Height) in source pixels, into the destination mapped by <paramref name="sourceToDevice"/>.
	/// </summary>
	/// <param name="metafile">The metafile.</param>
	/// <param name="sourceToDevice">The mapping from source pixels to device pixels (world and page transformations).</param>
	/// <param name="srcRect">The source rectangle in source pixels. Only this part of the frame is drawn.</param>
	/// <remarks>
	/// The graphics state is saved; the page and container transformations are folded into the world transformation
	/// (the players treat the world transformation as the mapping to device pixels, which the raster operations need),
	/// the clip
	/// is intersected with the source rectangle (so with the destination parallelogram on the device), the records
	/// are played and the state is restored.
	/// </remarks>
	private void DrawMetafile(Metafile metafile, Matrix3x2 sourceToDevice, RectangleF srcRect)
	{
		GraphicsState state = this.Save();
		try
		{
			this.SetMetafileTarget(sourceToDevice, srcRect);
			metafile.Play(this, new RectangleF(0, 0, metafile.Width, metafile.Height));
		}
		finally
		{
			this.Restore(state);
		}
	}

	/// <summary>
	/// Sets the state a metafile is played with (the caller saves and restores the state): the page transformation
	/// folded into the world transformation <paramref name="sourceToDevice"/> and the clip intersected with the source
	/// rectangle.
	/// </summary>
	/// <param name="sourceToDevice">The mapping from source pixels to device pixels.</param>
	/// <param name="srcRect">The source rectangle in source pixels.</param>
	private void SetMetafileTarget(Matrix3x2 sourceToDevice, RectangleF srcRect)
	{
		this.PageUnit = GraphicsUnit.Pixel;
		this.PageScale = 1F;

		// sourceToDevice already contains the transformation of the enclosing containers.
		this.ContainerTransform = Matrix3x2.Identity;
		this.TransformElementsCore = sourceToDevice;
		this.IntersectClip(RectangleF.FromLTRB(
			Math.Min(srcRect.Left, srcRect.Right),
			Math.Min(srcRect.Top, srcRect.Bottom),
			Math.Max(srcRect.Left, srcRect.Right),
			Math.Max(srcRect.Top, srcRect.Bottom)));
	}

	private static (PixelBuffer Source, RectangleF Rect) AdjustedSource(PixelBuffer source, RectangleF srcRect, ColorTransform adjuster)
	{
		RectangleF r = RectangleF.FromLTRB(
			Math.Min(srcRect.Left, srcRect.Right),
			Math.Min(srcRect.Top, srcRect.Bottom),
			Math.Max(srcRect.Left, srcRect.Right),
			Math.Max(srcRect.Top, srcRect.Bottom));
		Rectangle texels = Rectangle.Intersect(
			Rectangle.FromLTRB((int)MathF.Floor(r.Left), (int)MathF.Floor(r.Top), (int)MathF.Ceiling(r.Right), (int)MathF.Ceiling(r.Bottom)),
			new Rectangle(0, 0, source.Width, source.Height));
		if (texels.Width <= 0 || texels.Height <= 0)
		{
			return (source, srcRect);
		}

		PixelBuffer adjusted = new(texels.Width, texels.Height, PixelLayout.Format32bppArgb);
		for (int y = 0; y < texels.Height; y++)
		{
			Span<uint> row = MemoryMarshal.Cast<byte, uint>(adjusted.Row(y));
			PixelConverter.ToArgb(source.Layout, source.Row(texels.Y + y), texels.X, source.PaletteSpan, row);
			adjuster.Apply(row);
		}

		return (adjusted, new RectangleF(srcRect.X - texels.X, srcRect.Y - texels.Y, srcRect.Width, srcRect.Height));
	}

	/// <summary>
	/// Draws an image that is neither scaled nor rotated and lands on whole pixels as a blend of its pixels (no
	/// resampling, no rasterization): the result of every interpolation mode and pixel offset convention.
	/// </summary>
	/// <param name="source">The source pixels.</param>
	/// <param name="srcRect">The source rectangle in source pixels.</param>
	/// <param name="sourceToDevice">The mapping of source pixels to device pixels.</param>
	/// <param name="adjuster">The colour adjustment of the image attributes, or null.</param>
	/// <param name="inside">
	/// True when image attributes are set: only a source rectangle inside the image, of a source that is not the
	/// drawing target, is drawn this way (the sampler handles the wrap mode and the snapshot otherwise).
	/// </param>
	/// <returns><see langword="true"/> when the image was drawn.</returns>
	private bool TryDrawImageCopy(PixelBuffer source, RectangleF srcRect, in Matrix3x2 sourceToDevice, ColorTransform? adjuster = null, bool inside = false)
	{
		if (sourceToDevice.M11 != 1F || sourceToDevice.M22 != 1F || sourceToDevice.M12 != 0F || sourceToDevice.M21 != 0F
			|| srcRect.X != MathF.Floor(srcRect.X) || srcRect.Y != MathF.Floor(srcRect.Y)
			|| srcRect.Width != MathF.Floor(srcRect.Width) || srcRect.Height != MathF.Floor(srcRect.Height)
			|| srcRect.Width <= 0 || srcRect.Height <= 0
			|| sourceToDevice.M31 != MathF.Floor(sourceToDevice.M31) || sourceToDevice.M32 != MathF.Floor(sourceToDevice.M32)
			|| Math.Abs(sourceToDevice.M31) > 1 << 24 || Math.Abs(sourceToDevice.M32) > 1 << 24)
		{
			return false;
		}

		// Only the source pixels inside the image: outside, Clamp reads transparent (nothing to draw over).
		Rectangle whole = new((int)srcRect.X, (int)srcRect.Y, (int)srcRect.Width, (int)srcRect.Height);
		Rectangle src = Rectangle.Intersect(whole, new Rectangle(0, 0, source.Width, source.Height));
		if (inside && src != whole)
		{
			return false;
		}

		if (src.Width <= 0 || src.Height <= 0)
		{
			return true;
		}

		int dx = (int)sourceToDevice.M31, dy = (int)sourceToDevice.M32;
		Compositor compositor = this.GetCompositor(this.FillPixelCenter, ShapeEffects.Blending);
		if (inside && ReferenceEquals(source, compositor.Target))
		{
			return false;
		}

		KeepSource(compositor, source, src.Width * (long)src.Height);
		CopyPaint paint = this.copyPaint ??= new CopyPaint();
		paint.Set(source, dx, dy, adjuster);
		compositor.SetSource(paint);
		compositor.FillRectangle(new Rectangle(src.X + dx, src.Y + dy, src.Width, src.Height));
		paint.Set(null, 0, 0, null);
		return true;
	}

	/// <summary>Lets the GPU package keep the pixels of an image that it draws.</summary>
	private static void KeepSource(Compositor compositor, PixelBuffer source, float texels)
	{
		if (compositor.Canvas is PictureCanvas && source.Remote is null && !ReferenceEquals(source, compositor.Target))
		{
			Engine.PixelAccelerator.Current?.KeepSource(source, (long)texels);
		}
	}

	private static PointF ToPoint(Vector2 point) => new(point.X, point.Y);

	/// <summary>
	/// Returns the mapping from source pixels to world coordinates that puts the corners of
	/// <paramref name="srcRect"/> on the destination parallelogram.
	/// </summary>
	/// <param name="upperLeft">The destination of the upper-left corner of the source rectangle.</param>
	/// <param name="upperRight">The destination of the upper-right corner of the source rectangle.</param>
	/// <param name="lowerLeft">The destination of the lower-left corner of the source rectangle.</param>
	/// <param name="srcRect">The source rectangle; its width and height are not 0.</param>
	/// <returns>The mapping.</returns>
	private static Matrix3x2 SourceToWorld(PointF upperLeft, PointF upperRight, PointF lowerLeft, RectangleF srcRect)
	{
		float m11 = (upperRight.X - upperLeft.X) / srcRect.Width;
		float m12 = (upperRight.Y - upperLeft.Y) / srcRect.Width;
		float m21 = (lowerLeft.X - upperLeft.X) / srcRect.Height;
		float m22 = (lowerLeft.Y - upperLeft.Y) / srcRect.Height;
		return new(
			m11,
			m12,
			m21,
			m22,
			upperLeft.X - (srcRect.X * m11) - (srcRect.Y * m21),
			upperLeft.Y - (srcRect.X * m12) - (srcRect.Y * m22));
	}

	private static bool IsFinite(Matrix3x2 m)
		=> MathCompat.IsFinite(m.M11) && MathCompat.IsFinite(m.M12)
		&& MathCompat.IsFinite(m.M21) && MathCompat.IsFinite(m.M22)
		&& MathCompat.IsFinite(m.M31) && MathCompat.IsFinite(m.M32);

	/// <summary>
	/// Whether a mapping flattens an image to a line or a point: an axis of length 0, or two parallel axes.
	/// </summary>
	/// <param name="m">The mapping.</param>
	/// <returns><see langword="true"/> when the mapping is degenerate.</returns>
	/// <remarks>
	/// The determinant is compared with the lengths of the axes, not with a constant: it is the product of the two
	/// scales, so an image reduced a thousand times or more in both directions has a tiny one and is still drawn.
	/// </remarks>
	private static bool IsDegenerate(Matrix3x2 m)
	{
		double determinant = ((double)m.M11 * m.M22) - ((double)m.M12 * m.M21);
		double x = ((double)m.M11 * m.M11) + ((double)m.M12 * m.M12);
		double y = ((double)m.M21 * m.M21) + ((double)m.M22 * m.M22);
		return !(determinant * determinant > 1E-12 * x * y);
	}

	/// <summary>
	/// The pixels of an image offset by whole pixels, as premultiplied ARGB, colour-adjusted when image attributes
	/// adjust colours (DrawImage without scaling).
	/// </summary>
	private sealed class CopyPaint : IBlendingPaintSource, ICopyPaintSource
	{
		private PixelBuffer? source;
		private ColorTransform? adjuster;
		private int dx;
		private int dy;

		public bool IsOpaque => this.source != null && this.adjuster == null && !PixelLayoutInfo.HasAlpha(this.source.Layout);

		public void Set(PixelBuffer? source, int dx, int dy, ColorTransform? adjuster)
		{
			this.source = source;
			this.adjuster = adjuster;
			this.dx = dx;
			this.dy = dy;
		}

		public bool TryGetSource(out PixelBuffer source, out int dx, out int dy)
		{
			source = this.source!;
			dx = this.dx;
			dy = this.dy;
			return this.source != null && this.adjuster == null;
		}

		public bool TryGetScaled(out PixelBuffer source, out int dx, out int dy, out Vector4 factors, out bool ofAlpha)
		{
			source = this.source!;
			dx = this.dx;
			dy = this.dy;
			factors = default;
			ofAlpha = false;
			return this.source != null && this.adjuster?.TryDescribe(out factors, out ofAlpha) == true;
		}

		public bool TryBlend(int x, int y, Span<uint> destination)
		{
#if NET
			// A layer with an opacity: blended without a copy of its colours.
			PixelBuffer s = this.source!;
			return this.adjuster is { } adjuster && s.Layout == PixelLayout.Format32bppPArgb
				&& adjuster.TryBlendPremultiplied(MemoryMarshal.Cast<byte, uint>(s.Row(y - this.dy)).Slice(x - this.dx, destination.Length), destination);
#else
			return false;
#endif
		}

		public void GetSpan(int x, int y, Span<uint> destination)
		{
			PixelBuffer s = this.source!;
			if (this.adjuster is { } adjuster)
			{
				adjuster.ToAdjustedPArgb(s.Layout, s.Row(y - this.dy), x - this.dx, s.PaletteSpan, destination);
			}
			else
			{
				PixelConverter.ToPArgb(s.Layout, s.Row(y - this.dy), x - this.dx, s.PaletteSpan, destination);
			}
		}
	}
}
