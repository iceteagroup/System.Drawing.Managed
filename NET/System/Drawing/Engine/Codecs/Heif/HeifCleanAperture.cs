// Copyright (c) Ice Tea Group LLC.

using System.Text;

namespace System.Drawing.Engine.Codecs.Heif;

/// <summary>A clean aperture (<c>clap</c>): a centered crop given as fractions.</summary>
internal readonly record struct HeifCleanAperture(
	uint WidthN, uint WidthD, uint HeightN, uint HeightD, int HorizontalOffsetN, uint HorizontalOffsetD, int VerticalOffsetN, uint VerticalOffsetD)
{
	/// <summary>Returns the crop rectangle in an image of a size, or null when it is not a whole-pixel crop inside it.</summary>
	/// <param name="size">The image size.</param>
	/// <returns>The rectangle.</returns>
	public Rectangle? Crop(Size size)
	{
		if (this.WidthD == 0 || this.HeightD == 0 || this.HorizontalOffsetD == 0 || this.VerticalOffsetD == 0)
		{
			return null;
		}

		// The aperture is centered at (width - 1) / 2 + horizontal offset (same vertically); its sizes must be whole.
		if (this.WidthN % this.WidthD != 0 || this.HeightN % this.HeightD != 0)
		{
			return null;
		}

		long w = this.WidthN / this.WidthD, h = this.HeightN / this.HeightD;

		// left = (size.Width - w) / 2 + offset, in exact fractions with the common denominator 2 * offsetD.
		long leftN = ((size.Width - w) * this.HorizontalOffsetD) + (2L * this.HorizontalOffsetN);
		long d = 2L * this.VerticalOffsetD;
		long topN = ((size.Height - h) * this.VerticalOffsetD) + (2L * this.VerticalOffsetN);
		long dx = 2L * this.HorizontalOffsetD;
		if (leftN % dx != 0 || topN % d != 0)
		{
			return null;
		}

		long left = leftN / dx, top = topN / d;
		return left < 0 || top < 0 || w <= 0 || h <= 0 || left + w > size.Width || top + h > size.Height
			? null
			: new Rectangle((int)left, (int)top, (int)w, (int)h);
	}
}
