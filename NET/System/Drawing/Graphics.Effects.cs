// Copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Effects;

namespace System.Drawing;

/// <summary>
/// <see cref="DrawImage(Image, Effect)"/>: images drawn with an effect (.NET 9 and later).
/// </summary>
public partial class Graphics
{
	/// <inheritdoc cref="DrawImage(Image, Effect, RectangleF, Matrix?, GraphicsUnit, ImageAttributes?)"/>
	public void DrawImage(Image image, Effect effect)
		=> this.DrawImage(image, effect, default, default, GraphicsUnit.Pixel, null);

	/// <summary>
	/// Draws a portion of an image after applying a specified effect.
	/// </summary>
	/// <param name="image"><see cref="Image"/> to be drawn.</param>
	/// <param name="effect">The effect to be applied when drawing.</param>
	/// <param name="srcRect">The portion of the image to be drawn. <see cref="RectangleF.Empty"/> draws the full image.</param>
	/// <param name="transform">The transform to apply to the <paramref name="srcRect"/> to determine the destination.</param>
	/// <param name="srcUnit">Unit of measure of the <paramref name="srcRect"/>.</param>
	/// <param name="imageAttr">Additional adjustments to be applied, if any.</param>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> or <paramref name="effect"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The portion of the image is copied into a 32bpp ARGB bitmap, the effect is applied to the copy and the copy is
	/// drawn onto the parallelogram that <paramref name="transform"/> maps <paramref name="srcRect"/> to (without a
	/// transform: <paramref name="srcRect"/> itself, in world units). A <see cref="BlurEffect"/> does not grow the
	/// image by its radius when drawn (GDI+ parity: unverified).
	/// </remarks>
	public void DrawImage(Image image, Effect effect, RectangleF srcRect = default, Matrix? transform = default, GraphicsUnit srcUnit = GraphicsUnit.Pixel, ImageAttributes? imageAttr = default)
	{
		Arguments.ThrowIfNull(image);
		Arguments.ThrowIfNull(effect);
		this.ThrowIfDisposed();

		RectangleF source = srcRect.IsEmpty ? new RectangleF(0, 0, image.Width, image.Height) : srcRect;
		float scaleX = srcUnit == GraphicsUnit.Pixel ? 1F : GraphicsUnitConverter.Convert(srcUnit, GraphicsUnit.Pixel, 1F, image.HorizontalResolution, GraphicsType.Screen);
		float scaleY = srcUnit == GraphicsUnit.Pixel ? 1F : GraphicsUnitConverter.Convert(srcUnit, GraphicsUnit.Pixel, 1F, image.VerticalResolution, GraphicsType.Screen);
		RectangleF pixels = new(source.X * scaleX, source.Y * scaleY, source.Width * scaleX, source.Height * scaleY);
		int width = Math.Max(1, (int)MathF.Ceiling(pixels.Width));
		int height = Math.Max(1, (int)MathF.Ceiling(pixels.Height));

		using Bitmap copy = new(width, height, PixelFormat.Format32bppArgb);
		copy.SetResolution(image.HorizontalResolution, image.VerticalResolution);
		using (Graphics g = FromImage(copy))
		{
			g.CompositingMode = CompositingMode.SourceCopy;
			g.DrawImage(image, new Rectangle(0, 0, width, height), pixels.X, pixels.Y, pixels.Width, pixels.Height, GraphicsUnit.Pixel);
		}

		copy.ApplyEffect(effect);

		PointF[] destination =
		[
			new(source.Left, source.Top),
			new(source.Right, source.Top),
			new(source.Left, source.Bottom),
		];
		transform?.TransformPoints(destination);
		this.DrawImage(copy, destination, new RectangleF(0, 0, width, height), GraphicsUnit.Pixel, imageAttr);
	}
}
#endif
