// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Drawing.Imaging.Metafiles;
using System.Drawing.Imaging.Metafiles.Recording;

namespace System.Drawing.Printing;

/// <summary>
/// Raster pages in bounded memory: a page is recorded once into an EMF+ metafile (the <see cref="PrintDocument.PrintPage"/>
/// handler runs once), then played into bands of a bounded number of bytes, one after the other, each translated to its
/// rows of the page. A page of any resolution needs one band in memory instead of the whole page.
/// </summary>
/// <remarks>
/// A band is drawn by a graphics of the whole page that holds only the rows of the band
/// (<see cref="Graphics.FromBand"/>): the transformations, clips, brushes and geometry are those of the page, so the bands
/// put together are the page played at once, pixel for pixel.
/// </remarks>
internal static class PageRaster
{
	/// <summary>The default size of a band, in bytes (32 bits per pixel).</summary>
	public const long DefaultBandBytes = 16L << 20;

	/// <summary>
	/// Creates the metafile a page is recorded into: EMF+ in memory, against a device of <paramref name="width"/> x
	/// <paramref name="height"/> pixels at <paramref name="dpi"/>, its frame that device.
	/// </summary>
	/// <param name="width">The width of the page raster, in pixels.</param>
	/// <param name="height">The height of the page raster, in pixels.</param>
	/// <param name="dpi">The resolution of the page raster (whole dots per inch play exactly).</param>
	/// <returns>The metafile; record into it with <see cref="PrintPageGraphics.FromImage(Image, PrintDocument, PrintPageEventArgs, bool, bool)"/>.</returns>
	public static Metafile CreatePage(int width, int height, float dpi)
		=> CreatePage(MetafileReferenceDevice.Raster(dpi, width, height), EmfType.EmfPlusOnly);

	/// <summary>Creates the metafile a page is recorded into, against a reference device; its frame is the device.</summary>
	/// <param name="device">The reference device.</param>
	/// <param name="type">The EmfType.</param>
	/// <returns>The metafile.</returns>
	public static Metafile CreatePage(MetafileReferenceDevice device, EmfType type)
		=> Metafile.CreateRecording(new RectangleF(0, 0, device.Width, device.Height), MetafileFrameUnit.Pixel, type, device);

	/// <summary>Returns the number of rows of a band.</summary>
	/// <param name="width">The width of the page raster, in pixels.</param>
	/// <param name="height">The height of the page raster, in pixels.</param>
	/// <param name="bandBytes">The size of a band, in bytes.</param>
	/// <returns>The rows of a band, from 1 to <paramref name="height"/>.</returns>
	public static int GetBandRows(int width, int height, long bandBytes)
		=> (int)MathCompat.Clamp(bandBytes / (Math.Max(1, width) * 4L), 1, Math.Max(1, height));

	/// <summary>
	/// Plays a recorded page into white 32 bpp bands of <paramref name="width"/> x <paramref name="height"/> pixels, top to
	/// bottom: <paramref name="band"/> receives each band (the same bitmap, reused), the first page row it holds and its
	/// number of rows (the last band can be shorter than the bitmap).
	/// </summary>
	/// <param name="page">The completed page.</param>
	/// <param name="width">The width of the page raster, in pixels.</param>
	/// <param name="height">The height of the page raster, in pixels.</param>
	/// <param name="dpi">The resolution of the bands.</param>
	/// <param name="bandBytes">The size of a band, in bytes.</param>
	/// <param name="band">Receives the bands.</param>
	public static void Render(Metafile page, int width, int height, float dpi, long bandBytes, Action<Bitmap, int, int> band)
		=> Render(page, width, height, dpi, null, bandBytes, band);

	/// <summary>
	/// Plays a recorded page into white 32 bpp bands, its frame mapped onto <paramref name="destination"/>.
	/// </summary>
	/// <param name="page">The completed page.</param>
	/// <param name="width">The width of the page raster, in pixels.</param>
	/// <param name="height">The height of the page raster, in pixels.</param>
	/// <param name="dpi">The resolution of the bands.</param>
	/// <param name="destination">The destination of the frame in raster pixels, or <see langword="null"/> for the
	/// raster.</param>
	/// <param name="bandBytes">The size of a band, in bytes.</param>
	/// <param name="band">Receives the bands.</param>
	public static void Render(Metafile page, int width, int height, float dpi, RectangleF? destination, long bandBytes, Action<Bitmap, int, int> band)
	{
		Arguments.ThrowIfNull(page);
		Arguments.ThrowIfNull(band);
		EmfHeader header = page.EnhancedHeader ?? throw new ArgumentException("The page is not an enhanced metafile.", nameof(page));
		byte[] data = page.Bytes;

		// The frame onto the raster: at its own size the mapping is exact (no scale).
		RectangleF frame = header.PlaybackFrame;
		RectangleF target = destination ?? (frame.Width == width && frame.Height == height ? frame : new RectangleF(0, 0, width, height));
		int rows = GetBandRows(width, height, bandBytes);
		using Bitmap bitmap = new(width, rows, PixelFormat.Format32bppArgb);
		bitmap.SetResolution(dpi, dpi);
		for (int top = 0; top < height; top += rows)
		{
			using (Graphics g = Graphics.FromBand(bitmap, top, new Size(width, height)))
			{
				g.Clear(Color.White);
				EmfPlayer.Play(data, header, g, target);
			}

			band(bitmap, top, Math.Min(rows, height - top));
		}
	}

	/// <summary>Plays a recorded page into one white 32 bpp bitmap (the page without bands).</summary>
	/// <param name="page">The completed page.</param>
	/// <param name="width">The width of the page raster, in pixels.</param>
	/// <param name="height">The height of the page raster, in pixels.</param>
	/// <param name="dpi">The resolution of the bitmap.</param>
	/// <returns>The bitmap; the caller disposes it.</returns>
	public static Bitmap RenderPage(Metafile page, int width, int height, float dpi)
	{
		Bitmap result = new(width, height, PixelFormat.Format32bppArgb);
		try
		{
			result.SetResolution(dpi, dpi);
			Render(page, width, height, dpi, long.MaxValue, (b, _, _) =>
			{
				using Graphics g = Graphics.FromImage(result);
				g.CompositingMode = Drawing2D.CompositingMode.SourceCopy;
				g.DrawImageUnscaled(b, 0, 0);
			});
			return result;
		}
		catch
		{
			result.Dispose();
			throw;
		}
	}
}
