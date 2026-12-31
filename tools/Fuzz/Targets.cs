// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Svg;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace SystemDrawingManaged.Fuzz;

/// <summary>
/// The fuzz targets. Each takes arbitrary bytes, runs them through the public API and catches only the exceptions the
/// library documents for invalid input; any other exception escapes, so the fuzzer (or <c>--replay</c>) reports it.
/// </summary>
internal static class Targets
{
	/// <summary>The inputs that ran to the end, and those rejected with a documented exception (shown by <c>--replay</c>).</summary>
	public static int Accepted, Rejected;

	/// <summary>The targets by name, with the file extensions their seed corpus uses.</summary>
	public static readonly IReadOnlyDictionary<string, (Action<byte[]> Run, string[] Extensions)> All = new Dictionary<string, (Action<byte[]>, string[])>(StringComparer.OrdinalIgnoreCase)
	{
		["image"] = (Image, new[] { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".avif", ".heic", ".ico", ".jp2", ".j2k", ".jxl", ".psd" }),
		["svg"] = (Svg, new[] { ".svg", ".svgz" }),
		["font"] = (Font, new[] { ".ttf", ".otf", ".ttc", ".woff", ".woff2" }),
		["metafile"] = (Metafile, new[] { ".emf", ".wmf" }),
		["pdf"] = (Pdf, new[] { ".pdf" }),
	};

	/// <summary>
	/// <c>Image.FromStream</c> of the bytes, every frame dimension's second frame, then <c>Save</c> to PNG.
	/// </summary>
	/// <remarks>
	/// Documented for invalid input: <see cref="ArgumentException"/> ("Parameter is not valid", as GDI+ reports it; the
	/// decoders' <c>InvalidDataException</c>, <c>EndOfStreamException</c> and <c>OverflowException</c> are mapped to it),
	/// <see cref="OutOfMemoryException"/> (GDI+ for a corrupt file; the codec limits), <see cref="ExternalException"/>
	/// (from .NET 10 on in place of the out-of-memory case, and for frame errors) and <see cref="NotSupportedException"/>
	/// (a format whose platform decoder is missing, for example HEIF without libheif).
	/// An <c>InvalidDataException</c> or <c>IndexOutOfRangeException</c> that gets through is a bug, and so is one of
	/// <c>IndexOutOfRangeException</c>, <c>NullReferenceException</c>, <c>InvalidCastException</c> and
	/// <c>DivideByZeroException</c> that the loaders mapped to one of the documented exceptions: it is rethrown.
	/// </remarks>
	public static void Image(byte[] data)
	{
		try
		{
			using var input = new MemoryStream(data, writable: false);
			using Image image = System.Drawing.Image.FromStream(input);
			foreach (Guid dimension in image.FrameDimensionsList.Take(1))
			{
				var frames = new FrameDimension(dimension);
				int count = image.GetFrameCount(frames);
				if (count > 1)
				{
					image.SelectActiveFrame(frames, 1);
				}
			}

			using var output = new MemoryStream();
			image.Save(output, ImageFormat.Png);
			Interlocked.Increment(ref Accepted);
		}
		catch (Exception e) when (IsInvalidImage(e))
		{
			Interlocked.Increment(ref Rejected);
		}
	}

	/// <summary>
	/// <c>SvgDocument.Load</c> of the bytes, then a render to a bitmap.
	/// </summary>
	/// <remarks>
	/// Documented for invalid input: <see cref="SvgFormatException"/> (not well-formed XML, no usable root element). The
	/// loader reports everything else (limits hit, unsupported features, bad attribute values) as warnings, and the render
	/// never throws for a loaded document.
	/// </remarks>
	public static void Svg(byte[] data)
	{
		SvgDocument document;
		try
		{
			using var input = new MemoryStream(data, writable: false);
			document = SvgDocument.Load(input);
		}
		catch (SvgFormatException)
		{
			Interlocked.Increment(ref Rejected);
			return;
		}

		using Bitmap bitmap = document.ToBitmap(256, 256);
		using Graphics graphics = Graphics.FromImage(bitmap);
		document.Render(graphics, new RectangleF(16, 16, 128, 96));
		Interlocked.Increment(ref Accepted);
	}

	/// <summary>
	/// <c>PrivateFontCollection.AddMemoryFont</c> of the bytes, then, for each family it holds, measuring, drawing and
	/// outlining text in every available style.
	/// </summary>
	/// <remarks>
	/// Documented for invalid input, from loading only: <see cref="FileNotFoundException"/> ("the font is not supported",
	/// as GDI+ reports unsupported data) and <see cref="ArgumentException"/> (no data). Once the font loaded, using it
	/// must not throw.
	/// </remarks>
	public static unsafe void Font(byte[] data)
	{
		using var collection = new PrivateFontCollection();
		try
		{
			fixed (byte* pointer = data)
			{
				collection.AddMemoryFont((IntPtr)pointer, data.Length);
			}
		}
		catch (Exception e) when (e is FileNotFoundException or ArgumentException)
		{
			Interlocked.Increment(ref Rejected);
			return;
		}

		const string text = "Hamburgefonstiv ffi ÀÉÎ السلام שלום देवनागरी 漢字 ☃";
		using var bitmap = new Bitmap(256, 64, PixelFormat.Format32bppPArgb);
		using Graphics graphics = Graphics.FromImage(bitmap);
		using var brush = new SolidBrush(Color.Black);
		foreach (FontFamily family in collection.Families.Take(4))
		{
			foreach (FontStyle style in new[] { FontStyle.Regular, FontStyle.Bold, FontStyle.Italic, FontStyle.Bold | FontStyle.Italic })
			{
				if (!family.IsStyleAvailable(style))
				{
					continue;
				}

				using var font = new System.Drawing.Font(family, 14f, style, GraphicsUnit.Pixel);
				graphics.MeasureString(text, font);
				graphics.DrawString(text, font, brush, new RectangleF(0, 0, 256, 64));
				using var path = new GraphicsPath();
				path.AddString(text, family, (int)style, 14f, new PointF(0, 0), StringFormat.GenericDefault);
			}
		}

		Interlocked.Increment(ref Accepted);
	}

	/// <summary>
	/// <c>new Metafile(Stream)</c> of the bytes (EMF, EMF+ or WMF), then a draw into a bitmap.
	/// </summary>
	/// <remarks>
	/// Documented for invalid input: the same exceptions as <see cref="Image"/>
	/// (<see cref="ArgumentException"/> "Parameter is not valid" first of all).
	/// </remarks>
	public static void Metafile(byte[] data)
	{
		try
		{
			using var input = new MemoryStream(data, writable: false);
			using var metafile = new System.Drawing.Imaging.Metafile(input);
			_ = metafile.GetMetafileHeader();
			using var bitmap = new Bitmap(128, 128, PixelFormat.Format32bppPArgb);
			using Graphics graphics = Graphics.FromImage(bitmap);
			graphics.DrawImage(metafile, 0, 0, 128, 128);
			Interlocked.Increment(ref Accepted);
		}
		catch (Exception e) when (IsInvalidImage(e))
		{
			Interlocked.Increment(ref Rejected);
		}
	}

	/// <summary>
	/// <c>Image.FromStream</c> of a PDF file, its first two pages as pixels, drawn enlarged, and recorded as vectors.
	/// </summary>
	/// <remarks>Documented for invalid input: the same exceptions as <see cref="Image"/>.</remarks>
	public static void Pdf(byte[] data)
	{
		try
		{
			using var input = new MemoryStream(data, writable: false);
			using Image image = System.Drawing.Image.FromStream(input);
			for (int page = 0; page < Math.Min(2, image.GetFrameCount(FrameDimension.Page)); page++)
			{
				image.SelectActiveFrame(FrameDimension.Page, page);
				using var bitmap = new Bitmap(128, 128, PixelFormat.Format32bppPArgb);
				using (Graphics graphics = Graphics.FromImage(bitmap))
				{
					graphics.DrawImage(image, new Rectangle(0, 0, 128, 128), new Rectangle(0, 0, 40, 40), GraphicsUnit.Pixel);
				}

				using var record = new MemoryStream();
				using (var recording = new Metafile(record, IntPtr.Zero, new Rectangle(0, 0, 64, 64), MetafileFrameUnit.Pixel, EmfType.EmfPlusDual))
				using (Graphics graphics = Graphics.FromImage(recording))
				{
					graphics.DrawImage(image, new Rectangle(0, 0, 64, 64));
				}
			}

			// A page can be as large as its file says: only small ones become whole pictures.
			if ((long)image.Width * image.Height <= 1_000_000)
			{
				using var output = new MemoryStream();
				image.Save(output, ImageFormat.Png);
			}

			Interlocked.Increment(ref Accepted);
		}
		catch (Exception e) when (IsInvalidImage(e))
		{
			Interlocked.Increment(ref Rejected);
		}
	}

	/// <summary>
	/// Whether an exception is one the library documents for an invalid image. The loaders map the decoders'
	/// <c>IndexOutOfRangeException</c>, <c>NullReferenceException</c>, <c>InvalidCastException</c> and
	/// <c>DivideByZeroException</c> to <see cref="ArgumentException"/> (or <see cref="ExternalException"/> from .NET 10),
	/// keeping the original as the inner exception: those are decoder bugs the mapping would hide, so such an exception
	/// is not accepted and the fuzzer reports it.
	/// </summary>
	private static bool IsInvalidImage(Exception e)
	{
		if (e is not (ArgumentException or OutOfMemoryException or ExternalException or NotSupportedException))
		{
			return false;
		}

		for (Exception? inner = e.InnerException; inner is not null; inner = inner.InnerException)
		{
			if (inner is IndexOutOfRangeException or NullReferenceException or InvalidCastException or DivideByZeroException)
			{
				return false;
			}
		}

		return true;
	}
}
