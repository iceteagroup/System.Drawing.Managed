// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;
using Encoder = System.Drawing.Imaging.Encoder;
using Encoding = System.Text.Encoding;

namespace System.Drawing.Pdf.Writing;

/// <summary>
/// The PDF encoder of <see cref="Image.Save(Stream, ImageFormat)"/> with <see cref="ImageFormat.Pdf"/>: one page per
/// image (per page of a multi-page TIFF), sized from the pixels and the resolution of the image.
/// </summary>
/// <remarks>
/// <para>
/// Pages are captured when they are added (<see cref="CreatePages"/>), so a multi-frame save (<c>Save(MultiFrame)</c>,
/// <c>SaveAdd</c>, <c>Flush</c>) keeps what each image looked like when it was added, and written by
/// <see cref="Encode"/>.
/// </para>
/// <para>
/// Raster pages (PDF specification 8.9): a JPEG file whose pixels were never decoded is embedded as it is
/// (DCTDecode); a black and white 1 bpp image is a 1-bit DeviceGray image; other indexed images use an Indexed colour
/// space over DeviceRGB; 16 bpp grayscale images are 16-bit DeviceGray images; other images are 8-bit DeviceRGB
/// images, or DeviceGray when every pixel is gray. Alpha becomes a soft mask (11.6.5.3). Metafiles and SVG images are
/// vector pages (<see cref="PdfVectorPage"/>), drawn through a graphics on the page.
/// </para>
/// </remarks>
internal static class PdfImageEncoder
{
	/// <summary>Captures the pages an image adds to a PDF file.</summary>
	/// <param name="image">The image.</param>
	/// <param name="allPages">
	/// <see langword="true"/> to add every page of a multi-page TIFF (an image saved as PDF); <see langword="false"/>
	/// for the active frame only (<c>SaveAdd</c>, as for TIFF in GDI+).
	/// </param>
	/// <returns>The pages.</returns>
	public static List<PdfPageSource> CreatePages(Image image, bool allPages)
	{
		List<PdfPageSource> pages = new();
		if (image is Metafile or Svg.SvgImage)
		{
			pages.Add(new PdfVectorPage(image));
		}
		else if (image is PdfImage pdf)
		{
			// Every page (a PDF image saved as PDF with encoder parameters), or the active one (SaveAdd), as vectors.
			int first = allPages ? 0 : pdf.PageIndex, last = allPages ? pdf.PageCount - 1 : pdf.PageIndex;
			for (int i = first; i <= last; i++)
			{
				pages.Add(new PdfVectorPage(pdf, i));
			}
		}
		else if (allPages && image.HasPageFrames)
		{
			for (int i = 0; i < image.FrameCount; i++)
			{
				pages.Add(new PdfRasterPage(image.CopyFramePixels(i)));
			}
		}
		else if (image.TryCopyUndecodedJpeg() is { } jpeg)
		{
			pages.Add(new PdfJpegPage(jpeg.File, jpeg.Header, image.HorizontalResolution, image.VerticalResolution));
		}
		else
		{
			pages.Add(new PdfRasterPage(image.Raster.Clone()));
		}

		return pages;
	}

	/// <summary>Writes a PDF file.</summary>
	/// <param name="pages">The pages, at least one.</param>
	/// <param name="output">The stream.</param>
	/// <param name="parameters">
	/// The encoder parameters, or <see langword="null"/>: <see cref="Encoder.Quality"/> writes the pixels of raster pages
	/// (other than bilevel and indexed ones) as JPEG with that quality instead of losslessly;
	/// <see cref="Encoder.Compression"/> with <see cref="EncoderValue.CompressionNone"/> leaves the streams uncompressed.
	/// </param>
	public static void Encode(IReadOnlyList<PdfPageSource> pages, Stream output, EncoderParameters? parameters)
	{
		bool compress = parameters?.Find(Encoder.Compression)?.GetInteger() != (long)EncoderValue.CompressionNone;
		int? quality = parameters?.Find(Encoder.Quality)?.GetInteger() is long q ? (int)MathCompat.Clamp(q, 0, 100) : null;
		PdfObjectWriter writer = new(output, compress);
		foreach (PdfPageSource page in pages)
		{
			page.Write(writer, quality);
		}

		writer.Finish();
	}

	/// <summary>Writes a page that shows one image XObject over the whole page.</summary>
	/// <param name="writer">The writer.</param>
	/// <param name="width">The width of the page in points.</param>
	/// <param name="height">The height of the page in points.</param>
	/// <param name="imageId">The object number of the image.</param>
	internal static void WriteImagePage(PdfObjectWriter writer, double width, double height, int imageId)
	{
		int contentId = writer.Allocate();
		string content = "q\n" + PdfObjectWriter.Number(width) + " 0 0 " + PdfObjectWriter.Number(height) + " 0 0 cm\n/Im0 Do\nQ\n";
		writer.WriteStream(contentId, string.Empty, Encoding.ASCII.GetBytes(content));
		writer.AddPage(width, height, "<< /XObject << /Im0 " + PdfObjectWriter.Reference(imageId) + " >> >>", contentId);
	}

	/// <summary>Returns a page dimension in points from pixels and a resolution.</summary>
	/// <param name="pixels">The number of pixels.</param>
	/// <param name="dpi">The resolution, or 0 or less for 96 dpi.</param>
	/// <returns>The dimension in points.</returns>
	internal static double ToPoints(int pixels, float dpi) => pixels * 72.0 / (dpi > 0 && !float.IsNaN(dpi) && !float.IsInfinity(dpi) ? dpi : 96f);
}

/// <summary>A page of a PDF file being saved, captured when it was added.</summary>
internal abstract class PdfPageSource
{
	/// <summary>Writes the page and its resources.</summary>
	/// <param name="writer">The writer.</param>
	/// <param name="jpegQuality">The JPEG quality of raster pages written lossy, or <see langword="null"/> for lossless.</param>
	public abstract void Write(PdfObjectWriter writer, int? jpegQuality);
}

/// <summary>A page that embeds a JPEG file as it is.</summary>
internal sealed class PdfJpegPage : PdfPageSource
{
	private readonly byte[] file;
	private readonly JpegHeader header;
	private readonly float dpiX;
	private readonly float dpiY;

	/// <summary>Initializes a new instance of the <see cref="PdfJpegPage"/> class.</summary>
	/// <param name="file">The JPEG file.</param>
	/// <param name="header">Its header.</param>
	/// <param name="dpiX">The horizontal resolution of the image.</param>
	/// <param name="dpiY">The vertical resolution of the image.</param>
	public PdfJpegPage(byte[] file, JpegHeader header, float dpiX, float dpiY)
	{
		this.file = file;
		this.header = header;
		this.dpiX = dpiX;
		this.dpiY = dpiY;
	}

	/// <inheritdoc/>
	public override void Write(PdfObjectWriter writer, int? jpegQuality)
	{
		int imageId = WriteImage(writer, this.file, this.header);
		PdfImageEncoder.WriteImagePage(
			writer,
			PdfImageEncoder.ToPoints(this.header.Width, this.dpiX),
			PdfImageEncoder.ToPoints(this.header.Height, this.dpiY),
			imageId);
	}

	/// <summary>Writes a JPEG file as an image XObject (DCTDecode), as it is.</summary>
	/// <param name="writer">The writer.</param>
	/// <param name="file">The JPEG file.</param>
	/// <param name="header">Its header.</param>
	/// <returns>The object number of the image.</returns>
	internal static int WriteImage(PdfObjectWriter writer, byte[] file, JpegHeader header)
	{
		string colorSpace = header.ColorSpace switch
		{
			JpegColorSpace.Grayscale => "/DeviceGray",
			JpegColorSpace.Cmyk or JpegColorSpace.Ycck => "/DeviceCMYK",
			_ => "/DeviceRGB",
		};

		// Adobe CMYK JPEG files store inverted samples (8.9.5.1, Decode arrays).
		string decode = colorSpace == "/DeviceCMYK" && header.AdobeInverted ? " /Decode [1 0 1 0 1 0 1 0]" : string.Empty;
		int imageId = writer.Allocate();
		writer.WriteStream(imageId, PdfRasterPage.ImageEntries(header.Width, header.Height, colorSpace, 8) + decode, file, "DCTDecode");
		return imageId;
	}
}

/// <summary>A page that shows the pixels of an image.</summary>
internal sealed class PdfRasterPage : PdfPageSource
{
	private readonly PixelBuffer pixels;

	/// <summary>Initializes a new instance of the <see cref="PdfRasterPage"/> class.</summary>
	/// <param name="pixels">The pixels, owned by the page from now on; their resolution sizes the page.</param>
	public PdfRasterPage(PixelBuffer pixels) => this.pixels = pixels;

	/// <inheritdoc/>
	public override void Write(PdfObjectWriter writer, int? jpegQuality)
	{
		int imageId = WriteImage(writer, this.pixels, jpegQuality);
		PdfImageEncoder.WriteImagePage(
			writer,
			PdfImageEncoder.ToPoints(this.pixels.Width, this.pixels.DpiX),
			PdfImageEncoder.ToPoints(this.pixels.Height, this.pixels.DpiY),
			imageId);
	}

	/// <summary>Returns the entries of an image XObject dictionary (8.9.5) other than the filter and the length.</summary>
	/// <param name="width">The width in pixels.</param>
	/// <param name="height">The height in pixels.</param>
	/// <param name="colorSpace">The colour space in PDF syntax.</param>
	/// <param name="bitsPerComponent">The bits per component.</param>
	/// <returns>The entries.</returns>
	internal static string ImageEntries(int width, int height, string colorSpace, int bitsPerComponent)
		=> "/Type /XObject /Subtype /Image /Width " + width.ToString(Globalization.CultureInfo.InvariantCulture)
			+ " /Height " + height.ToString(Globalization.CultureInfo.InvariantCulture)
			+ " /ColorSpace " + colorSpace
			+ " /BitsPerComponent " + bitsPerComponent.ToString(Globalization.CultureInfo.InvariantCulture);

	/// <summary>Writes the pixels of an image as an image XObject, with a soft mask when it has transparent pixels.</summary>
	/// <param name="writer">The writer.</param>
	/// <param name="pixels">The pixels.</param>
	/// <param name="jpegQuality">The JPEG quality for continuous-tone images, or <see langword="null"/> for lossless.</param>
	/// <returns>The object number of the image.</returns>
	internal static int WriteImage(PdfObjectWriter writer, PixelBuffer pixels, int? jpegQuality)
	{
		PixelLayout layout = pixels.Layout;
		int width = pixels.Width, height = pixels.Height;
		if (PixelLayoutInfo.IsIndexed(layout) && pixels.Palette is { Length: > 0 } palette)
		{
			return WriteIndexed(writer, pixels, palette);
		}

		if (layout == PixelLayout.Format16bppGrayScale)
		{
			// 16-bit samples, stored little-endian in the bitmap and big-endian in PDF (7.4.4.2 for the byte order of
			// samples is the image's own: high-order byte first).
			byte[] gray = new byte[checked(width * height * 2)];
			for (int y = 0; y < height; y++)
			{
				ReadOnlySpan<byte> row = pixels.Row(y);
				int o = y * width * 2;
				for (int x = 0; x < width; x++)
				{
					gray[o++] = row[(x * 2) + 1];
					gray[o++] = row[x * 2];
				}
			}

			int grayId = writer.Allocate();
			writer.WriteStream(grayId, ImageEntries(width, height, "/DeviceGray", 16), gray);
			return grayId;
		}

		PixelBuffer argb = layout == PixelLayout.Format32bppArgb ? pixels : PixelOperations.ConvertTo(pixels, PixelLayout.Format32bppArgb);
		byte[] rgb = new byte[checked(width * height * 3)];
		byte[] alpha = new byte[checked(width * height)];
		bool opaque = true, isGray = true;
		for (int y = 0; y < height; y++)
		{
			ReadOnlySpan<byte> row = argb.Row(y);
			int o = y * width;
			for (int x = 0; x < width; x++, o++)
			{
				byte b = row[x * 4], g = row[(x * 4) + 1], r = row[(x * 4) + 2], a = row[(x * 4) + 3];
				rgb[o * 3] = r;
				rgb[(o * 3) + 1] = g;
				rgb[(o * 3) + 2] = b;
				alpha[o] = a;
				opaque &= a == 0xFF;
				isGray &= r == g && g == b;
			}
		}

		string? smask = null;
		if (!opaque)
		{
			int maskId = writer.Allocate();
			writer.WriteStream(maskId, ImageEntries(width, height, "/DeviceGray", 8), alpha);
			smask = " /SMask " + PdfObjectWriter.Reference(maskId);
		}

		int imageId = writer.Allocate();
		if (jpegQuality is int quality)
		{
			using MemoryStream jpeg = new();
			JpegEncoder.Encode(argb, jpeg, new JpegEncoderOptions { Quality = quality, Grayscale = isGray });
			writer.WriteStream(imageId, ImageEntries(width, height, isGray ? "/DeviceGray" : "/DeviceRGB", 8) + smask, jpeg.ToArray(), "DCTDecode");
		}
		else if (isGray)
		{
			byte[] gray = new byte[checked(width * height)];
			for (int i = 0; i < gray.Length; i++)
			{
				gray[i] = rgb[i * 3];
			}

			writer.WriteStream(imageId, ImageEntries(width, height, "/DeviceGray", 8) + smask, gray);
		}
		else
		{
			writer.WriteStream(imageId, ImageEntries(width, height, "/DeviceRGB", 8) + smask, rgb);
		}

		return imageId;
	}

	/// <summary>
	/// Writes an indexed image: a black and white palette as a 1-bit DeviceGray image, others with an Indexed colour
	/// space over DeviceRGB (8.6.6.3), and a soft mask when used palette entries are translucent.
	/// </summary>
	/// <param name="writer">The writer.</param>
	/// <param name="pixels">The pixels (1, 4 or 8 bpp).</param>
	/// <param name="palette">The palette.</param>
	/// <returns>The object number of the image.</returns>
	private static int WriteIndexed(PdfObjectWriter writer, PixelBuffer pixels, uint[] palette)
	{
		int width = pixels.Width, height = pixels.Height;
		int bits = PixelLayoutInfo.BitsPerPixel(pixels.Layout);
		int rowBytes = ((width * bits) + 7) / 8;
		byte[] samples = new byte[checked(rowBytes * height)];
		for (int y = 0; y < height; y++)
		{
			pixels.Row(y).Slice(0, rowBytes).CopyTo(samples.AsSpan(y * rowBytes, rowBytes));
		}

		// Unused bits at the end of the last byte of a row are left as they are: readers ignore them (8.9.3).
		int mask = (1 << bits) - 1;
		int Index(int x, int y)
		{
			int bit = x * bits;
			return (samples[(y * rowBytes) + (bit >> 3)] >> (8 - bits - (bit & 7))) & mask;
		}

		byte[]? alpha = null;
		bool translucent = false;
		foreach (uint c in palette)
		{
			translucent |= c >> 24 != 0xFF;
		}

		if (translucent)
		{
			alpha = new byte[checked(width * height)];
			bool any = false;
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					int i = Index(x, y);
					byte a = i < palette.Length ? (byte)(palette[i] >> 24) : (byte)0xFF;
					alpha[(y * width) + x] = a;
					any |= a != 0xFF;
				}
			}

			if (!any)
			{
				alpha = null;
			}
		}

		string? smask = null;
		if (alpha != null)
		{
			int maskId = writer.Allocate();
			writer.WriteStream(maskId, ImageEntries(width, height, "/DeviceGray", 8), alpha);
			smask = " /SMask " + PdfObjectWriter.Reference(maskId);
		}

		int imageId = writer.Allocate();
		uint black = 0xFF000000, white = 0xFFFFFFFF;
		if (bits == 1 && palette.Length == 2 && ((palette[0] == black && palette[1] == white) || (palette[0] == white && palette[1] == black)))
		{
			string decode = palette[0] == white ? " /Decode [1 0]" : string.Empty;
			writer.WriteStream(imageId, ImageEntries(width, height, "/DeviceGray", 1) + decode + smask, samples);
			return imageId;
		}

		// Every sample value has a lookup entry (8.6.6.3: a sample above hival is an error); entries past the palette
		// are black.
		int count = 1 << bits;
		byte[] lookup = new byte[count * 3];
		for (int i = 0; i < Math.Min(count, palette.Length); i++)
		{
			lookup[i * 3] = (byte)(palette[i] >> 16);
			lookup[(i * 3) + 1] = (byte)(palette[i] >> 8);
			lookup[(i * 3) + 2] = (byte)palette[i];
		}

		string colorSpace = "[/Indexed /DeviceRGB " + (count - 1).ToString(Globalization.CultureInfo.InvariantCulture) + " " + PdfObjectWriter.HexString(lookup) + "]";
		writer.WriteStream(imageId, ImageEntries(width, height, colorSpace, bits) + smask, samples);
		return imageId;
	}
}

/// <summary>A page that draws an image through a <see cref="Graphics"/> on the page: a metafile or an SVG image stays vector.</summary>
internal sealed class PdfVectorPage : PdfPageSource
{
	private readonly Image image;
	private readonly double width;
	private readonly double height;

	/// <summary>Initializes a new instance of the <see cref="PdfVectorPage"/> class.</summary>
	/// <param name="image">The image, cloned: the page keeps what it looked like when it was added.</param>
	public PdfVectorPage(Image image)
		: this(image, -1)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="PdfVectorPage"/> class for a page of a multi-page vector image.</summary>
	/// <param name="image">The image, cloned.</param>
	/// <param name="page">The page (a frame of <see cref="FrameDimension.Page"/>), or -1 for the active frame.</param>
	public PdfVectorPage(Image image, int page)
	{
		this.image = (Image)image.Clone();
		if (page >= 0)
		{
			this.image.SelectActiveFrame(FrameDimension.Page, page);
			image = this.image;
		}

		if (image is PdfImage pdf)
		{
			// The exact size of the page, not its size rounded to whole pixels.
			Engine.PdfPage source = pdf.GetActivePage();
			this.width = source.Width;
			this.height = source.Height;
			return;
		}

		this.width = PdfImageEncoder.ToPoints(Math.Max(1, image.Width), image.HorizontalResolution);
		this.height = PdfImageEncoder.ToPoints(Math.Max(1, image.Height), image.VerticalResolution);
	}

	/// <inheritdoc/>
	public override void Write(PdfObjectWriter writer, int? jpegQuality)
	{
		PdfPageRecorder recorder = new(writer, this.width, this.height);
		using Bitmap placeholder = new(1, 1);
		using (Graphics g = Graphics.FromPdfPage(recorder, placeholder))
		{
			RectangleF page = new(PointF.Empty, recorder.DeviceSize);
			if (this.image is PdfImage)
			{
				// The page at 96 dpi, which the image's whole pixels round up.
				g.DrawImage(this.image, page, page, GraphicsUnit.Pixel);
			}
			else
			{
				g.DrawImage(this.image, page);
			}
		}

		this.image.Dispose();
	}
}
