// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;

namespace DrawingCorpus.Cases;

/// <summary>
/// Image.GetThumbnailImage of JPEG files that carry an EXIF thumbnail (IFD1 JPEGInterchangeFormat/Length, EXIF 2.3
/// section 4.5.4). GDI+ documents that the embedded thumbnail is scaled to the requested size instead of the image.
/// The files are built here: the image (red | green halves) and the thumbnail (blue over yellow, a different layout)
/// are encoded with the engine's own JPEG encoder from flat 16-pixel-aligned blocks, so both engines get nearly the
/// same pixels, and an APP1 EXIF segment with IFD0 and IFD1 is inserted after SOI. The recorded "source" says which
/// picture the thumbnail shows.
/// </summary>
internal static class Thumbnails
{
	private const int MainWidth = 320;
	private const int MainHeight = 240;

	/// <summary>
	/// Registers the cases.
	/// </summary>
	/// <param name="list">The list.</param>
	public static void Register(CaseList list)
	{
		Add(list, "codecs/thumbnail-exif-embedded", 80, 60, Mutation.None, 160, 120);
		Add(list, "codecs/thumbnail-exif-same-size", 160, 120, Mutation.None, 160, 120);
		Add(list, "codecs/thumbnail-exif-upscale", 240, 180, Mutation.None, 160, 120);
		Add(list, "codecs/thumbnail-exif-aspect-square", 60, 60, Mutation.None, 160, 120);
		Add(list, "codecs/thumbnail-exif-aspect-portrait-thumb", 80, 60, Mutation.None, 96, 128);
		Add(list, "codecs/thumbnail-exif-default-size", 0, 0, Mutation.None, 160, 120);
		Add(list, "codecs/thumbnail-exif-corrupt-data", 80, 60, Mutation.CorruptData, 160, 120);
		Add(list, "codecs/thumbnail-exif-length-out-of-range", 80, 60, Mutation.LengthOutOfRange, 160, 120);
		Add(list, "codecs/thumbnail-exif-offset-zero", 80, 60, Mutation.OffsetZero, 160, 120);
		Add(list, "codecs/thumbnail-exif-not-jpeg", 80, 60, Mutation.NotJpeg, 160, 120);
		Add(list, "codecs/thumbnail-exif-truncated-ifd1", 80, 60, Mutation.TruncatedIfd1, 160, 120);
		Add(list, "codecs/thumbnail-exif-removed-property", 80, 60, Mutation.RemoveProperty, 160, 120);
		Add(list, "codecs/thumbnail-exif-after-drawing", 80, 60, Mutation.DrawFirst, 160, 120);
		Add(list, "codecs/thumbnail-exif-none", 80, 60, Mutation.NoExif, 160, 120);
		list.Add("codecs/thumbnail-exif-bitmap-copy", 80, 60, c =>
		{
			// A Bitmap made from the loaded JPEG is a memory bitmap: is the property (and so the thumbnail) carried over?
			using var ms = new MemoryStream(Build(Mutation.None, 160, 120));
			using var jpeg = (Bitmap)Image.FromStream(ms);
			using var copy = new Bitmap(jpeg);
			c.Record("copy.has-thumbnail-property", Array.IndexOf(copy.PropertyIdList, 0x501B) >= 0);
			Thumbnail(c, copy, 80, 60);
		});
	}

	private enum Mutation
	{
		None,
		CorruptData,
		LengthOutOfRange,
		OffsetZero,
		NotJpeg,
		TruncatedIfd1,
		RemoveProperty,
		DrawFirst,
		NoExif,
	}

	private static void Add(CaseList list, string id, int width, int height, Mutation mutation, int thumbWidth, int thumbHeight)
	{
		list.Add(id, width == 0 ? 120 : width, height == 0 ? 120 : height, c =>
		{
			byte[] file = Build(mutation, thumbWidth, thumbHeight);
			c.Info("bytes", file.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
			using var ms = new MemoryStream(file);
			using var image = (Bitmap)Image.FromStream(ms);
			c.Record("has-thumbnail-property", Array.IndexOf(image.PropertyIdList, 0x501B) >= 0);
			if (mutation == Mutation.RemoveProperty)
			{
				c.Try("remove", () =>
				{
					image.RemovePropertyItem(0x501B);
					return true;
				});
			}
			else if (mutation == Mutation.DrawFirst)
			{
				using Graphics g = Graphics.FromImage(image);
				g.FillRectangle(Brushes.Black, 0, 0, MainWidth, MainHeight);
			}

			Thumbnail(c, image, width, height);
		});
	}

	private static void Thumbnail(Corpus c, Image image, int width, int height)
	{
		Image? thumb = null;
		c.Try("thumb.size", () =>
		{
			thumb = image.GetThumbnailImage(width, height, null, IntPtr.Zero);
			return thumb.Size;
		});
		if (thumb == null)
		{
			return;
		}

		using (thumb)
		{
			var bitmap = new Bitmap(thumb);
			c.Record("thumb.pixelformat", thumb.PixelFormat);
			c.Record("source", Classify(bitmap));
			c.SetImage(bitmap);
		}
	}

	/// <summary>Says which picture a thumbnail shows: red | green halves (the image) or blue over yellow (the thumbnail).</summary>
	private static string Classify(Bitmap bitmap)
	{
		Color topLeft = bitmap.GetPixel(bitmap.Width / 4, bitmap.Height / 4);
		Color bottomRight = bitmap.GetPixel(bitmap.Width * 3 / 4, bitmap.Height * 3 / 4);
		if (topLeft.B > 150 && topLeft.R < 100 && bottomRight.R > 150 && bottomRight.G > 150 && bottomRight.B < 100)
		{
			return "embedded";
		}

		if (topLeft.R > 150 && topLeft.G < 100 && bottomRight.G > 100 && bottomRight.R < 100)
		{
			return "image";
		}

		if (topLeft.R < 40 && topLeft.G < 40 && topLeft.B < 40)
		{
			return "drawn";
		}

		return $"other {topLeft.R},{topLeft.G},{topLeft.B} / {bottomRight.R},{bottomRight.G},{bottomRight.B}";
	}

	/// <summary>Builds the JPEG file with its EXIF thumbnail (and the mutation).</summary>
	private static byte[] Build(Mutation mutation, int thumbWidth, int thumbHeight)
	{
		byte[] main = Encode(MainWidth, MainHeight, (x, y, w, h) => x < w / 2 ? Color.Red : Color.Lime);
		if (mutation == Mutation.NoExif)
		{
			return main;
		}

		byte[] thumb = Encode(thumbWidth, thumbHeight, (x, y, w, h) => y < h / 2 ? Color.Blue : Color.Yellow);
		if (mutation == Mutation.CorruptData)
		{
			// SOI kept, everything after it garbage.
			for (int i = 2; i < thumb.Length; i++)
			{
				thumb[i] = (byte)(i * 37);
			}
		}
		else if (mutation == Mutation.NotJpeg)
		{
			thumb[0] = 0x89;
			thumb[1] = (byte)'P';
		}

		// TIFF (little-endian): header, IFD0 (Orientation), IFD1 (Compression, JPEGInterchangeFormat, Length), thumbnail.
		const int ifd0 = 8;
		const int ifd1 = ifd0 + 2 + 12 + 4;
		const int thumbOffset = ifd1 + 2 + (3 * 12) + 4;
		byte[] tiff = new byte[thumbOffset + thumb.Length];
		tiff[0] = (byte)'I';
		tiff[1] = (byte)'I';
		BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(2), 42);
		BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(4), ifd0);
		BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(ifd0), 1);
		Entry(tiff, ifd0 + 2, 0x0112, 3, 1, 1);
		BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(ifd0 + 2 + 12), ifd1);
		BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(ifd1), 3);
		Entry(tiff, ifd1 + 2, 0x0103, 3, 1, 6);
		uint offset = mutation == Mutation.OffsetZero ? 0u : thumbOffset;
		uint length = mutation == Mutation.LengthOutOfRange ? (uint)thumb.Length + 1000 : (uint)thumb.Length;
		Entry(tiff, ifd1 + 2 + 12, 0x0201, 4, 1, offset);
		Entry(tiff, ifd1 + 2 + 24, 0x0202, 4, 1, length);
		BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(ifd1 + 2 + 36), 0);
		thumb.CopyTo(tiff, thumbOffset);
		if (mutation == Mutation.TruncatedIfd1)
		{
			// The IFD1 entry count claims far more entries than the segment holds.
			BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(ifd1), 0xFFFF);
		}

		// APP1: marker, big-endian length (itself included), "Exif\0\0", TIFF; inserted right after SOI.
		byte[] app1 = new byte[4 + 6 + tiff.Length];
		app1[0] = 0xFF;
		app1[1] = 0xE1;
		BinaryPrimitives.WriteUInt16BigEndian(app1.AsSpan(2), checked((ushort)(app1.Length - 2)));
		"Exif\0\0"u8.CopyTo(app1.AsSpan(4));
		tiff.CopyTo(app1, 10);
		byte[] file = new byte[main.Length + app1.Length];
		main.AsSpan(0, 2).CopyTo(file);
		app1.CopyTo(file, 2);
		main.AsSpan(2).CopyTo(file.AsSpan(2 + app1.Length));
		return file;
	}

	private static void Entry(byte[] tiff, int at, int tag, int type, uint count, uint value)
	{
		BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(at), (ushort)tag);
		BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(at + 2), (ushort)type);
		BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(at + 4), count);
		if (type == 3)
		{
			BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(at + 8), (ushort)value);
		}
		else
		{
			BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(at + 8), value);
		}
	}

	private static byte[] Encode(int width, int height, Func<int, int, int, int, Color> color)
	{
		using var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			for (int y = 0; y < height; y += 16)
			{
				for (int x = 0; x < width; x += 16)
				{
					using var brush = new SolidBrush(color(x, y, width, height));
					g.FillRectangle(brush, x, y, 16, 16);
				}
			}
		}

		using var ms = new MemoryStream();
		bitmap.Save(ms, ImageFormat.Jpeg);
		return ms.ToArray();
	}
}
