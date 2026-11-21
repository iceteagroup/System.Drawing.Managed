// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DrawingCorpus.Cases;

/// <summary>
/// Icons: loading a generated multi-size ICO file (built here from the "Icons" documentation: 4, 8, 24 and 32 bpp
/// DIB images with AND masks and a PNG image), the image GDI+ chooses for a requested size, ToBitmap, Save,
/// DrawIcon and DrawIconUnstretched.
/// </summary>
internal static class Icons
{
	/// <summary>
	/// Registers the cases.
	/// </summary>
	/// <param name="list">The list.</param>
	public static void Register(CaseList list)
	{
		list.Add("icons/load-multisize", 64, 64, c =>
		{
			using Icon icon = new(new MemoryStream(MultiSize()));
			c.Record("size", (SizeF)icon.Size);
			c.Record("tostring", icon.ToString());
			using Bitmap bitmap = icon.ToBitmap();
			c.Record("bitmap.format", bitmap.PixelFormat);
			c.Record("bitmap.size", (SizeF)bitmap.Size);
			c.HashPixels("bitmap.pixels", bitmap);
			c.SetImage(new Bitmap(bitmap));
		});

		// the image chosen for a requested size (none = the default size).
		var requests = new (string Name, int W, int H)[]
		{
			("default", 0, 0), ("1", 1, 1), ("16", 16, 16), ("20", 20, 20), ("22", 22, 22), ("24", 24, 24), ("28", 28, 28),
			("32", 32, 32), ("40", 40, 40), ("44", 44, 44), ("48", 48, 48), ("56", 56, 56), ("64", 64, 64), ("96", 96, 96),
			("256", 256, 256), ("16x48", 16, 48), ("48x16", 48, 16),
		};
		foreach ((string name, int w, int h) in requests)
		{
			list.Add($"icons/select-{name}", c =>
			{
				using Icon icon = w == 0 ? new Icon(new MemoryStream(MultiSize())) : new Icon(new MemoryStream(MultiSize()), w, h);
				c.Record("size", (SizeF)icon.Size);
				using Bitmap bitmap = icon.ToBitmap();
				c.Record("bitmap.size", (SizeF)bitmap.Size);

				// the colour tells which of the two 32 x 32 images (8 and 32 bpp) was chosen.
				c.Record("p.mid", bitmap.GetPixel(bitmap.Width / 2, bitmap.Height / 2));
			});
		}

		// four 32 x 32 images of different depths and colours: which depth wins.
		list.Add("icons/select-depth", c =>
		{
			byte[] data = Ico(
				Dib(32, 4, (x, y) => (Color.Red, false)),
				Dib(32, 8, (x, y) => (Color.Lime, false)),
				Dib(32, 24, (x, y) => (Color.Blue, false)),
				Dib(32, 32, (x, y) => (Color.FromArgb(255, 255, 255, 0), false)));
			using Icon icon = new(new MemoryStream(data), 32, 32);
			using Bitmap bitmap = icon.ToBitmap();
			c.Record("p", bitmap.GetPixel(5, 5));
		});

		// two sizes at the same distance from the request and the same depth.
		list.Add("icons/select-tie", c =>
		{
			byte[] data = Ico(Dib(24, 32, (x, y) => (Color.Red, false)), Dib(40, 32, (x, y) => (Color.Blue, false)));
			using Icon icon = new(new MemoryStream(data), 32, 32);
			c.Record("size", (SizeF)icon.Size);
			using Icon reversed = new(new MemoryStream(Ico(Dib(40, 32, (x, y) => (Color.Blue, false)), Dib(24, 32, (x, y) => (Color.Red, false)))), 32, 32);
			c.Record("size.reversed", (SizeF)reversed.Size);
		});

		list.Add("icons/copy-sizes", c =>
		{
			using Icon icon = new(new MemoryStream(MultiSize()));
			foreach (int size in new[] { 16, 24, 48, 64 })
			{
				using Icon copy = new(icon, size, size);
				c.Record("copy" + size, (SizeF)copy.Size);
			}

			using Icon clone = (Icon)icon.Clone();
			c.Record("clone", (SizeF)clone.Size);
		});

		list.Add("icons/save-roundtrip", c =>
		{
			byte[] data = MultiSize();
			using Icon icon = new(new MemoryStream(data), 16, 16);
			using MemoryStream saved = new();
			icon.Save(saved);
			c.Record("same-bytes", saved.ToArray().AsSpan().SequenceEqual(data));
			saved.Position = 0;
			using Icon reloaded = new(saved, 64, 64);
			c.Record("reloaded", (SizeF)reloaded.Size);
		});

		// ToBitmap of the mask-only images: transparency from the AND mask.
		foreach ((string name, int bits) in new[] { ("4bpp", 4), ("8bpp", 8), ("24bpp", 24), ("1bpp", 1) })
		{
			list.Add($"icons/tobitmap-{name}", 16, 16, c =>
			{
				byte[] data = Ico(Dib(16, bits, (x, y) => (PaletteColor(bits, (x / 4) + (y / 4)), (x + y) % 5 == 0)));
				using Icon icon = new(new MemoryStream(data));
				using Bitmap bitmap = icon.ToBitmap();
				c.Record("format", bitmap.PixelFormat);
				c.Record("p.opaque", bitmap.GetPixel(1, 0));
				c.Record("p.masked", bitmap.GetPixel(0, 0));
				c.HashPixels("pixels", bitmap);
				c.SetImage(new Bitmap(bitmap));
			});
		}

		list.Add("icons/tobitmap-32bpp-alpha", 32, 32, c =>
		{
			using Icon icon = new(new MemoryStream(MultiSize()), 32, 32);
			using Bitmap bitmap = icon.ToBitmap();
			c.Record("format", bitmap.PixelFormat);
			c.Record("p.top", bitmap.GetPixel(10, 2));
			c.Record("p.bottom", bitmap.GetPixel(10, 30));
			c.HashPixels("pixels", bitmap);
			c.SetImage(new Bitmap(bitmap));
		});

		list.Add("icons/draw-xy", 96, 64, c =>
		{
			using Icon icon = new(new MemoryStream(MultiSize()), 32, 32);
			using Icon small = new(new MemoryStream(MultiSize()), 16, 16);
			c.G.DrawIcon(icon, 4, 6);
			c.G.DrawIcon(small, 44, 6);
			using Icon png = new(new MemoryStream(MultiSize()), 64, 64);
			using Icon copy = new(png, 24, 24);
			c.G.DrawIcon(copy, 64, 30);
		});

		list.Add("icons/draw-rect-stretch", 96, 96, c =>
		{
			using Icon small = new(new MemoryStream(MultiSize()), 16, 16);
			c.G.DrawIcon(small, new Rectangle(4, 4, 40, 40));
			using Icon icon = new(new MemoryStream(MultiSize()), 32, 32);
			c.G.DrawIcon(icon, new Rectangle(50, 10, 40, 20));
			c.G.DrawIcon(icon, new Rectangle(50, 50, 12, 12));
		});

		list.Add("icons/draw-rect-nearest", 96, 96, c =>
		{
			c.G.InterpolationMode = InterpolationMode.NearestNeighbor;
			using Icon small = new(new MemoryStream(MultiSize()), 16, 16);
			c.G.DrawIcon(small, new Rectangle(4, 4, 48, 48));
		});

		list.Add("icons/draw-unstretched", 96, 64, c =>
		{
			using Icon icon = new(new MemoryStream(MultiSize()), 32, 32);

			// a rectangle smaller than the icon (clipped or not), and a larger one.
			c.G.DrawIconUnstretched(icon, new Rectangle(4, 4, 12, 20));
			c.G.DrawIconUnstretched(icon, new Rectangle(44, 4, 48, 48));
		});

		list.Add("icons/draw-transform", 96, 96, c =>
		{
			using Icon icon = new(new MemoryStream(MultiSize()), 32, 32);
			c.G.TranslateTransform(10, 8);
			c.G.ScaleTransform(1.5F, 1.5F);
			c.G.DrawIcon(icon, 0, 0);
			c.G.DrawIcon(icon, new Rectangle(30, 30, 20, 20));
		});

		list.Add("icons/draw-clip", 64, 64, c =>
		{
			using Icon icon = new(new MemoryStream(MultiSize()), 48, 48);
			c.G.SetClip(new Rectangle(10, 10, 30, 30));
			c.G.DrawIcon(icon, 4, 4);
		});
	}

	/// <summary>
	/// Builds the multi-size test icon: 16 x 16 at 4 bpp, 24 x 24 at 24 bpp, 32 x 32 at 32 bpp with alpha,
	/// 32 x 32 at 8 bpp, 48 x 48 at 32 bpp with alpha, 64 x 64 PNG.
	/// </summary>
	/// <returns>The ICO file.</returns>
	public static byte[] MultiSize() => Ico(
		Dib(16, 4, (x, y) => (PaletteColor(4, (x + y) / 3), x < 2)),
		Dib(24, 24, (x, y) => (Color.FromArgb(x * 10, y * 10, 128), y < 3)),
		Dib(32, 32, (x, y) => (Color.FromArgb(255 - (y * 6), x * 8, 40, 200 - (y * 5)), false)),
		Dib(32, 8, (x, y) => (PaletteColor(8, x / 4), x == y)),
		Dib(48, 32, (x, y) => (Color.FromArgb(x < 4 ? 0 : 230, 30, 160, y * 5), false)),
		Png(64, (x, y) => Color.FromArgb(255 - (x * 2), (x * 4) & 0xFF, (y * 4) & 0xFF, 90)));

	private static Color PaletteColor(int bits, int index) => Palette[index % (bits == 1 ? 2 : Palette.Length)];

	private static readonly Color[] Palette =
	{
		Color.FromArgb(0, 0, 0), Color.FromArgb(255, 255, 255), Color.FromArgb(255, 0, 0), Color.FromArgb(0, 128, 0),
		Color.FromArgb(0, 0, 255), Color.FromArgb(255, 255, 0), Color.FromArgb(0, 255, 255), Color.FromArgb(255, 0, 255),
	};

	private static (int Size, int Bits, byte[] Data) Png(int size, Func<int, int, Color> pixel)
	{
		var image = new RgbaImage(size, size);
		for (int y = 0; y < size; y++)
		{
			for (int x = 0; x < size; x++)
			{
				Color c = pixel(x, y);
				image.Pixels[(y * size) + x] = RgbaImage.Pack(c.A, c.R, c.G, c.B);
			}
		}

		return (size, 32, PngCodec.Encode(image));
	}

	/// <summary>A DIB image: BITMAPINFOHEADER (height doubled), palette, XOR rows bottom-up, AND mask.</summary>
	private static (int Size, int Bits, byte[] Data) Dib(int n, int bits, Func<int, int, (Color Color, bool Transparent)> pixel)
	{
		int paletteCount = bits <= 8 ? 1 << bits : 0;
		int stride = ((n * bits) + 31) / 32 * 4;
		int maskStride = (n + 31) / 32 * 4;
		byte[] dib = new byte[40 + (paletteCount * 4) + (stride * n) + (maskStride * n)];
		BinaryPrimitives.WriteInt32LittleEndian(dib, 40);
		BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(4), n);
		BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8), n * 2);
		BinaryPrimitives.WriteInt16LittleEndian(dib.AsSpan(12), 1);
		BinaryPrimitives.WriteInt16LittleEndian(dib.AsSpan(14), (short)bits);
		for (int i = 0; i < paletteCount && i < Palette.Length; i++)
		{
			dib[40 + (i * 4)] = Palette[i].B;
			dib[41 + (i * 4)] = Palette[i].G;
			dib[42 + (i * 4)] = Palette[i].R;
		}

		int xor = 40 + (paletteCount * 4);
		int and = xor + (stride * n);
		for (int y = 0; y < n; y++)
		{
			int row = n - 1 - y;
			for (int x = 0; x < n; x++)
			{
				(Color c, bool transparent) = pixel(x, y);
				int p = xor + (row * stride);
				switch (bits)
				{
					case 32:
						dib[p + (x * 4)] = c.B;
						dib[p + (x * 4) + 1] = c.G;
						dib[p + (x * 4) + 2] = c.R;
						dib[p + (x * 4) + 3] = c.A;
						break;
					case 24:
						dib[p + (x * 3)] = c.B;
						dib[p + (x * 3) + 1] = c.G;
						dib[p + (x * 3) + 2] = c.R;
						break;
					default:
						int index = Math.Max(0, Array.FindIndex(Palette, q => q.ToArgb() == Color.FromArgb(255, c).ToArgb()));
						int bit = x * bits;
						dib[p + (bit >> 3)] |= (byte)(index << (8 - bits - (bit & 7)));
						break;
				}

				if (transparent)
				{
					dib[and + (row * maskStride) + (x >> 3)] |= (byte)(0x80 >> (x & 7));
				}
			}
		}

		return (n, bits, dib);
	}

	private static byte[] Ico(params (int Size, int Bits, byte[] Data)[] images)
	{
		var o = new MemoryStream();
		byte[] header = new byte[6];
		header[2] = 1;
		BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), (ushort)images.Length);
		o.Write(header);
		int offset = 6 + (16 * images.Length);
		foreach ((int size, int bits, byte[] data) in images)
		{
			byte[] e = new byte[16];
			e[0] = (byte)(size >= 256 ? 0 : size);
			e[1] = e[0];
			e[2] = (byte)(bits < 8 ? 1 << bits : 0);
			BinaryPrimitives.WriteUInt16LittleEndian(e.AsSpan(4), 1);
			BinaryPrimitives.WriteUInt16LittleEndian(e.AsSpan(6), (ushort)bits);
			BinaryPrimitives.WriteUInt32LittleEndian(e.AsSpan(8), (uint)data.Length);
			BinaryPrimitives.WriteUInt32LittleEndian(e.AsSpan(12), (uint)offset);
			o.Write(e);
			offset += data.Length;
		}

		foreach ((int _, int _, byte[] data) in images)
		{
			o.Write(data);
		}

		return o.ToArray();
	}
}
