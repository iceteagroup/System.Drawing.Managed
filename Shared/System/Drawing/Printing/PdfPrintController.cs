// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics.CodeAnalysis;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace System.Drawing.Printing;

/// <summary>
/// A print controller that writes the printed pages to a PDF file or stream, one PDF page per printed page, at the
/// page size of its <see cref="PageSettings"/>. This is an extension of System.Drawing.Managed.
/// </summary>
/// <remarks>
/// <para>
/// Each page is drawn on a white bitmap at <see cref="Dpi"/> (300 by default) with the page graphics of
/// <see cref="PrintPageGraphics"/> (hundredths of an inch, origin at the corner of the page or at the margins with
/// <see cref="PrintDocument.OriginAtMargins"/>) and stored as an image in a PDF 1.4 file, compressed with Deflate
/// (exact pixels) or JPEG (<see cref="ImageCompression"/>). A page whose <see cref="PageSettings.Color"/> is
/// <see langword="false"/> is stored in shades of gray. A page larger than 2^26 pixels at <see cref="Dpi"/> is
/// stored at the highest resolution that fits.
/// </para>
/// <para>
/// On .NET 8 and later, a lossless page at a whole <see cref="Dpi"/> is recorded while it is printed and rasterized in
/// bands of 16 MB when it ends (the same pixels as one bitmap), so the memory of a page does not grow with the
/// resolution. A subclass that overrides <see cref="OnPageCompleted"/> receives the whole page bitmap, so its pages are
/// drawn on one bitmap, as are JPEG pages.
/// </para>
/// <para>
/// No printer is needed: the controller works on every platform. Every <see cref="PrintDocument.Print"/> writes a
/// complete PDF, also when the print is canceled (with the pages printed until then): to the file, which is
/// replaced, or to the stream, at its current position. The stream is left open unless the controller was created
/// with <c>leaveOpen: false</c>, in which case it is closed after the first print. The stream does not need to be
/// seekable. The output does not depend on the time: the same pages give the same bytes.
/// </para>
/// <para>
/// A subclass can observe or stream the pages by overriding <see cref="OnPageCompleted"/> and
/// <see cref="OnDocumentCompleted"/>. A controller prints one document at a time.
/// </para>
/// </remarks>
// IsBanded looks for an override of OnPageCompleted in the (sub)class: keep the non-public methods of the subclasses.
[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.NonPublicMethods)]
public class PdfPrintController : PrintController
{
	private readonly string? path;
	private readonly bool leaveOpen;
	private Stream? stream;
	private Stream? output;
	private PdfWriter? writer;
	private Pdf.Writing.PdfObjectWriter? vectorWriter;
	private Bitmap? pageBitmap;
	private Metafile? pageMetafile;
	private (int Width, int Height, float Dpi) pageRaster;
	private bool? bandable;
	private Graphics? pageGraphics;
	private float dpi = 300F;
	private int jpegQuality = 90;
	private PdfImageCompression imageCompression;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfPrintController"/> class that writes to a stream and leaves
	/// it open.
	/// </summary>
	/// <param name="stream">The stream to write the PDF to.</param>
	/// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="stream"/> is not writable.</exception>
	public PdfPrintController(Stream stream)
		: this(stream, true)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfPrintController"/> class that writes to a stream.
	/// </summary>
	/// <param name="stream">The stream to write the PDF to.</param>
	/// <param name="leaveOpen"><see langword="false"/> to close the stream at the end of the first print.</param>
	/// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="stream"/> is not writable.</exception>
	public PdfPrintController(Stream stream, bool leaveOpen)
	{
		if (stream is null)
		{
			throw new ArgumentNullException(nameof(stream));
		}

		if (!stream.CanWrite)
		{
			throw new ArgumentException("The stream is not writable.", nameof(stream));
		}

		this.stream = stream;
		this.leaveOpen = leaveOpen;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfPrintController"/> class that writes to a file.
	/// </summary>
	/// <param name="path">The path of the PDF file, created or replaced by each print.</param>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
	public PdfPrintController(string path)
	{
		if (path is null)
		{
			throw new ArgumentNullException(nameof(path));
		}

		if (path.Length == 0)
		{
			throw new ArgumentException("The path is empty.", nameof(path));
		}

		this.path = path;
	}

	/// <summary>
	/// Gets or sets the resolution of the page images, in dots per inch.
	/// </summary>
	/// <value>From 1 to 2400. The default is 300.</value>
	/// <exception cref="ArgumentOutOfRangeException">The value is not between 1 and 2400.</exception>
	public float Dpi
	{
		get => this.dpi;
		set
		{
			if (!(value >= 1F && value <= 2400F))
			{
				throw new ArgumentOutOfRangeException(nameof(value), value, "The resolution must be between 1 and 2400 dpi.");
			}

			this.dpi = value;
		}
	}

	/// <summary>
	/// Gets or sets how the page images are compressed.
	/// </summary>
	/// <value>The default is <see cref="PdfImageCompression.Deflate"/> (lossless).</value>
	/// <exception cref="ArgumentOutOfRangeException">The value is not a <see cref="PdfImageCompression"/> value.</exception>
	public PdfImageCompression ImageCompression
	{
		get => this.imageCompression;
		set
		{
			if (value is not (PdfImageCompression.Deflate or PdfImageCompression.Jpeg))
			{
				throw new ArgumentOutOfRangeException(nameof(value), value, "The value is not a PdfImageCompression.");
			}

			this.imageCompression = value;
		}
	}

	/// <summary>
	/// Gets or sets the JPEG quality, from 0 to 100, used with <see cref="PdfImageCompression.Jpeg"/>.
	/// </summary>
	/// <value>The default is 90.</value>
	/// <exception cref="ArgumentOutOfRangeException">The value is not between 0 and 100.</exception>
	public int JpegQuality
	{
		get => this.jpegQuality;
		set
		{
			if (value is < 0 or > 100)
			{
				throw new ArgumentOutOfRangeException(nameof(value), value, "The quality must be between 0 and 100.");
			}

			this.jpegQuality = value;
		}
	}

	/// <summary>
	/// Gets or sets a value indicating whether the pages are drawn with anti-aliasing
	/// (<see cref="Drawing2D.SmoothingMode.AntiAlias"/> and <see cref="Text.TextRenderingHint.AntiAlias"/>).
	/// </summary>
	/// <value>The default is <see langword="false"/>, like a printer.</value>
	public bool UseAntiAlias { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the pages are written as vectors: paths, text (selectable, with the
	/// fonts embedded) and images, as when a metafile is saved as PDF, instead of one image per page.
	/// </summary>
	/// <value>The default is <see langword="false"/> (page images at <see cref="Dpi"/>).</value>
	/// <remarks>
	/// Each page is recorded while it is printed and written as a vector page when it ends. <see cref="Dpi"/>,
	/// <see cref="ImageCompression"/>, <see cref="JpegQuality"/> and <see cref="PageSettings.Color"/> do not apply, and
	/// <see cref="OnPageCompleted"/> is not called (there is no page bitmap).
	/// </remarks>
	public bool VectorPages { get; set; }

	/// <summary>
	/// Gets the number of pages written by the current or last print.
	/// </summary>
	public int PageCount { get; private set; }

	/// <summary>
	/// Gets a value indicating whether the pages are recorded and rasterized in bands: lossless pages at a whole
	/// resolution, when no subclass asks for the page bitmap (<see cref="OnPageCompleted"/>).
	/// </summary>
	private bool IsBanded
	{
		get
		{
			this.bandable ??= this.GetType().GetMethod(
				nameof(this.OnPageCompleted),
				Reflection.BindingFlags.Instance | Reflection.BindingFlags.NonPublic,
				null,
				[typeof(Bitmap), typeof(PageSettings)],
				null)?.DeclaringType == typeof(PdfPrintController);
			return this.bandable.Value && this.imageCompression == PdfImageCompression.Deflate && this.dpi == MathF.Floor(this.dpi);
		}
	}

	/// <summary>
	/// Begins the print: opens the file (or uses the stream) and writes the PDF header.
	/// </summary>
	/// <param name="document">The document being printed.</param>
	/// <param name="e">The arguments of the print.</param>
	/// <exception cref="ObjectDisposedException">The stream was closed by an earlier print.</exception>
	public override void OnStartPrint(PrintDocument document, PrintEventArgs e)
	{
		base.OnStartPrint(document, e);
		if (this.path is not null)
		{
			this.output = new FileStream(this.path, FileMode.Create, FileAccess.Write, FileShare.Read);
		}
		else
		{
			this.output = this.stream ?? throw new ObjectDisposedException(nameof(PdfPrintController), "The stream was closed at the end of the previous print.");
		}

		this.PageCount = 0;
		if (this.VectorPages)
		{
			this.vectorWriter = new Pdf.Writing.PdfObjectWriter(this.output);
		}
		else
		{
			this.writer = new PdfWriter(this.output);
		}
	}

	/// <summary>
	/// Begins a page: creates its bitmap and returns its graphics, in hundredths of an inch.
	/// </summary>
	/// <param name="document">The document being printed.</param>
	/// <param name="e">The page.</param>
	/// <returns>The graphics of the page.</returns>
	public override Graphics OnStartPage(PrintDocument document, PrintPageEventArgs e)
	{
		if (e is null)
		{
			throw new ArgumentNullException(nameof(e));
		}

		base.OnStartPage(document, e);
		if (this.vectorWriter is not null)
		{
			// Recorded at the resolution of PDF pages (96 dpi device pixels), played into the page when it ends.
			Size pixels = PrintPageGraphics.GetPagePixelSize(e.PageSettings, Pdf.Writing.PdfPageRecorder.DeviceDpi);
			Metafile recording = PageRaster.CreatePage(pixels.Width, pixels.Height, Pdf.Writing.PdfPageRecorder.DeviceDpi);
			try
			{
				this.pageGraphics = PrintPageGraphics.FromImage(recording, document, e, this.UseAntiAlias);
			}
			catch
			{
				recording.Dispose();
				throw;
			}

			this.pageMetafile = recording;
			this.pageRaster = (pixels.Width, pixels.Height, Pdf.Writing.PdfPageRecorder.DeviceDpi);
			return this.pageGraphics;
		}

		if (this.IsBanded)
		{
			// Recorded once, rasterized in bands when the page ends: the memory of a page does not grow with the
			// resolution.
			float dpi = this.GetPageDpi(e.PageBounds);
			Size size = PrintPageGraphics.GetPagePixelSize(e.PageSettings, dpi);
			Metafile page = PageRaster.CreatePage(size.Width, size.Height, dpi);
			try
			{
				this.pageGraphics = PrintPageGraphics.FromImage(page, document, e, this.UseAntiAlias);
			}
			catch
			{
				page.Dispose();
				throw;
			}

			this.pageMetafile = page;
			this.pageRaster = (size.Width, size.Height, dpi);
			return this.pageGraphics;
		}

		Bitmap bitmap = PrintPageGraphics.CreatePageBitmap(e.PageSettings, this.GetPageDpi(e.PageBounds));
		try
		{
			this.pageGraphics = PrintPageGraphics.FromImage(bitmap, document, e, this.UseAntiAlias);
		}
		catch
		{
			bitmap.Dispose();
			throw;
		}

		this.pageBitmap = bitmap;
		return this.pageGraphics;
	}

	/// <summary>
	/// Ends a page: writes its image to the PDF.
	/// </summary>
	/// <param name="document">The document being printed.</param>
	/// <param name="e">The page.</param>
	public override void OnEndPage(PrintDocument document, PrintPageEventArgs e)
	{
		if (e is null)
		{
			throw new ArgumentNullException(nameof(e));
		}

		this.pageGraphics?.Dispose();
		this.pageGraphics = null;
		Metafile? page = this.pageMetafile;
		this.pageMetafile = null;
		if (page is not null)
		{
			try
			{
				if (this.vectorWriter is { } vector)
				{
					WriteVectorPage(vector, page, e.PageBounds);
					this.PageCount = vector.PageCount;
				}
				else
				{
					PdfWriter writer = this.writer ?? throw new InvalidOperationException("OnStartPrint was not called.");
					(int width, int height, float pageDpi) = this.pageRaster;
					WriteBandedPage(writer, page, width, height, pageDpi, e.PageBounds, e.PageSettings.Color);
					this.PageCount = writer.PageCount;
				}
			}
			finally
			{
				page.Dispose();
			}
		}

		Bitmap? bitmap = this.pageBitmap;
		this.pageBitmap = null;
		if (bitmap is not null)
		{
			try
			{
				this.OnPageCompleted(bitmap, e.PageSettings);
				this.WritePage(bitmap, e.PageBounds, e.PageSettings.Color);
			}
			finally
			{
				bitmap.Dispose();
			}
		}

		base.OnEndPage(document, e);
	}

	/// <summary>
	/// Ends the print: writes the end of the PDF and closes the file.
	/// </summary>
	/// <param name="document">The document being printed.</param>
	/// <param name="e">The arguments of the print.</param>
	public override void OnEndPrint(PrintDocument document, PrintEventArgs e)
	{
		if (document is null)
		{
			throw new ArgumentNullException(nameof(document));
		}

		this.pageGraphics?.Dispose();
		this.pageGraphics = null;
		this.pageBitmap?.Dispose();
		this.pageBitmap = null;
		this.pageMetafile?.Dispose();
		this.pageMetafile = null;

		PdfWriter? current = this.writer;
		Pdf.Writing.PdfObjectWriter? vectorCurrent = this.vectorWriter;
		Stream? target = this.output;
		this.writer = null;
		this.vectorWriter = null;
		this.output = null;
		try
		{
			current?.Finish(document.DocumentName);
			vectorCurrent?.Finish(document.DocumentName);
		}
		finally
		{
			if (this.path is not null)
			{
				target?.Dispose();
			}
			else if (!this.leaveOpen && target is not null)
			{
				target.Dispose();
				this.stream = null;
			}
		}

		this.OnDocumentCompleted(document, e);
		base.OnEndPrint(document, e);
	}

	/// <summary>
	/// Called when a page is drawn, before it is written to the PDF and disposed.
	/// </summary>
	/// <param name="page">The page bitmap: valid during the call only.</param>
	/// <param name="pageSettings">The settings of the page.</param>
	protected virtual void OnPageCompleted(Bitmap page, PageSettings pageSettings)
	{
	}

	/// <summary>
	/// Called at the end of the print, after the PDF is complete (and the file closed).
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="e">The arguments of the print; <see cref="System.ComponentModel.CancelEventArgs.Cancel"/> tells
	/// whether it was canceled.</param>
	protected virtual void OnDocumentCompleted(PrintDocument document, PrintEventArgs e)
	{
	}

	/// <summary>Plays a recorded page into a vector PDF page of the size of the page bounds.</summary>
	/// <param name="writer">The document writer.</param>
	/// <param name="page">The recorded page.</param>
	/// <param name="pageBounds">The page bounds, in hundredths of an inch.</param>
	private static void WriteVectorPage(Pdf.Writing.PdfObjectWriter writer, Metafile page, Rectangle pageBounds)
	{
		Pdf.Writing.PdfPageRecorder recorder = new(writer, pageBounds.Width * 0.72, pageBounds.Height * 0.72);
		using Bitmap placeholder = new(1, 1);
		using Graphics graphics = Graphics.FromPdfPage(recorder, placeholder);
		graphics.DrawImage(page, new RectangleF(PointF.Empty, recorder.DeviceSize));
	}

	private static byte[] EncodeJpeg(Bitmap bitmap, int quality)
	{
		ImageCodecInfo? codec = null;
		foreach (ImageCodecInfo info in ImageCodecInfo.GetImageEncoders())
		{
			if (info.FormatID == ImageFormat.Jpeg.Guid)
			{
				codec = info;
				break;
			}
		}

		using MemoryStream jpeg = new();
		if (codec is null)
		{
			bitmap.Save(jpeg, ImageFormat.Jpeg);
		}
		else
		{
			using EncoderParameters parameters = new(1);
			parameters.Param[0] = new EncoderParameter(Encoder.Quality, (long)quality);
			bitmap.Save(jpeg, codec, parameters);
		}

		return jpeg.ToArray();
	}

	/// <summary>
	/// Writes a recorded page as a PDF page (also used by the CUPS print jobs): the page is rasterized in bands on white
	/// and its samples compressed band by band, so only one band and the compressed image are in memory.
	/// </summary>
	/// <param name="writer">The PDF writer.</param>
	/// <param name="page">The recorded page (<see cref="PageRaster.CreatePage(int, int, float)"/>).</param>
	/// <param name="width">The width of the page raster, in pixels.</param>
	/// <param name="height">The height of the page raster, in pixels.</param>
	/// <param name="dpi">The resolution of the page raster.</param>
	/// <param name="pageBounds">The page, in hundredths of an inch.</param>
	/// <param name="color"><see langword="false"/> to store the page in gray.</param>
	internal static void WriteBandedPage(PdfWriter writer, Metafile page, int width, int height, float dpi, Rectangle pageBounds, bool color)
	{
		int channels = color ? 3 : 1;
		using PdfWriter.ZlibWriter zlib = new();
		byte[]? samples = null;
		PageRaster.Render(page, width, height, dpi, PageRaster.DefaultBandBytes, (band, top, rows) =>
		{
			samples ??= new byte[checked(width * band.Height * channels)];
			ToSamples(band, rows, color, samples);
			zlib.Write(samples, width * rows * channels);
		});

		writer.AddImagePage(pageBounds.Width * 0.72, pageBounds.Height * 0.72, width, height, color ? "DeviceRGB" : "DeviceGray", "FlateDecode", zlib.Finish());
	}

	/// <summary>Converts the rows of a 32 bpp band to RGB or gray samples on white.</summary>
	/// <param name="band">The band.</param>
	/// <param name="rows">The rows to convert.</param>
	/// <param name="color"><see langword="false"/> for gray.</param>
	/// <param name="samples">Receives the samples.</param>
	private static void ToSamples(Bitmap band, int rows, bool color, byte[] samples)
	{
		int width = band.Width;
		BitmapData data = band.LockBits(new Rectangle(0, 0, width, rows), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			byte[] row = new byte[width * 4];
			int o = 0;
			for (int y = 0; y < rows; y++)
			{
				Marshal.Copy(data.Scan0 + (y * data.Stride), row, 0, row.Length);
				for (int x = 0; x < width; x++)
				{
					int b = row[x * 4], g = row[(x * 4) + 1], r = row[(x * 4) + 2], a = row[(x * 4) + 3];
					if (a != 255)
					{
						r = ((r * a) + (255 * (255 - a)) + 127) / 255;
						g = ((g * a) + (255 * (255 - a)) + 127) / 255;
						b = ((b * a) + (255 * (255 - a)) + 127) / 255;
					}

					if (color)
					{
						samples[o++] = (byte)r;
						samples[o++] = (byte)g;
						samples[o++] = (byte)b;
					}
					else
					{
						samples[o++] = (byte)(((299 * r) + (587 * g) + (114 * b) + 500) / 1000);
					}
				}
			}
		}
		finally
		{
			band.UnlockBits(data);
		}
	}

	/// <summary>Returns the resolution of a page: <see cref="Dpi"/>, lowered for a page too large for it.</summary>
	/// <param name="pageBounds">The page, in hundredths of an inch.</param>
	/// <returns>The resolution.</returns>
	private float GetPageDpi(Rectangle pageBounds)
	{
		double inches = Math.Max(1, pageBounds.Width) / 100D * (Math.Max(1, pageBounds.Height) / 100D);
		double pixels = inches * this.dpi * this.dpi;
		return pixels <= PrintPageGraphics.MaxPagePixels * 0.99
			? this.dpi
			: (float)Math.Floor(Math.Sqrt(PrintPageGraphics.MaxPagePixels * 0.99 / inches));
	}

	private void WritePage(Bitmap bitmap, Rectangle pageBounds, bool color)
	{
		PdfWriter writer = this.writer ?? throw new InvalidOperationException("OnStartPrint was not called.");
		WriteBitmapPage(writer, bitmap, pageBounds, color, this.imageCompression, this.jpegQuality);
		this.PageCount = writer.PageCount;
	}

	/// <summary>Writes a page bitmap as a PDF page (also used by the CUPS print jobs).</summary>
	/// <param name="writer">The PDF writer.</param>
	/// <param name="bitmap">The page, 32 bpp; a gray page is written back into it for JPEG.</param>
	/// <param name="pageBounds">The page, in hundredths of an inch.</param>
	/// <param name="color"><see langword="false"/> to store the page in gray.</param>
	/// <param name="imageCompression">The compression.</param>
	/// <param name="jpegQuality">The JPEG quality.</param>
	internal static void WriteBitmapPage(PdfWriter writer, Bitmap bitmap, Rectangle pageBounds, bool color, PdfImageCompression imageCompression, int jpegQuality)
	{
		int width = bitmap.Width, height = bitmap.Height;
		int channels = color ? 3 : 1;
		byte[] samples = new byte[checked(width * height * channels)];
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
		try
		{
			byte[] row = new byte[width * 4];
			for (int y = 0; y < height; y++)
			{
				Marshal.Copy(data.Scan0 + (y * data.Stride), row, 0, row.Length);
				int o = y * width * channels;
				for (int x = 0; x < width; x++)
				{
					// BGRA in memory; the page is white, so a pixel left transparent shows as white.
					int b = row[x * 4], g = row[(x * 4) + 1], r = row[(x * 4) + 2], a = row[(x * 4) + 3];
					if (a != 255)
					{
						r = ((r * a) + (255 * (255 - a)) + 127) / 255;
						g = ((g * a) + (255 * (255 - a)) + 127) / 255;
						b = ((b * a) + (255 * (255 - a)) + 127) / 255;
					}

					if (color)
					{
						samples[o++] = (byte)r;
						samples[o++] = (byte)g;
						samples[o++] = (byte)b;
					}
					else
					{
						// ITU-R BT.601 luma.
						samples[o++] = (byte)(((299 * r) + (587 * g) + (114 * b) + 500) / 1000);
					}
				}

				if (!color && imageCompression == PdfImageCompression.Jpeg)
				{
					// The JPEG encoder takes the bitmap: write the gray back.
					for (int x = 0, i = y * width; x < width; x++, i++)
					{
						row[x * 4] = row[(x * 4) + 1] = row[(x * 4) + 2] = samples[i];
						row[(x * 4) + 3] = 255;
					}

					Marshal.Copy(row, 0, data.Scan0 + (y * data.Stride), row.Length);
				}
			}
		}
		finally
		{
			bitmap.UnlockBits(data);
		}

		double widthPoints = pageBounds.Width * 0.72, heightPoints = pageBounds.Height * 0.72;
		if (imageCompression == PdfImageCompression.Jpeg)
		{
			writer.AddImagePage(widthPoints, heightPoints, width, height, "DeviceRGB", "DCTDecode", EncodeJpeg(bitmap, jpegQuality));
		}
		else
		{
			writer.AddImagePage(widthPoints, heightPoints, width, height, color ? "DeviceRGB" : "DeviceGray", "FlateDecode", PdfWriter.ZlibCompress(samples, samples.Length));
		}
	}
}
