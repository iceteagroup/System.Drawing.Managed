// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Raster;

namespace System.Drawing;

/// <content>
/// The graphics of a band of a page (System.Drawing.Printing): it draws on a page of a given size whose rows
/// <c>top</c> to <c>top + band.Height</c> are the band bitmap. Device coordinates, transformations, clips, brushes and
/// the drawing surface are those of the whole page, so the band receives exactly the pixels the page would have.
/// </content>
public sealed partial class Graphics
{
	/// <summary>The device row of the first row of the image (a band of a page), or 0.</summary>
	private readonly int bandTop;

	/// <summary>
	/// Initializes a new instance of the <see cref="Graphics"/> class on a band of a page.
	/// </summary>
	/// <param name="band">The band: the rows of the page from <paramref name="top"/>.</param>
	/// <param name="top">The page row of the first row of the band.</param>
	/// <param name="page">The size of the page, in pixels.</param>
	private Graphics(Bitmap band, int top, Size page)
		: this(band)
	{
		this.bandTop = top;
		this.surfaceBounds = new RectangleF(0, 0, page.Width, page.Height);
	}

	/// <summary>Gets the device row of the first row of the image: 0, except for the graphics of a band of a page.</summary>
	internal int BandTop => this.bandTop;

	/// <summary>
	/// Creates the graphics of a band of a page: it draws the rows <paramref name="top"/> to
	/// <paramref name="top"/> + <c>band.Height</c> of a page of <paramref name="page"/> pixels into the band bitmap.
	/// </summary>
	/// <param name="band">The band, a 32 bpp bitmap as wide as the page.</param>
	/// <param name="top">The page row of the first row of the band.</param>
	/// <param name="page">The size of the page, in pixels.</param>
	/// <returns>The graphics.</returns>
	internal static Graphics FromBand(Bitmap band, int top, Size page)
	{
		Arguments.ThrowIfNull(band);
		if (band.Width != page.Width || top < 0)
		{
			throw new ArgumentException("The band is not a band of the page.", nameof(band));
		}

		return new Graphics(band, top, page);
	}

	/// <summary>Creates the compositor of the image, drawing the band rows of the device.</summary>
	/// <param name="buffer">The pixels of the image.</param>
	/// <returns>The compositor.</returns>
	private Compositor CreateCompositor(Engine.Pixels.PixelBuffer buffer) => Compositor.Rent(buffer, this.bandTop);
}
