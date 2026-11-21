// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;

namespace DrawingCorpus.Cases;

/// <summary>
/// Codecs: encode/decode round trips through Image.Save, decoding of generated PNG/BMP/GIF/ICO files (built here
/// from the format specifications), image properties and malformed input. Includes the earlier invalid-input probe.
/// </summary>
internal static class Codecs
{
	/// <summary>
	/// Registers the cases.
	/// </summary>
	/// <param name="list">The list.</param>
	public static void Register(CaseList list)
	{
		var formats = new (string Name, ImageFormat Format, bool Lossless)[]
		{
			("png", ImageFormat.Png, true),
			("bmp", ImageFormat.Bmp, true),
			("gif", ImageFormat.Gif, false),
			("jpeg", ImageFormat.Jpeg, false),
			("tiff", ImageFormat.Tiff, true),
		};
		var sources = new (string Name, Func<Bitmap> Make)[]
		{
			("argb", () => Util.Pattern(24, 16, alpha: true)),
			("opaque", () => Util.Pattern(24, 16)),
			("rgb24", () => { using Bitmap p = Util.Pattern(24, 16); return p.Clone(new Rectangle(0, 0, 24, 16), PixelFormat.Format24bppRgb); }),
			("indexed8", () => Indexed(PixelFormat.Format8bppIndexed)),
			("indexed1", () => Indexed(PixelFormat.Format1bppIndexed)),
		};
		foreach ((string fname, ImageFormat format, bool lossless) in formats)
		{
			foreach ((string sname, Func<Bitmap> make) in sources)
			{
				list.Add($"codecs/roundtrip-{fname}-{sname}", 24, 16, c =>
				{
					using Bitmap src = make();
					using var ms = new MemoryStream();
					src.Save(ms, format);
					c.Info("bytes", ms.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
					ms.Position = 0;
					var img = (Bitmap)Image.FromStream(ms);
					c.Record("rawformat", FormatName(img.RawFormat));
					c.Record("pixelformat", img.PixelFormat);
					c.Record("size", (SizeF)img.Size);
					c.Record("flags", img.Flags);
					c.Record("hres", img.HorizontalResolution, 0.5);
					c.Record("palette", img.Palette.Entries.Length);
					c.Record("frames", img.GetFrameCount(FrameDimension.Page));
					if (lossless)
					{
						c.HashPixels("pixels", img);
					}

					c.Record("p0", img.GetPixel(0, 0), lossless ? 0 : 24);
					c.Record("p.mid", img.GetPixel(12, 8), lossless ? 0 : 24);
					c.SetImage(img);
				});
			}
		}

		foreach (long q in new long[] { 10, 50, 90, 100 })
		{
			list.Add($"codecs/jpeg-quality-{q}", 64, 48, c =>
			{
				using Bitmap src = Util.Pattern(64, 48);
				ImageCodecInfo jpeg = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Jpeg.Guid);
				object ps = Dyn.EncoderParameters(("Quality", q));
				using var ms = new MemoryStream();
				Dyn.Call(src, "Save", ms, jpeg, ps);
				c.Info("bytes", ms.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
				ms.Position = 0;
				c.SetImage((Bitmap)Image.FromStream(ms));
			}) ;
		}

		list.Add("codecs/encoders-list", c =>
		{
			ImageCodecInfo[] enc = ImageCodecInfo.GetImageEncoders();
			c.Record("encoders", string.Join(",", enc.Select(e => FormatName(new ImageFormat(e.FormatID))).OrderBy(n => n, StringComparer.Ordinal)));
			c.Record("decoders", string.Join(",", ImageCodecInfo.GetImageDecoders().Select(e => FormatName(new ImageFormat(e.FormatID))).OrderBy(n => n, StringComparer.Ordinal)));
			foreach (ImageCodecInfo e in enc)
			{
				c.Info(FormatName(new ImageFormat(e.FormatID)), e.MimeType + " " + e.FilenameExtension);
			}

			c.Record("png.mime", enc.FirstOrDefault(e => e.FormatID == ImageFormat.Png.Guid)?.MimeType);
		});
		list.Add("codecs/tiff-multipage", 40, 20, c =>
		{
			ImageCodecInfo tiff = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Tiff.Guid);
			using Bitmap a = Util.Pattern(20, 20);
			using Bitmap b = Util.RedBlue();
			using var ms = new MemoryStream();
			Dyn.Call(a, "Save", ms, tiff, Dyn.EncoderParameters(("SaveFlag", 18L)));
			Dyn.Call(a, "SaveAdd", b, Dyn.EncoderParameters(("SaveFlag", 23L)));
			Dyn.Call(a, "SaveAdd", Dyn.EncoderParameters(("SaveFlag", 20L)));
			ms.Position = 0;
			using Image img = Image.FromStream(ms);
			c.Record("frames", img.GetFrameCount(FrameDimension.Page));
			img.SelectActiveFrame(FrameDimension.Page, 1);
			c.Record("frame1.size", (SizeF)img.Size);
			c.G.DrawImageUnscaled(img, 0, 0);
		});

		// Generated PNGs (PNG specification, ISO/IEC 15948).
		var pngs = new (string Name, Func<byte[]> Make)[]
		{
			("gray1", () => PngCodec.Build(16, 4, 1, 0, Rows(4, y => new byte[] { (byte)(0xAA >> (y & 1)), 0x0F }))),
			("gray2", () => PngCodec.Build(8, 4, 2, 0, Rows(4, y => new byte[] { 0x1B, (byte)(0xE4 ^ y) }))),
			("gray4", () => PngCodec.Build(8, 4, 4, 0, Rows(4, y => new byte[] { 0x01, 0x23, 0x45, (byte)(0x67 + y) }))),
			("gray8", () => PngCodec.Build(16, 8, 8, 0, Rows(8, y => Enumerable.Range(0, 16).Select(x => (byte)((x * 16) + y)).ToArray()))),
			("gray16", () => PngCodec.Build(4, 2, 16, 0, Rows(2, y => new byte[] { 0x12, 0x34, 0x80, 0x00, 0xFF, 0xFF, 0x00, (byte)(y * 0x40) }))),
			("gray8-trns", () => PngCodec.Build(8, 2, 8, 0, Rows(2, y => Enumerable.Range(0, 8).Select(x => (byte)(x * 32)).ToArray()), new[] { ("tRNS", new byte[] { 0, 64 }) })),
			("rgb8", () => PngCodec.Build(8, 4, 8, 2, Rows(4, y => Enumerable.Range(0, 24).Select(i => (byte)((i * 11) + (y * 50))).ToArray()))),
			("rgb16", () => PngCodec.Build(2, 2, 16, 2, Rows(2, y => Enumerable.Range(0, 12).Select(i => (byte)((i * 23) + y)).ToArray()))),
			("rgb8-trns", () => PngCodec.Build(4, 2, 8, 2, Rows(2, y => new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 0, 0 }), new[] { ("tRNS", new byte[] { 0, 255, 0, 0, 0, 0 }) })),
			("palette1", () => PngCodec.Build(16, 2, 1, 3, Rows(2, y => new byte[] { 0xF0, 0x0F }), new[] { ("PLTE", new byte[] { 255, 0, 0, 0, 0, 255 }) })),
			("palette4", () => PngCodec.Build(8, 2, 4, 3, Rows(2, y => new byte[] { 0x01, 0x23, 0x10, 0x32 }), new[] { ("PLTE", new byte[] { 0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255 }) })),
			("palette8-trns", () => PngCodec.Build(4, 2, 8, 3, Rows(2, y => new byte[] { 0, 1, 2, 3 }), new[] { ("PLTE", new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255, 9, 9, 9 }), ("tRNS", new byte[] { 255, 128, 0 }) })),
			("graya8", () => PngCodec.Build(4, 2, 8, 4, Rows(2, y => new byte[] { 0, 255, 100, 128, 200, 0, 255, (byte)(y * 100) }))),
			("graya16", () => PngCodec.Build(2, 1, 16, 4, Rows(1, y => new byte[] { 0x80, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0x40, 0 }))),
			("rgba8", () => PngCodec.Encode(RgbaImage.FromBitmap(Util.Pattern(16, 8, alpha: true)))),
			("rgba16", () => PngCodec.Build(2, 1, 16, 6, Rows(1, y => new byte[] { 0xFF, 0, 0, 0, 0, 0, 0x80, 0, 0, 0, 0xFF, 0xFF, 0, 0, 0x40, 0 }))),
			("gamma-045", () => PngCodec.Build(8, 1, 8, 2, Rows(1, y => Enumerable.Range(0, 24).Select(i => (byte)(i * 10)).ToArray()), new[] { ("gAMA", BigEndian(45455)) })),
			("gamma-1", () => PngCodec.Build(8, 1, 8, 2, Rows(1, y => Enumerable.Range(0, 24).Select(i => (byte)(i * 10)).ToArray()), new[] { ("gAMA", BigEndian(100000)) })),
			("phys-300dpi", () => PngCodec.Build(2, 2, 8, 0, Rows(2, y => new byte[] { 0, 255 }), new[] { ("pHYs", PhysChunk(11811)) })),
			("adam7", () => PngCodec.Build(9, 9, 8, 2, PngCodec.Adam7(9, 9, Enumerable.Range(0, 243).Select(i => (byte)((i * 7) & 0xFF)).ToArray()), interlaced: true)),
		};
		foreach ((string name, Func<byte[]> make) in pngs)
		{
			list.Add($"codecs/decode-png-{name}", 16, 16, c => Decode(c, make()));
		}

		// Generated BMPs (Windows BITMAPINFOHEADER layouts).
		var bmps = new (string Name, Func<byte[]> Make)[]
		{
			("1bpp", () => Bmp(8, 2, 1, new uint[] { 0x000000, 0xFFFFFF }, Rows(2, y => new byte[] { (byte)(0xA5 ^ y), 0, 0, 0 }))),
			("4bpp", () => Bmp(4, 2, 4, new uint[] { 0xFF0000, 0x00FF00, 0x0000FF, 0x808080 }, Rows(2, y => new byte[] { 0x01, 0x23, 0, 0 }))),
			("8bpp", () => Bmp(4, 2, 8, new uint[] { 0x112233, 0x445566, 0x778899, 0xAABBCC }, Rows(2, y => new byte[] { 0, 1, 2, 3 }))),
			("24bpp", () => Bmp(3, 2, 24, null, Rows(2, y => new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0 }))),
			("24bpp-topdown", () => Bmp(3, -2, 24, null, Rows(2, y => new byte[] { (byte)(y * 200), 0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0 }))),
			("32bpp", () => Bmp(2, 2, 32, null, Rows(2, y => new byte[] { 10, 20, 30, 0, 40, 50, 60, 128 }))),
			("16bpp-555", () => Bmp(2, 1, 16, null, Rows(1, y => new byte[] { 0x1F, 0x00, 0xE0, 0x03 }))),
			("16bpp-565-bitfields", () => BmpBitfields(2, 1, 16, 0xF800, 0x07E0, 0x001F, 0, Rows(1, y => new byte[] { 0x1F, 0x00, 0xE0, 0x07 }))),
			("32bpp-bitfields-alpha", () => BmpBitfields(2, 1, 32, 0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000, Rows(1, y => new byte[] { 255, 0, 0, 128, 0, 0, 255, 255 }))),
			("rle8", () => BmpRle8()),
		};
		foreach ((string name, Func<byte[]> make) in bmps)
		{
			list.Add($"codecs/decode-bmp-{name}", 16, 16, c => Decode(c, make()));
		}

		list.Add("codecs/decode-gif-simple", 16, 16, c => Decode(c, Gif(new[] { 0xFF0000u, 0x00FF00u, 0x0000FFu, 0xFFFFFFu }, 8, 4, Enumerable.Range(0, 32).Select(i => (byte)(i % 4)).ToArray(), transparent: -1)));
		list.Add("codecs/decode-gif-transparent", 16, 16, c => Decode(c, Gif(new[] { 0xFF0000u, 0x00FF00u, 0x0000FFu, 0xFFFFFFu }, 8, 4, Enumerable.Range(0, 32).Select(i => (byte)((i / 3) % 4)).ToArray(), transparent: 3)));
		list.Add("codecs/decode-gif-256", 16, 16, c => Decode(c, Gif(Enumerable.Range(0, 256).Select(i => (uint)((i << 16) | ((255 - i) << 8) | (i * 7 & 0xFF))).ToArray(), 16, 16, Enumerable.Range(0, 256).Select(i => (byte)i).ToArray(), transparent: -1)));
		list.Add("codecs/decode-ico-32bpp", 16, 16, c => Decode(c, Ico()));
		list.Add("codecs/icon-class", 32, 32, c =>
		{
			object icon = Dyn.New("System.Drawing.Icon", new MemoryStream(Ico()));
			c.Try("size", () => Dyn.Get(icon, "Size"));
			using var bmp = (Bitmap)Dyn.Call(icon, "ToBitmap")!;
			c.Record("bitmap.format", bmp.PixelFormat);
			c.Record("p", bmp.GetPixel(1, 1));
			Dyn.Call(c.G, "DrawIcon", icon, 2, 2);
			Dyn.Call(c.G, "DrawIcon", icon, new Rectangle(14, 14, 16, 16));
		});

		// Malformed input (invalid probe).
		var bad = new (string Name, Func<byte[]> Make)[]
		{
			("junk", () => System.Text.Encoding.ASCII.GetBytes("this is not an image at all, just text bytes....")),
			("empty", () => Array.Empty<byte>()),
			("wmf-header-only", () => new byte[] { 0xD7, 0xCD, 0xC6, 0x9A, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 9, 0, 0, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }),
			("png-truncated", () => { byte[] p = PngCodec.Encode(RgbaImage.FromBitmap(Util.Pattern(16, 16))); return p.Take(p.Length / 2).ToArray(); }),
			("png-bad-crc", () => { byte[] p = PngCodec.Encode(RgbaImage.FromBitmap(Util.Pattern(4, 4))); p[29] ^= 0xFF; return p; }),
			("png-signature-only", () => new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
			("bmp-truncated", () => Bmp(3, 2, 24, null, Rows(2, y => new byte[12])).Take(40).ToArray()),
			("bmp-huge-dimensions", () => { byte[] b = Bmp(3, 2, 24, null, Rows(2, y => new byte[12])); BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(18), 1 << 30); return b; }),
			("gif-truncated", () => Gif(new[] { 0u, 0xFFFFFFu }, 4, 4, new byte[16], -1).Take(20).ToArray()),
			("jpeg-soi-only", () => new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 }),
		};
		foreach ((string name, Func<byte[]> make) in bad)
		{
			list.Add($"codecs/invalid-{name}", c =>
			{
				byte[] bytes = make();
				c.Throws("fromstream", () => { using Image i = Image.FromStream(new MemoryStream(bytes)); c.Info("loaded", i.Size.ToString()); });
				c.Throws("bitmap-stream", () => { using var b = new Bitmap(new MemoryStream(bytes)); });
				string file = Path.Combine(Path.GetTempPath(), "corpus-" + Guid.NewGuid().ToString("N") + ".bin");
				File.WriteAllBytes(file, bytes);
				try
				{
					c.Throws("bitmap-path", () => { using var b = new Bitmap(file); });
					c.Throws("fromfile", () => { using Image i = Image.FromFile(file); });
				}
				finally
				{
					File.Delete(file);
				}
			});
		}

		list.Add("codecs/missing-file", c =>
		{
			c.Throws("bitmap", () => new Bitmap("/nonexistent/corpus.png"));
			c.Throws("fromfile", () => Image.FromFile("/nonexistent/corpus.png"));
		});
		list.Add("codecs/save-errors", c =>
		{
			using Bitmap b = Util.RedBlue();
			c.Throws("null-stream", () => b.Save((Stream)null!, ImageFormat.Png));
			c.Throws("null-format", () => b.Save(new MemoryStream(), (ImageFormat)null!));
			c.Throws("memorybmp", () => b.Save(new MemoryStream(), ImageFormat.MemoryBmp));
			c.Throws("readonly-stream", () => b.Save(new MemoryStream(new byte[10], false), ImageFormat.Png));
			string dir = Path.Combine(Path.GetTempPath(), "corpus-" + Guid.NewGuid().ToString("N"));
			c.Throws("missing-folder", () => b.Save(Path.Combine(dir, "x.png")));
		});
		list.Add("codecs/save-by-extension", c =>
		{
			string dir = Path.Combine(Path.GetTempPath(), "corpus-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(dir);
			try
			{
				using Bitmap b = Util.RedBlue();
				foreach (string ext in new[] { "png", "jpg", "bmp", "gif", "tif", "unknown" })
				{
					string f = Path.Combine(dir, "x." + ext);
					c.Throws("save." + ext, () => b.Save(f));
					if (File.Exists(f))
					{
						using Image i = Image.FromFile(f);
						c.Record("format." + ext, FormatName(i.RawFormat));
					}
				}
			}
			finally
			{
				Directory.Delete(dir, true);
			}
		});
		list.Add("codecs/stream-position-and-keepalive", 20, 20, c =>
		{
			byte[] png = PngCodec.Encode(RgbaImage.FromBitmap(Util.Pattern(20, 20)));
			var ms = new MemoryStream();
			ms.Write(new byte[7]);
			ms.Write(png);
			ms.Position = 7;
			using Image img = Image.FromStream(ms);
			c.Record("size", (SizeF)img.Size);
			c.G.DrawImageUnscaled(img, 0, 0);
		});
		list.Add("codecs/fromstream-validate-flags", c =>
		{
			byte[] png = PngCodec.Encode(RgbaImage.FromBitmap(Util.Pattern(8, 8, alpha: true)));
			using var img = (Image)Dyn.CallStatic(typeof(Image), "FromStream", new MemoryStream(png), false, true)!;
			c.Record("flags", img.Flags);
			c.Record("format", img.PixelFormat);
			c.Record("rawformat", FormatName(img.RawFormat));
			c.Record("hres", img.HorizontalResolution);
		});
	}

	private static void Decode(Corpus c, byte[] bytes)
	{
		using var img = (Bitmap)Image.FromStream(new MemoryStream(bytes));
		c.Record("rawformat", FormatName(img.RawFormat));
		c.Record("pixelformat", img.PixelFormat);
		c.Record("size", (SizeF)img.Size);
		c.Record("hres", img.HorizontalResolution, 0.5);
		c.Record("palette", img.Palette.Entries.Length);
		c.HashPixels("pixels", img);
		for (int i = 0; i < Math.Min(4, img.Width); i++)
		{
			c.Record("p" + i, img.GetPixel(i, img.Height - 1));
		}

		c.G.Clear(Color.Transparent);
		c.G.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
		c.G.DrawImage(img, new Rectangle(0, 0, 16, 16), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel);
	}

	private static string FormatName(ImageFormat f)
	{
		foreach (ImageFormat known in new[] { ImageFormat.Png, ImageFormat.Bmp, ImageFormat.Gif, ImageFormat.Jpeg, ImageFormat.Tiff, ImageFormat.Icon, ImageFormat.MemoryBmp, ImageFormat.Emf, ImageFormat.Wmf, ImageFormat.Exif })
		{
			if (known.Guid == f.Guid)
			{
				return known.ToString();
			}
		}

		return f.Guid.ToString();
	}

	private static Bitmap Indexed(PixelFormat pf)
	{
		using Bitmap p = Util.Pattern(24, 16);
		return p.Clone(new Rectangle(0, 0, 24, 16), pf);
	}

	private static List<byte[]> Rows(int n, Func<int, byte[]> row) => Enumerable.Range(0, n).Select(row).ToList();

	private static byte[] BigEndian(int v)
	{
		var b = new byte[4];
		BinaryPrimitives.WriteInt32BigEndian(b, v);
		return b;
	}

	private static byte[] PhysChunk(int pixelsPerMetre)
	{
		var b = new byte[9];
		BinaryPrimitives.WriteInt32BigEndian(b, pixelsPerMetre);
		BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(4), pixelsPerMetre);
		b[8] = 1;
		return b;
	}

	/// <summary>
	/// Builds a BMP with a BITMAPINFOHEADER. Rows are given top to bottom, already padded to 4 bytes; a negative
	/// height writes a top-down file.
	/// </summary>
	private static byte[] Bmp(int width, int height, int bpp, uint[]? palette, List<byte[]> rows)
	{
		int paletteBytes = (palette?.Length ?? 0) * 4;
		int pixelBytes = rows.Sum(r => r.Length);
		int offset = 14 + 40 + paletteBytes;
		var b = new byte[offset + pixelBytes];
		b[0] = (byte)'B';
		b[1] = (byte)'M';
		BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(2), b.Length);
		BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(10), offset);
		BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(14), 40);
		BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(18), width);
		BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(22), height);
		BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(26), 1);
		BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(28), (short)bpp);
		BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(34), pixelBytes);
		BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(38), 2835);
		BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(42), 2835);
		BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(46), palette?.Length ?? 0);
		for (int i = 0; i < (palette?.Length ?? 0); i++)
		{
			BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(54 + (i * 4)), palette![i]);
		}

		int pos = offset;
		IEnumerable<byte[]> ordered = height < 0 ? rows : Enumerable.Reverse(rows);
		foreach (byte[] row in ordered)
		{
			row.CopyTo(b, pos);
			pos += row.Length;
		}

		return b;
	}

	private static byte[] BmpBitfields(int width, int height, int bpp, uint r, uint g, uint bl, uint a, List<byte[]> rows)
	{
		// BITMAPV4-style masks after a 40-byte header (BI_BITFIELDS = 3); alpha mask needs the V4 header, so use 108 bytes.
		int header = 108;
		int pixelBytes = rows.Sum(x => x.Length);
		int offset = 14 + header;
		var b = new byte[offset + pixelBytes];
		b[0] = (byte)'B';
		b[1] = (byte)'M';
		BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(2), b.Length);
		BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(10), offset);
		BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(14), header);
		BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(18), width);
		BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(22), height);
		BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(26), 1);
		BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(28), (short)bpp);
		BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(30), 3);
		BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(34), pixelBytes);
		BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(54), r);
		BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(58), g);
		BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(62), bl);
		BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(66), a);
		BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(70), 0x73524742); // LCS_sRGB
		int pos = offset;
		foreach (byte[] row in Enumerable.Reverse(rows))
		{
			row.CopyTo(b, pos);
			pos += row.Length;
		}

		return b;
	}

	private static byte[] BmpRle8()
	{
		// 6x2, palette of 3; row 0 (bottom): run of 4 x idx1, absolute 2 pixels (2,0); end of line; row 1: run 6 x idx2; end of bitmap.
		byte[] data = { 4, 1, 0, 2, 2, 0, 0, 0, 6, 2, 0, 1 };
		byte[] b = Bmp(6, 2, 8, new uint[] { 0x000000, 0xFF8000, 0x0080FF }, new List<byte[]> { data });
		BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(30), 1);
		return b;
	}

	/// <summary>
	/// Builds a GIF89a with a global color table, one image and LZW data that uses literal codes only, sending a clear
	/// code before the code size would grow (GIF89a specification, appendix F).
	/// </summary>
	private static byte[] Gif(uint[] palette, int width, int height, byte[] indices, int transparent)
	{
		int bits = 1;
		while ((1 << bits) < palette.Length)
		{
			bits++;
		}

		var o = new MemoryStream();
		o.Write("GIF89a"u8);
		Span<byte> lsd = stackalloc byte[7];
		BinaryPrimitives.WriteUInt16LittleEndian(lsd, (ushort)width);
		BinaryPrimitives.WriteUInt16LittleEndian(lsd[2..], (ushort)height);
		lsd[4] = (byte)(0x80 | ((bits - 1) << 4) | (bits - 1));
		o.Write(lsd);
		for (int i = 0; i < 1 << bits; i++)
		{
			uint p = i < palette.Length ? palette[i] : 0;
			o.WriteByte((byte)(p >> 16));
			o.WriteByte((byte)(p >> 8));
			o.WriteByte((byte)p);
		}

		if (transparent >= 0)
		{
			o.Write(new byte[] { 0x21, 0xF9, 4, 1, 0, 0, (byte)transparent, 0 });
		}

		o.WriteByte(0x2C);
		o.Write(new byte[4]);
		Span<byte> dims = stackalloc byte[4];
		BinaryPrimitives.WriteUInt16LittleEndian(dims, (ushort)width);
		BinaryPrimitives.WriteUInt16LittleEndian(dims[2..], (ushort)height);
		o.Write(dims);
		o.WriteByte(0);
		int minCode = Math.Max(2, bits);
		o.WriteByte((byte)minCode);
		int clear = 1 << minCode;
		int codeSize = minCode + 1;
		var codes = new List<int> { clear };
		int sinceClear = 0;
		int limit = (1 << codeSize) - clear - 3;
		foreach (byte idx in indices)
		{
			if (sinceClear == limit)
			{
				codes.Add(clear);
				sinceClear = 0;
			}

			codes.Add(idx);
			sinceClear++;
		}

		codes.Add(clear + 1);
		var packed = new List<byte>();
		int acc = 0, n = 0;
		foreach (int code in codes)
		{
			acc |= code << n;
			n += codeSize;
			while (n >= 8)
			{
				packed.Add((byte)acc);
				acc >>= 8;
				n -= 8;
			}
		}

		if (n > 0)
		{
			packed.Add((byte)acc);
		}

		for (int i = 0; i < packed.Count; i += 255)
		{
			int len = Math.Min(255, packed.Count - i);
			o.WriteByte((byte)len);
			o.Write(packed.GetRange(i, len).ToArray());
		}

		o.WriteByte(0);
		o.WriteByte(0x3B);
		return o.ToArray();
	}

	/// <summary>
	/// Builds an ICO with one 8x8 32bpp DIB image (XOR mask with alpha, AND mask).
	/// </summary>
	private static byte[] Ico()
	{
		const int w = 8;
		var dib = new MemoryStream();
		var hdr = new byte[40];
		BinaryPrimitives.WriteInt32LittleEndian(hdr, 40);
		BinaryPrimitives.WriteInt32LittleEndian(hdr.AsSpan(4), w);
		BinaryPrimitives.WriteInt32LittleEndian(hdr.AsSpan(8), w * 2);
		BinaryPrimitives.WriteInt16LittleEndian(hdr.AsSpan(12), 1);
		BinaryPrimitives.WriteInt16LittleEndian(hdr.AsSpan(14), 32);
		dib.Write(hdr);
		for (int y = w - 1; y >= 0; y--)
		{
			for (int x = 0; x < w; x++)
			{
				byte alpha = (byte)(x == 0 ? 0 : 255 - (y * 20));
				dib.Write(new byte[] { (byte)(x * 30), (byte)(y * 30), 200, alpha });
			}
		}

		dib.Write(new byte[w * 4]);
		byte[] image = dib.ToArray();
		var o = new MemoryStream();
		o.Write(new byte[] { 0, 0, 1, 0, 1, 0 });
		o.Write(new byte[] { w, w, 0, 0, 1, 0, 32, 0 });
		Span<byte> le = stackalloc byte[8];
		BinaryPrimitives.WriteInt32LittleEndian(le, image.Length);
		BinaryPrimitives.WriteInt32LittleEndian(le[4..], 22);
		o.Write(le);
		o.Write(image);
		return o.ToArray();
	}
}
