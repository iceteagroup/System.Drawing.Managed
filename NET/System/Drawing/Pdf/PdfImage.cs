// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;
using System.Drawing.Pdf.Engine;
using System.Drawing.Pdf.Engine.Imaging;
using System.Drawing.Pdf.Engine.Rendering;
using System.Runtime.Serialization;

namespace System.Drawing.Pdf;

/// <summary>
/// An <see cref="Image"/> backed by a PDF document: <see cref="Image.FromFile(string)"/> and
/// <see cref="Image.FromStream(Stream)"/> return one for PDF data. Each page is a frame of the
/// <see cref="FrameDimension.Page"/> dimension. This class is not inheritable.
/// </summary>
/// <remarks>
/// <para>
/// This goes beyond GDI+, which cannot load PDF. The format is recognized by content (the <c>%PDF-</c> header in the
/// first kilobyte), never by file extension.
/// </para>
/// <para>
/// The size of the image is the size of the active page at 96 dpi (its crop box, rotation applied), rounded up to
/// whole pixels; pages can have different sizes. <see cref="Graphics.DrawImage(Image, RectangleF)"/> and the other
/// DrawImage overloads render the requested part of the page at the destination resolution, so the page stays sharp
/// at any scale. The operations that need pixels (saving in a raster format, <c>new Bitmap(pdfImage)</c>,
/// <see cref="TextureBrush"/>) use a raster of the active page of <see cref="Image.Width"/> x
/// <see cref="Image.Height"/> pixels on a white background, created on first use and cached.
/// </para>
/// <para>
/// <see cref="Image.RawFormat"/> is <see cref="ImageFormat.Pdf"/>; saving in that format, or with
/// <see cref="Image.Save(Stream)"/>, writes the original bytes unchanged. Encrypted documents open when they need no
/// password to be read; others throw <see cref="ArgumentException"/>.
/// </para>
/// </remarks>
[Serializable]
public sealed class PdfImage : Image
{
	/// <summary>The resolution of the image, in dots per inch.</summary>
	private const float Dpi = 96F;

	/// <summary>The bytes as loaded, never modified.</summary>
	private readonly byte[] data;

	private readonly PdfDocument document;
	private int page;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfImage"/> class from the specified PDF file.
	/// </summary>
	/// <param name="filename">The path of the file.</param>
	/// <exception cref="ArgumentException">The file is not a valid PDF document.</exception>
	public PdfImage(string filename)
		: this(ReadFile(filename))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfImage"/> class from a stream with a PDF document, read from its
	/// current position to its end.
	/// </summary>
	/// <param name="stream">The stream.</param>
	/// <exception cref="ArgumentException">The stream does not contain a valid PDF document.</exception>
	public PdfImage(Stream stream)
		: this(ReadPdfStream(stream))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfImage"/> class from the bytes of a PDF document.
	/// </summary>
	/// <param name="data">The bytes, kept (not copied) and never modified.</param>
	/// <exception cref="ArgumentException">The data is not a valid PDF document.</exception>
	internal PdfImage(byte[] data)
		: base()
	{
		Arguments.ThrowIfNull(data);
		try
		{
			this.document = PdfDocument.Open(data);
		}
		catch (Exception e) when (e is PdfException or FormatException or InvalidDataException or EndOfStreamException
			or IndexOutOfRangeException or ArgumentException or OverflowException or NotSupportedException)
		{
			throw new ArgumentException(ImageCodecs.InvalidParameter, e);
		}

		if (this.document.PageCount == 0)
		{
			this.document.Dispose();
			throw new ArgumentException(ImageCodecs.InvalidParameter, new ArgumentException("The PDF document has no pages."));
		}

		this.data = data;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfImage"/> class from serialized data: the PDF bytes saved by
	/// <see cref="ISerializable.GetObjectData"/> ("Data").
	/// </summary>
	/// <param name="info">The serialized data.</param>
	/// <param name="context">The source of the data.</param>
	private PdfImage(SerializationInfo info, StreamingContext context)
		: this(ReadSerializedData(info))
	{
	}

	/// <summary>Gets the number of pages of the document.</summary>
	public int PageCount
	{
		get
		{
			this.ThrowIfDisposed();
			return this.document.PageCount;
		}
	}

	/// <summary>Gets the index of the active page (see <see cref="Image.SelectActiveFrame"/>).</summary>
	internal int PageIndex => this.page;

	/// <inheritdoc/>
	private protected override int WidthCore => this.GetPixelSize(this.page).Width;

	/// <inheritdoc/>
	private protected override int HeightCore => this.GetPixelSize(this.page).Height;

	/// <summary>Gets the size in 0.01 millimeter units, as for a metafile.</summary>
	private protected override SizeF PhysicalDimensionCore
	{
		get
		{
			PdfPage current = this.GetPage(this.page);
			return new SizeF((float)(current.Width * 2540 / 72), (float)(current.Height * 2540 / 72));
		}
	}

	/// <inheritdoc/>
	private protected override float HorizontalResolutionCore => Dpi;

	/// <inheritdoc/>
	private protected override float VerticalResolutionCore => Dpi;

	/// <inheritdoc/>
	private protected override ImageFormat RawFormatCore
	{
		get
		{
			this.ThrowIfDisposed();
			return ImageFormat.Pdf;
		}
	}

	/// <inheritdoc/>
	private protected override PixelFormat PixelFormatCore => PixelFormat.Format32bppArgb;

	/// <summary>Gets the flags of a metafile: scalable, read-only.</summary>
	private protected override int FlagsCore => (int)(ImageFlags.Scalable | ImageFlags.ReadOnly);

	/// <inheritdoc/>
	private protected override int FrameCountCore
	{
		get
		{
			this.ThrowIfDisposed();
			return this.document.PageCount;
		}
	}

	/// <summary>Returns the size of a page in whole pixels at 96 dpi.</summary>
	/// <param name="index">The page index.</param>
	/// <returns>The width and height, at least 1.</returns>
	internal (int Width, int Height) GetPixelSize(int index)
	{
		PdfPage p = this.GetPage(index);
		return (ToPixels(p.Width), ToPixels(p.Height));

		static int ToPixels(double points)
		{
			double pixels = points * Dpi / 72;
			return !(pixels > 0) ? 1 : (int)Math.Min(PixelBuffer.MaxDimension, Math.Max(1, Math.Ceiling(pixels - 0.001)));
		}
	}

	/// <summary>
	/// Renders a part of a page into a new 32-bit ARGB raster on a white background.
	/// </summary>
	/// <param name="index">The page index.</param>
	/// <param name="region">The part of the page, in pixels at 96 dpi.</param>
	/// <param name="scale">The pixels of the raster per pixel at 96 dpi.</param>
	/// <returns>The raster, owned by the caller, or <see langword="null"/> when the region is empty or too large.</returns>
	internal PixelBuffer? Render(int index, RectangleF region, double scale)
	{
		PdfPage p = this.GetPage(index);
		const double PointsPerPixel = 72.0 / Dpi;
		PdfRect rect = new(region.Left * PointsPerPixel, region.Top * PointsPerPixel, region.Right * PointsPerPixel, region.Bottom * PointsPerPixel);
		RasterImage? image = PageRenderer.RenderRegion(p, null, rect, scale * Dpi);
		return image == null ? null : ToPixelBuffer(image, (float)(scale * Dpi));
	}

	/// <summary>Renders a whole page at <see cref="Image.Width"/> x <see cref="Image.Height"/> pixels (96 dpi) times <paramref name="scale"/>.</summary>
	/// <param name="index">The page index.</param>
	/// <param name="scale">The pixels of the raster per pixel at 96 dpi.</param>
	/// <returns>The raster, owned by the caller.</returns>
	internal PixelBuffer RenderPage(int index, double scale)
	{
		(int width, int height) = this.GetPixelSize(index);
		return this.Render(index, new RectangleF(0, 0, width, height), scale)
			?? throw new ArgumentException(ImageCodecs.InvalidParameter, new ArgumentException("The page is too large to render."));
	}

	/// <summary>Plays the active page on a vector target (see <see cref="PdfVectorPlayer"/>).</summary>
	/// <param name="target">The target.</param>
	/// <param name="displayToDevice">Maps the page (points, top-left origin, rotation applied) to device space.</param>
	/// <param name="window">The visible part of the device.</param>
	internal void Play(IVectorTarget target, Engine.Matrix displayToDevice, PdfRect window)
		=> PageRenderer.Play(this.GetPage(this.page), target, displayToDevice, window);

	/// <summary>Writes the PDF bytes of the image as loaded.</summary>
	/// <param name="stream">The stream.</param>
	internal void WriteOriginal(Stream stream)
	{
		this.ThrowIfDisposed();
		stream.Write(this.data, 0, this.data.Length);
	}

	/// <summary>Makes another page the active frame.</summary>
	/// <param name="frameIndex">The page index, already checked.</param>
	/// <returns><see langword="true"/>.</returns>
	private protected override bool SelectFrameCore(int frameIndex)
	{
		if (frameIndex != this.page)
		{
			this.page = frameIndex;
			this.ResetRaster();
		}

		return true;
	}

	/// <summary>Creates the cached raster of the active page.</summary>
	/// <returns>The raster.</returns>
	private protected override PixelBuffer CreateRaster() => this.RenderPage(this.page, 1);

	/// <summary>Returns a copy of this image with its own document, on the same page.</summary>
	/// <returns>The new <see cref="PdfImage"/>.</returns>
	private protected override Image CloneCore()
	{
		this.ThrowIfDisposed();
		return new PdfImage(this.data) { page = this.page };
	}

	/// <summary>As for a metafile, rotating or flipping is not implemented.</summary>
	/// <param name="rotateFlipType">The rotation and flip.</param>
	private protected override void RotateFlipCore(RotateFlipType rotateFlipType)
		=> throw new NotImplementedException("Not implemented.");

	/// <inheritdoc/>
	private protected override void OnDisposing(bool disposing)
	{
		if (disposing)
		{
			this.document?.Dispose();
		}
	}

	private static PixelBuffer ToPixelBuffer(RasterImage image, float dpi)
	{
		PixelBuffer buffer = new(image.Width, image.Height, PixelLayout.Format32bppArgb) { DpiX = dpi, DpiY = dpi };
		byte[] rgba = image.Pixels;
		for (int y = 0; y < image.Height; y++)
		{
			Span<byte> row = buffer.Row(y);
			int s = y * image.Width * 4;
			for (int x = 0; x < image.Width * 4; x += 4)
			{
				// RGBA to the BGRA bytes of 32bppArgb.
				row[x] = rgba[s + x + 2];
				row[x + 1] = rgba[s + x + 1];
				row[x + 2] = rgba[s + x];
				row[x + 3] = rgba[s + x + 3];
			}
		}

		return buffer;
	}

	private static byte[] ReadSerializedData(SerializationInfo info)
	{
		Arguments.ThrowIfNull(info);
		SerializationInfoEnumerator enumerator = info.GetEnumerator();
		while (enumerator.MoveNext())
		{
			if (string.Equals(enumerator.Name, "Data", StringComparison.OrdinalIgnoreCase) && enumerator.Value is byte[] array)
			{
				return array;
			}
		}

		throw new SerializationException("Missing image data.");
	}

	private static byte[] ReadFile(string filename)
	{
		Arguments.ThrowIfNull(filename);
		using FileStream stream = new(filename, FileMode.Open, FileAccess.Read);
		return ReadStream(stream);
	}

	private static byte[] ReadPdfStream(Stream stream)
	{
		Arguments.ThrowIfNull(stream);
		return ReadStream(stream);
	}

	/// <summary>Returns the active page of the document.</summary>
	/// <returns>The page.</returns>
	internal PdfPage GetActivePage() => this.GetPage(this.page);

	private PdfPage GetPage(int index)
	{
		this.ThrowIfDisposed();
		return this.document.Pages[index];
	}
}
