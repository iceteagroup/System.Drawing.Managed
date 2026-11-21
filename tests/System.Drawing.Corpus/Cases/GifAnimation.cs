// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text;

namespace DrawingCorpus.Cases;

/// <summary>
/// GIF and animated GIF (ids <c>codecs/gif-*</c>): frame dimensions and counts, the composited frame of every
/// disposal method, transparency, offsets, interlacing, local and global palettes and the logical-screen background,
/// the GIF property items (id, type, length, value), pixel formats and palettes, LockBits of a frame,
/// <c>ImageAnimator.CanAnimate</c>, and what GDI+ does with <c>SaveAdd</c> for GIF and with a GIF saved again. The
/// files are written here byte by byte from the GIF89a specification and the NETSCAPE2.0 looping extension.
/// </summary>
internal static class GifAnimation
{
	private static readonly uint[] Rgbw = { 0xFF0000, 0x00FF00, 0x0000FF, 0xFFFFFF };

	/// <summary>
	/// Registers the cases.
	/// </summary>
	/// <param name="list">The list.</param>
	public static void Register(CaseList list)
	{
		list.Add("codecs/gif-still-frames", c => Describe(c, Still()));
		list.Add("codecs/gif-anim-frames", c => Describe(c, Disposals(1)));

		// Each disposal method: frame 0 fills the 4 x 4 screen red, frame 1 draws a 2 x 2 white square with one
		// transparent pixel at (1, 1) with the disposal under test, frame 2 draws one green pixel at (3, 3).
		foreach ((string name, int disposal) in new[] { ("none", 0), ("keep", 1), ("background", 2), ("previous", 3) })
		{
			list.Add($"codecs/gif-anim-disposal-{name}", 48, 16, c => Frames(c, Disposals(disposal)));
		}

		// The first image smaller than the screen, at an offset, over a background colour index of 2 (blue).
		list.Add("codecs/gif-anim-offsets", 48, 16, c => Frames(c, new GifWriter(4, 4, Rgbw, background: 2).Loop(0)
			.Control(1, 10).Image(1, 1, 2, 2, new byte[] { 0, 1, 1, 0 })
			.Control(2, 10).Image(0, 0, 1, 4, new byte[] { 3, 3, 3, 3 })
			.Control(0, 10).Image(3, 0, 1, 1, new byte[] { 1 })
			.ToArray()));

		// Interlaced frames (4 passes) and a local colour table.
		list.Add("codecs/gif-anim-interlaced-local", 32, 32, c => Frames(c, new GifWriter(8, 8, Rgbw).Loop(3)
			.Control(1, 5).Image(0, 0, 8, 8, Enumerable.Range(0, 64).Select(i => (byte)(i / 8 % 4)).ToArray(), interlaced: true)
			.Control(1, 5).Image(2, 2, 4, 4, Enumerable.Range(0, 16).Select(i => (byte)(i % 4)).ToArray(), local: new uint[] { 0x808080, 0x00FFFF, 0xFF00FF, 0x000000 }, interlaced: true)
			.ToArray()));

		// A transparent single image: palette alpha, IndexTransparent, pixels.
		list.Add("codecs/gif-still-transparent", 16, 16, c => Describe(c, new GifWriter(4, 2, Rgbw)
			.Control(0, 0, transparent: 3).Image(0, 0, 4, 2, new byte[] { 0, 1, 2, 3, 3, 2, 1, 0 }).ToArray()));

		list.Add("codecs/gif-anim-properties", c =>
		{
			foreach ((string name, byte[] file) in new[] { ("still", Still()), ("anim", Disposals(1)), ("noloop", NoLoop()) })
			{
				using Image img = Image.FromStream(new MemoryStream(file));
				c.Record(name + ".ids", string.Join(",", img.PropertyIdList.Select(id => id.ToString("X4", CultureInfo.InvariantCulture))));
				foreach (PropertyItem item in img.PropertyItems)
				{
					string key = name + "." + item.Id.ToString("X4", CultureInfo.InvariantCulture);
					c.Record(key + ".type", item.Type);
					c.Record(key + ".len", item.Len);
					c.Record(key + ".value", Convert.ToHexString(item.Value ?? Array.Empty<byte>()));
				}
			}
		});

		list.Add("codecs/gif-anim-lockbits", 16, 16, c =>
		{
			using var img = (Bitmap)Image.FromStream(new MemoryStream(Disposals(3)));
			img.SelectActiveFrame(FrameDimension.Time, 1);
			c.Record("pixelformat", img.PixelFormat);
			c.Record("palette", img.Palette.Entries.Length);
			c.Try("native", () =>
			{
				BitmapData data = img.LockBits(new Rectangle(0, 0, img.Width, img.Height), ImageLockMode.ReadOnly, img.PixelFormat);
				try
				{
					return data.PixelFormat + " " + data.Stride.ToString(CultureInfo.InvariantCulture);
				}
				finally
				{
					img.UnlockBits(data);
				}
			});
			c.HashPixels("argb", img);
			c.G.Clear(Color.Transparent);
			c.G.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
			c.G.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
			c.G.DrawImage(img, new Rectangle(0, 0, 16, 16), 0, 0, 4, 4, GraphicsUnit.Pixel);
		});

		list.Add("codecs/gif-imageanimator-cananimate", c =>
		{
			Type animator = Dyn.Type("System.Drawing.ImageAnimator");
			using Image still = Image.FromStream(new MemoryStream(Still()));
			using Image anim = Image.FromStream(new MemoryStream(Disposals(1)));
			using var memory = new Bitmap(4, 4);
			c.Try("still", () => Dyn.CallStatic(animator, "CanAnimate", still));
			c.Try("anim", () => Dyn.CallStatic(animator, "CanAnimate", anim));
			c.Try("bitmap", () => Dyn.CallStatic(animator, "CanAnimate", memory));
			c.Try("null", () => Dyn.CallStatic(animator, "CanAnimate", new object?[] { null }));
		});

		list.Add("codecs/gif-frame-dimension-errors", c =>
		{
			using Image gif = Image.FromStream(new MemoryStream(Disposals(1)));
			using var memory = new Bitmap(4, 4);
			using var png = new MemoryStream();
			memory.Save(png, ImageFormat.Png);
			png.Position = 0;
			using Image pngImage = Image.FromStream(png);
			c.Record("memory.dims", string.Join(",", memory.FrameDimensionsList.Select(Dimension)));
			c.Try("memory.time", () => memory.GetFrameCount(FrameDimension.Time));
			c.Try("png.time", () => pngImage.GetFrameCount(FrameDimension.Time));
			c.Try("png.select-time", () => pngImage.SelectActiveFrame(FrameDimension.Time, 0));
			c.Try("gif.select-page", () => gif.SelectActiveFrame(FrameDimension.Page, 0));
			c.Try("gif.select-resolution", () => gif.SelectActiveFrame(FrameDimension.Resolution, 0));
			c.Try("gif.select-past-end", () => gif.SelectActiveFrame(FrameDimension.Time, 3));
			c.Try("gif.select-negative", () => gif.SelectActiveFrame(FrameDimension.Time, -1));
			c.Try("gif.active-after", () => ((Bitmap)gif).GetPixel(3, 3));
		});

		// What GDI+ does with SaveAdd for GIF: the documentation says SaveAdd cannot add frames to an animated GIF.
		list.Add("codecs/gif-saveadd-stream", 48, 16, c => SaveAdd(c, file: false));
		list.Add("codecs/gif-saveadd-file", 48, 16, c => SaveAdd(c, file: true));

		// An animated GIF loaded from a file and saved again as GIF (no encoder parameters).
		list.Add("codecs/gif-anim-resave", 48, 16, c =>
		{
			using Image img = Image.FromStream(new MemoryStream(Disposals(1)));
			img.SelectActiveFrame(FrameDimension.Time, 1);
			using var ms = new MemoryStream();
			img.Save(ms, ImageFormat.Gif);
			c.Info("bytes", ms.Length.ToString(CultureInfo.InvariantCulture));
			ms.Position = 0;
			Frames(c, ms.ToArray());
		});

		// The GIF encoder: palettes and transparency of what it writes.
		list.Add("codecs/gif-encode-argb-transparent", 16, 16, c =>
		{
			using var src = new Bitmap(4, 4, PixelFormat.Format32bppArgb);
			for (int i = 0; i < 16; i++)
			{
				src.SetPixel(i % 4, i / 4, i % 3 == 0 ? Color.Transparent : i % 3 == 1 ? Color.FromArgb(255, 200, 30, 30) : Color.FromArgb(128, 0, 0, 255));
			}

			Encoded(c, src);
		});
		list.Add("codecs/gif-encode-indexed-transparent", 16, 16, c =>
		{
			using Image src = Image.FromStream(new MemoryStream(new GifWriter(4, 1, Rgbw).Control(0, 0, transparent: 3).Image(0, 0, 4, 1, new byte[] { 0, 1, 2, 3 }).ToArray()));
			Encoded(c, (Bitmap)src);
		});
		list.Add("codecs/gif-encode-indexed4", 16, 16, c =>
		{
			using Image src = Image.FromStream(new MemoryStream(Still()));
			Encoded(c, (Bitmap)src);
		});
	}

	/// <summary>A 4 x 2 still image with a 4-colour global table, no extension.</summary>
	private static byte[] Still() => new GifWriter(4, 2, Rgbw).Image(0, 0, 4, 2, new byte[] { 0, 1, 2, 3, 3, 2, 1, 0 }).ToArray();

	/// <summary>Two frames without a NETSCAPE2.0 extension.</summary>
	private static byte[] NoLoop() => new GifWriter(2, 1, Rgbw)
		.Control(1, 7).Image(0, 0, 2, 1, new byte[] { 0, 1 })
		.Control(1, 0).Image(0, 0, 2, 1, new byte[] { 2, 3 })
		.ToArray();

	/// <summary>Three frames; frame 1 has the disposal method under test (see the registration).</summary>
	private static byte[] Disposals(int disposal) => new GifWriter(4, 4, Rgbw).Loop(0)
		.Control(1, 10).Image(0, 0, 4, 4, Enumerable.Repeat((byte)0, 16).ToArray())
		.Control(disposal, 20, transparent: 1).Image(1, 1, 2, 2, new byte[] { 1, 3, 3, 3 })
		.Control(0, 30).Image(3, 3, 1, 1, new byte[] { 1 })
		.ToArray();

	/// <summary>Records the frame structure and image facts of a GIF.</summary>
	private static void Describe(Corpus c, byte[] file)
	{
		using var img = (Bitmap)Image.FromStream(new MemoryStream(file));
		c.Record("dims", string.Join(",", img.FrameDimensionsList.Select(Dimension)));
		c.Try("frames.time", () => img.GetFrameCount(FrameDimension.Time));
		c.Try("frames.page", () => img.GetFrameCount(FrameDimension.Page));
		c.Try("select.time0", () => img.SelectActiveFrame(FrameDimension.Time, 0));
		c.Record("pixelformat", img.PixelFormat);
		c.Record("size", (SizeF)img.Size);
		c.Record("flags", img.Flags);
		c.Record("hres", img.HorizontalResolution, 0.5);
		c.Record("palette", img.Palette.Entries.Length);
		c.Record("palette.flags", img.Palette.Flags);
		c.Record("palette.entries", Colors(img.Palette.Entries.Take(8)));
		c.Record("pixels", PixelString(img));
		c.G.Clear(Color.Transparent);
		c.G.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
		c.G.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
		c.G.DrawImage(img, new Rectangle(0, 0, img.Width * 4, img.Height * 4), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel);
	}

	/// <summary>Records every frame (pixels as text, format) and draws them side by side, 4 × enlarged.</summary>
	private static void Frames(Corpus c, byte[] file)
	{
		using var img = (Bitmap)Image.FromStream(new MemoryStream(file));
		int count = img.GetFrameCount(FrameDimension.Time);
		c.Record("frames", count);
		c.Record("size", (SizeF)img.Size);
		c.G.Clear(Color.Transparent);
		c.G.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
		c.G.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
		int scale = Math.Max(1, 16 / Math.Max(img.Width, img.Height));
		for (int i = 0; i < count; i++)
		{
			img.SelectActiveFrame(FrameDimension.Time, i);
			string key = "f" + i.ToString(CultureInfo.InvariantCulture);
			c.Record(key + ".pixelformat", img.PixelFormat);
			c.Record(key + ".palette", img.Palette.Entries.Length);
			c.Record(key + ".pixels", PixelString(img));
			c.G.DrawImage(img, new Rectangle(i * img.Width * scale, 0, img.Width * scale, img.Height * scale), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel);
		}

		PropertyItem? delay = img.PropertyIdList.Contains(0x5100) ? img.GetPropertyItem(0x5100) : null;
		c.Record("delays", delay?.Value == null ? "(none)" : Convert.ToHexString(delay.Value));
		PropertyItem? loop = img.PropertyIdList.Contains(0x5101) ? img.GetPropertyItem(0x5101) : null;
		c.Record("loop", loop?.Value == null ? "(none)" : Convert.ToHexString(loop.Value));
	}

	/// <summary>Saves three frames with Save(MultiFrame), SaveAdd(FrameDimensionTime) and SaveAdd(Flush).</summary>
	private static void SaveAdd(Corpus c, bool file)
	{
		ImageCodecInfo gif = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Gif.Guid);
		using Bitmap first = Solid(Color.Red);
		using Bitmap second = Solid(Color.Lime);
		using Bitmap third = Solid(Color.Blue);
		c.Try("encoder-params", () => Describe(Dyn.Call(first, "GetEncoderParameterList", gif.Clsid)));
		string path = Path.Combine(Path.GetTempPath(), "corpus-gif-saveadd-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture) + ".gif");
		var ms = new MemoryStream();
		try
		{
			c.Try("save", () => file
				? Dyn.Call(first, "Save", path, gif, Dyn.EncoderParameters(("SaveFlag", 18L))) ?? "ok"
				: Dyn.Call(first, "Save", ms, gif, Dyn.EncoderParameters(("SaveFlag", 18L))) ?? "ok");
			c.Try("add1", () => Dyn.Call(first, "SaveAdd", second, Dyn.EncoderParameters(("SaveFlag", 21L))) ?? "ok");
			c.Try("add2", () => Dyn.Call(first, "SaveAdd", third, Dyn.EncoderParameters(("SaveFlag", 21L))) ?? "ok");
			c.Try("flush", () => Dyn.Call(first, "SaveAdd", Dyn.EncoderParameters(("SaveFlag", 20L))) ?? "ok");
			first.Dispose(); // closes a file GDI+ may still hold open
			byte[] bytes = file ? (File.Exists(path) ? File.ReadAllBytes(path) : Array.Empty<byte>()) : ms.ToArray();
			c.Record("bytes>0", bytes.Length > 0);
			if (bytes.Length > 0)
			{
				Frames(c, bytes);
			}
		}
		finally
		{
			first.Dispose();
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
	}

	/// <summary>Saves a bitmap as GIF and records what loads back.</summary>
	private static void Encoded(Corpus c, Bitmap src)
	{
		using var ms = new MemoryStream();
		src.Save(ms, ImageFormat.Gif);
		ms.Position = 0;
		using var img = (Bitmap)Image.FromStream(ms);
		c.Record("pixelformat", img.PixelFormat);
		c.Record("flags", img.Flags);
		c.Record("palette", img.Palette.Entries.Length);
		ColorPalette palette = img.Palette;
		c.Record("palette.transparent", string.Join(",", Enumerable.Range(0, palette.Entries.Length).Where(i => palette.Entries[i].A == 0).Select(i => i.ToString(CultureInfo.InvariantCulture))));
		c.Record("palette.entries", Colors(palette.Entries.Take(8)));
		c.Record("ids", string.Join(",", img.PropertyIdList.Select(id => id.ToString("X4", CultureInfo.InvariantCulture))));
		c.Try("transparent-index", () => Convert.ToHexString(img.GetPropertyItem(0x5104)?.Value ?? Array.Empty<byte>()));
		c.Record("pixels", PixelString(img));
		c.G.Clear(Color.Transparent);
		c.G.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
		c.G.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
		c.G.DrawImage(img, new Rectangle(0, 0, img.Width * 4, img.Height * 4), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel);
	}

	private static string Describe(object? parameters)
	{
		if (parameters == null)
		{
			return "(null)";
		}

		var array = (Array)parameters.GetType().GetProperty("Param")!.GetValue(parameters)!;
		var parts = new List<string>();
		foreach (object? p in array)
		{
			if (p == null)
			{
				continue;
			}

			object encoder = p.GetType().GetProperty("Encoder")!.GetValue(p)!;
			Guid guid = (Guid)encoder.GetType().GetProperty("Guid")!.GetValue(encoder)!;
			object values = p.GetType().GetProperty("NumberOfValues")!.GetValue(p)!;
			parts.Add(guid.ToString() + "x" + Convert.ToString(values, CultureInfo.InvariantCulture));
		}

		return string.Join(";", parts);
	}

	private static Bitmap Solid(Color color)
	{
		var bitmap = new Bitmap(4, 4);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(color);
		return bitmap;
	}

	private static string Dimension(Guid guid)
		=> guid == FrameDimension.Time.Guid ? "Time" : guid == FrameDimension.Page.Guid ? "Page" : guid == FrameDimension.Resolution.Guid ? "Resolution" : guid.ToString();

	private static string Colors(IEnumerable<Color> colors)
		=> string.Join(",", colors.Select(col => col.ToArgb().ToString("X8", CultureInfo.InvariantCulture)));

	private static string PixelString(Bitmap img)
	{
		var text = new StringBuilder();
		for (int y = 0; y < img.Height; y++)
		{
			for (int x = 0; x < img.Width; x++)
			{
				text.Append(x == 0 && y > 0 ? "/" : x > 0 ? "," : string.Empty);
				text.Append(img.GetPixel(x, y).ToArgb().ToString("X8", CultureInfo.InvariantCulture));
			}
		}

		return text.ToString();
	}

	/// <summary>Writes GIF89a files (GIF89a specification sections 17-27 and appendix F; NETSCAPE2.0 looping extension).</summary>
	private sealed class GifWriter
	{
		private readonly List<byte> bytes = new();

		/// <summary>Initializes a new instance of the <see cref="GifWriter"/> class: header, screen and global table.</summary>
		public GifWriter(int width, int height, uint[] global, int background = 0)
		{
			this.Raw(Encoding.ASCII.GetBytes("GIF89a")).U16(width).U16(height);
			int bits = Bits(global.Length);
			this.Raw((byte)(0x80 | 0x70 | (bits - 1)), (byte)background, 0);
			this.Table(global, bits);
		}

		/// <summary>Appends a NETSCAPE2.0 application extension with a loop count.</summary>
		public GifWriter Loop(int count)
		{
			this.Raw(0x21, 0xFF, 11).Raw(Encoding.ASCII.GetBytes("NETSCAPE2.0"));
			return this.Raw(3, 1, (byte)count, (byte)(count >> 8), 0);
		}

		/// <summary>Appends a Graphic Control Extension.</summary>
		public GifWriter Control(int disposal, int delay, int transparent = -1)
		{
			this.Raw(0x21, 0xF9, 4, (byte)((disposal << 2) | (transparent >= 0 ? 1 : 0))).U16(delay);
			return this.Raw((byte)Math.Max(0, transparent), 0);
		}

		/// <summary>Appends an image (2-bit indices as literal LZW codes, each after a Clear code so the code size never grows).</summary>
		public GifWriter Image(int left, int top, int width, int height, byte[] indices, uint[]? local = null, bool interlaced = false)
		{
			this.Raw(0x2C).U16(left).U16(top).U16(width).U16(height);
			int bits = local == null ? 0 : Bits(local.Length);
			this.Raw((byte)((local != null ? 0x80 | (bits - 1) : 0) | (interlaced ? 0x40 : 0)));
			if (local != null)
			{
				this.Table(local, bits);
			}

			byte[] stored = indices;
			if (interlaced)
			{
				// Rows are stored in pass order: every 8th from 0, every 8th from 4, every 4th from 2, every 2nd from 1.
				var order = new List<int>();
				foreach ((int start, int step) in new[] { (0, 8), (4, 8), (2, 4), (1, 2) })
				{
					for (int y = start; y < height; y += step)
					{
						order.Add(y);
					}
				}

				stored = order.SelectMany(y => indices.Skip(y * width).Take(width)).ToArray();
			}

			const int MinCode = 2;
			int clear = 1 << MinCode;
			var codes = new List<int> { clear };
			int sinceClear = 0;
			foreach (byte index in stored)
			{
				if (sinceClear == 1)
				{
					codes.Add(clear);
					sinceClear = 0;
				}

				codes.Add(index);
				sinceClear++;
			}

			codes.Add(clear + 1);
			var packed = new List<byte>();
			int acc = 0, n = 0;
			foreach (int code in codes)
			{
				acc |= code << n;
				n += MinCode + 1;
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

			this.Raw(MinCode);
			for (int pos = 0; pos < packed.Count; pos += 255)
			{
				int size = Math.Min(255, packed.Count - pos);
				this.Raw((byte)size).Raw(packed.Skip(pos).Take(size).ToArray());
			}

			return this.Raw(0);
		}

		/// <summary>Returns the file with its Trailer.</summary>
		public byte[] ToArray() => this.bytes.Append((byte)0x3B).ToArray();

		private static int Bits(int entries)
		{
			int bits = 1;
			while ((1 << bits) < entries)
			{
				bits++;
			}

			return bits;
		}

		private GifWriter Raw(params byte[] values)
		{
			this.bytes.AddRange(values);
			return this;
		}

		private GifWriter U16(int value) => this.Raw((byte)value, (byte)(value >> 8));

		private void Table(uint[] table, int bits)
		{
			for (int i = 0; i < 1 << bits; i++)
			{
				uint c = i < table.Length ? table[i] : 0;
				this.Raw((byte)(c >> 16), (byte)(c >> 8), (byte)c);
			}
		}
	}
}
