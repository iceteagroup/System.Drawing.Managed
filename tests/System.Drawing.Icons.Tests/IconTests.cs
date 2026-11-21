// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.Serialization;
using System.Drawing.Engine.Tests.Codecs;
using Xunit;

namespace System.Drawing.Icons.Tests;

/// <summary>
/// <see cref="Icon"/>: parsing, size selection, Save, Clone, ToBitmap, drawing, extraction, serialization.
/// </summary>
public class IconTests
{
	/// <summary>A multi-size icon: 16 (4 bpp, mask), 24 (24 bpp, mask), 32 (32 bpp alpha), 32 (8 bpp), 48 (1 bpp), 64 (PNG).</summary>
	public static byte[] MultiSize() => IcoBuilder.Build(
		new IcoBuilder.Image(16, 4, IcoBuilder.Pattern(16, 4), (x, y) => x < 2),
		new IcoBuilder.Image(24, 24, IcoBuilder.Pattern(24, 24), (x, y) => y < 3),
		new IcoBuilder.Image(32, 32, IcoBuilder.Pattern(32, 32)),
		new IcoBuilder.Image(32, 8, IcoBuilder.Pattern(32, 8), (x, y) => x == y),
		new IcoBuilder.Image(48, 1, IcoBuilder.Pattern(48, 1), (x, y) => x >= 40),
		new IcoBuilder.Image(64, 0, IcoBuilder.Pattern(64, 0)));

	[Theory]
	[InlineData(1)]
	[InlineData(4)]
	[InlineData(8)]
	[InlineData(24)]
	[InlineData(32)]
	[InlineData(0)]
	public void DecodesEveryDepthWithMask(int bits)
	{
		Func<int, int, Color> pattern = IcoBuilder.Pattern(16, bits);
		Func<int, int, bool> mask = (x, y) => (x + (2 * y)) % 5 == 0;
		byte[] data = IcoBuilder.Build(new IcoBuilder.Image(16, bits, pattern, mask));
		using Icon icon = new(new MemoryStream(data));
		Assert.Equal(new Size(16, 16), icon.Size);
		using Bitmap bitmap = icon.ToBitmap();
		Assert.Equal(PixelFormat.Format32bppArgb, bitmap.PixelFormat);
		for (int y = 0; y < 16; y++)
		{
			for (int x = 0; x < 16; x++)
			{
				Color expected = pattern(x, y);
				Color actual = bitmap.GetPixel(x, y);
				if (bits is 32 or 0)
				{
					// an alpha channel replaces the AND mask.
					Assert.Equal(expected.ToArgb(), actual.ToArgb());
				}
				else if (mask(x, y))
				{
					// masked: transparent black; a monochrome image keeps its "inverted screen" pixels (mask and XOR
					// bit set) as opaque 0xF2F4F3 (GDI+ goldens icons/tobitmap-*).
					bool inverted = bits == 1 && Array.FindIndex(IcoBuilder.Palette, q => q.ToArgb() == Color.FromArgb(255, expected).ToArgb()) == 1;
					Assert.Equal(inverted ? unchecked((int)0xFFF2F4F3) : 0, actual.ToArgb());
				}
				else
				{
					Assert.Equal(Color.FromArgb(255, expected).ToArgb(), actual.ToArgb());
				}
			}
		}
	}

	[Theory]
	[InlineData(0, 0, 32, 32)] // default: SystemInformation.IconSize
	[InlineData(16, 16, 16, 16)]
	[InlineData(20, 20, 24, 24)] // 16 and 24 equally close: the larger
	[InlineData(24, 24, 24, 24)]
	[InlineData(30, 30, 32, 32)]
	[InlineData(40, 40, 32, 32)] // 32 (32 bpp) and 48 (1 bpp) equally close: the deeper colour
	[InlineData(48, 48, 48, 48)]
	[InlineData(60, 60, 64, 64)]
	[InlineData(256, 256, 64, 64)]
	[InlineData(1, 1, 16, 16)]
	public void SelectsTheClosestSize(int width, int height, int expectedWidth, int expectedHeight)
	{
		using Icon icon = new(new MemoryStream(MultiSize()), width, height);
		Assert.Equal(new Size(expectedWidth, expectedHeight), icon.Size);
		Assert.Equal(expectedWidth, icon.Width);
		Assert.Equal(expectedHeight, icon.Height);
	}

	[Fact]
	public void PrefersTheDeepestColourAtTheSameSize()
	{
		// the 32 bpp image has alpha; the 8 bpp image of the same size is opaque except its diagonal.
		using Icon icon = new(new MemoryStream(MultiSize()), 32, 32);
		using Bitmap bitmap = icon.ToBitmap();
		Assert.Equal(255 - (5 * 200 / 32), bitmap.GetPixel(5, 5).A);
	}

	[Fact]
	public void ConstructorsAgree()
	{
		byte[] data = MultiSize();
		string path = Path.Combine(Path.GetTempPath(), $"sdm-icon-{Environment.ProcessId}-{Guid.NewGuid():N}.ico");
		File.WriteAllBytes(path, data);
		try
		{
			using Icon a = new(path);
			using Icon b = new(path, new Size(16, 16));
			using Icon c = new(path, 48, 48);
			using Icon d = new(new MemoryStream(data), new Size(24, 24));
			using Icon e = new(a, new Size(64, 64));
			using Icon f = new(a, 16, 16);
			Assert.Equal(new Size(32, 32), a.Size);
			Assert.Equal(new Size(16, 16), b.Size);
			Assert.Equal(new Size(48, 48), c.Size);
			Assert.Equal(new Size(24, 24), d.Size);
			Assert.Equal(new Size(64, 64), e.Size);
			Assert.Equal(new Size(16, 16), f.Size);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void ResourceConstructor()
	{
		// SDM embeds its icon artwork; Icon(Type, string) looks resources up by the type's namespace.
		using Icon icon = new(typeof(Icon), "Resources.Icons.Error.ico");
		Assert.Equal(new Size(32, 32), icon.Size);
		Assert.Throws<ArgumentException>(() => new Icon(typeof(Icon), "Missing.ico"));
	}

	[Fact]
	public void InvalidInput()
	{
		Assert.Throws<ArgumentException>(() => new Icon((Stream)null!));
		Assert.Throws<ArgumentException>(() => new Icon((Icon)null!, 16, 16));
		Assert.Throws<ArgumentException>(() => new Icon(new MemoryStream(new byte[] { 1, 2, 3 })));
		Assert.Throws<ArgumentException>(() => new Icon(new MemoryStream(new byte[] { 0, 0, 1, 0, 0, 0 })));
		Assert.Throws<ArgumentException>(() => new Icon(new MemoryStream(new byte[] { 0, 0, 2, 0, 1, 0 })));
		byte[] truncated = MultiSize().AsSpan(0, 60).ToArray();
		Assert.Throws<ArgumentException>(() => new Icon(new MemoryStream(truncated)));
		Assert.ThrowsAny<IOException>(() => new Icon("/no/such/file.ico"));
	}

	[Fact]
	public void MutatedIconsThrowArgumentException()
	{
		byte[] seed = MultiSize();
		Random random = new(5);
		for (int i = 0; i < 2000; i++)
		{
			byte[] data = (byte[])seed.Clone();
			for (int k = 0, n = 1 + random.Next(4); k < n; k++)
			{
				int at = random.Next(2) == 0 ? random.Next(Math.Min(120, data.Length)) : random.Next(data.Length);
				data[at] = (byte)random.Next(256);
			}

			int size = random.Next(4) switch { 0 => 0, 1 => 16, 2 => 32, _ => 64 };
			try
			{
				using Icon icon = new(new MemoryStream(data), size, size);
				using Bitmap bitmap = icon.ToBitmap();
				Assert.Equal(icon.Size, bitmap.Size);
			}
			catch (ArgumentException)
			{
			}
		}
	}

	[Fact]
	public void SaveWritesTheWholeFile()
	{
		byte[] data = MultiSize();
		using Icon icon = new(new MemoryStream(data), 16, 16);
		using MemoryStream saved = new();
		icon.Save(saved);
		Assert.Equal(data, saved.ToArray());

		// every size is still there, PNG kept as PNG.
		saved.Position = 0;
		using Icon big = new(saved, 64, 64);
		Assert.Equal(new Size(64, 64), big.Size);
		byte[] file = saved.ToArray();
		int pngOffset = BitConverter.ToInt32(file, 6 + (16 * 5) + 12);
		Assert.Equal(0x89, file[pngOffset]);
		Assert.Equal((byte)'P', file[pngOffset + 1]);
	}

	[Fact]
	public void SaveOfASingleImageIconRoundTrips()
	{
		using Icon stock = SystemIcons.GetStockIcon(StockIconId.Folder, 40);
		using MemoryStream saved = new();
		stock.Save(saved);
		saved.Position = 0;
		using Icon loaded = new(saved, 40, 40);
		Assert.Equal(new Size(40, 40), loaded.Size);
		using Bitmap a = stock.ToBitmap();
		using Bitmap b = loaded.ToBitmap();
		AssertSamePixels(a, b);

		// a resampled size above 256 is stored as PNG.
		using Icon huge = SystemIcons.GetStockIcon(StockIconId.Info, 300);
		using MemoryStream hugeSaved = new();
		huge.Save(hugeSaved);
		hugeSaved.Position = 0;
		using Icon hugeLoaded = new(hugeSaved, 300, 300);
		Assert.Equal(new Size(300, 300), hugeLoaded.Size);
	}

	[Fact]
	public void CloneIsIndependent()
	{
		Icon icon = new(new MemoryStream(MultiSize()), 24, 24);
		using Icon clone = (Icon)icon.Clone();
		Assert.NotSame(icon, clone);
		Assert.Equal(icon.Size, clone.Size);
		using (Bitmap a = icon.ToBitmap())
		using (Bitmap b = clone.ToBitmap())
		{
			AssertSamePixels(a, b);
		}

		icon.Dispose();
		using Bitmap still = clone.ToBitmap();
		Assert.Equal(new Size(24, 24), still.Size);
		Assert.Throws<ObjectDisposedException>(() => icon.ToBitmap());
		using MemoryStream saved = new();
		clone.Save(saved);
		Assert.Equal(MultiSize(), saved.ToArray());
	}

	[Fact]
	public void ToBitmapKeepsAlphaAndIsACopy()
	{
		using Icon icon = new(new MemoryStream(MultiSize()), 32, 32);
		Bitmap first = icon.ToBitmap();
		Assert.Equal(PixelFormat.Format32bppArgb, first.PixelFormat);
		Assert.Equal(255, first.GetPixel(3, 0).A);
		Assert.Equal(255 - (31 * 200 / 32), first.GetPixel(3, 31).A);
		first.SetPixel(0, 0, Color.Lime);
		first.Dispose();
		using Bitmap second = icon.ToBitmap();
		Assert.NotEqual(Color.Lime.ToArgb(), second.GetPixel(0, 0).ToArgb());
	}

	[Fact]
	public void DrawIconPixels()
	{
		// 16 x 16, 24 bpp: red left half, blue right half, the two left columns masked out.
		byte[] data = IcoBuilder.Build(new IcoBuilder.Image(16, 24, (x, y) => x < 8 ? Color.Red : Color.Blue, (x, y) => x < 2));
		using Icon icon = new(new MemoryStream(data));
		using Bitmap canvas = new(64, 64, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(canvas);
		g.Clear(Color.White);

		g.DrawIcon(icon, 4, 6);
		Assert.Equal(Color.White.ToArgb(), canvas.GetPixel(4, 6).ToArgb()); // masked
		Assert.Equal(Color.Red.ToArgb(), canvas.GetPixel(4 + 2, 6).ToArgb());
		Assert.Equal(Color.Red.ToArgb(), canvas.GetPixel(4 + 7, 6 + 15).ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), canvas.GetPixel(4 + 8, 6).ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), canvas.GetPixel(4 + 15, 6 + 15).ToArgb());
		Assert.Equal(Color.White.ToArgb(), canvas.GetPixel(4 + 16, 6).ToArgb());
		Assert.Equal(Color.White.ToArgb(), canvas.GetPixel(4, 6 + 16).ToArgb());

		// stretched to 32 x 32 (nearest neighbour: exact halves).
		g.Clear(Color.White);
		g.InterpolationMode = InterpolationMode.NearestNeighbor;
		g.DrawIcon(icon, new Rectangle(10, 10, 32, 32));
		Assert.Equal(Color.Red.ToArgb(), canvas.GetPixel(10 + 4, 20).ToArgb());
		Assert.Equal(Color.Red.ToArgb(), canvas.GetPixel(10 + 14, 39).ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), canvas.GetPixel(10 + 17, 11).ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), canvas.GetPixel(10 + 29, 39).ToArgb());
		Assert.Equal(Color.White.ToArgb(), canvas.GetPixel(10 + 1, 20).ToArgb()); // masked, scaled x2
		Assert.Equal(Color.White.ToArgb(), canvas.GetPixel(43, 20).ToArgb());

		// unstretched: natural size at the rectangle's location, whatever the rectangle's size.
		g.Clear(Color.White);
		g.DrawIconUnstretched(icon, new Rectangle(30, 30, 4, 40));
		Assert.Equal(Color.Red.ToArgb(), canvas.GetPixel(30 + 2, 30).ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), canvas.GetPixel(30 + 15, 30 + 15).ToArgb());
		Assert.Equal(Color.White.ToArgb(), canvas.GetPixel(30 + 16, 30).ToArgb());

		Assert.Throws<ArgumentNullException>(() => g.DrawIcon(null!, 0, 0));
		Assert.Throws<ArgumentNullException>(() => g.DrawIcon(null!, Rectangle.Empty));
		Assert.Throws<ArgumentNullException>(() => g.DrawIconUnstretched(null!, Rectangle.Empty));
	}

	[Fact]
	public void DrawIconBlendsAlpha()
	{
		byte[] data = IcoBuilder.Build(new IcoBuilder.Image(8, 32, (x, y) => Color.FromArgb(128, 0, 0, 255)));
		using Icon icon = new(new MemoryStream(data));
		using Bitmap canvas = new(8, 8, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(canvas);
		g.Clear(Color.White);
		g.DrawIcon(icon, 0, 0);
		Color c = canvas.GetPixel(3, 3);
		Assert.InRange(c.R, 125, 129);
		Assert.InRange(c.G, 125, 129);
		Assert.Equal(255, c.B);
	}

	[Fact]
	public void ExtractIconFromPe()
	{
		byte[] multi = MultiSize();
		byte[] single = IcoBuilder.Build(new IcoBuilder.Image(20, 32, (x, y) => Color.FromArgb(200, 10, 20, 30)));
		byte[] pe = PeTestWriter.Build(new (int, string?, byte[])[] { (3, null, multi), (8, null, single) });
		string path = Path.Combine(Path.GetTempPath(), $"sdm-icon-{Environment.ProcessId}-{Guid.NewGuid():N}.dll");
		File.WriteAllBytes(path, pe);
		try
		{
			using (Icon? large = Icon.ExtractIcon(path, 0))
			{
				Assert.NotNull(large);
				Assert.Equal(new Size(32, 32), large!.Size);
			}

			using (Icon? small = Icon.ExtractIcon(path, 0, smallIcon: true))
			{
				Assert.Equal(new Size(16, 16), small!.Size);
			}

			// resampled to the requested size, keeping only that image.
			using (Icon? resampled = Icon.ExtractIcon(path, -8, 40))
			{
				Assert.Equal(new Size(40, 40), resampled!.Size);
				using Bitmap b = resampled.ToBitmap();
				Color c = b.GetPixel(20, 20);
				Assert.InRange(c.A, 195, 205);
				using MemoryStream saved = new();
				resampled.Save(saved);
				saved.Position = 0;
				using Icon reloaded = new(saved, 16, 16);
				Assert.Equal(new Size(40, 40), reloaded.Size);
			}

			using (Icon? exact = Icon.ExtractIcon(path, 1, 20))
			{
				using Bitmap b = exact!.ToBitmap();
				Assert.Equal(Color.FromArgb(200, 10, 20, 30).ToArgb(), b.GetPixel(19, 19).ToArgb());
			}

			Assert.Null(Icon.ExtractIcon(path, 2, 32));
			Assert.Null(Icon.ExtractIcon(path, -4, 32));
			Assert.Throws<ArgumentOutOfRangeException>(() => Icon.ExtractIcon(path, 0, -1));
			Assert.Throws<ArgumentOutOfRangeException>(() => Icon.ExtractIcon(path, 0, 65536));
			Assert.Throws<ArgumentNullException>(() => Icon.ExtractIcon(null!, 0, 16));
			Assert.ThrowsAny<IOException>(() => Icon.ExtractIcon(path + ".missing", 0, 16));

			using Icon? associated = Icon.ExtractAssociatedIcon(path);
			Assert.Equal(new Size(32, 32), associated!.Size);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void ExtractFromOtherFiles()
	{
		string dir = Path.Combine(Path.GetTempPath(), $"sdm-icon-{Environment.ProcessId}-{Guid.NewGuid():N}");
		Directory.CreateDirectory(dir);
		try
		{
			string ico = Path.Combine(dir, "a.ico");
			File.WriteAllBytes(ico, MultiSize());
			using (Icon? fromIco = Icon.ExtractIcon(ico, 0, 48))
			{
				Assert.Equal(new Size(48, 48), fromIco!.Size);
			}

			Assert.Null(Icon.ExtractIcon(ico, 1, 48));

			string text = Path.Combine(dir, "a.txt");
			File.WriteAllText(text, "hello");
			Assert.Null(Icon.ExtractIcon(text, 0, 32));

			// a file without icons gets the default document icon; a PE without icons the application icon.
			using (Icon? document = Icon.ExtractAssociatedIcon(text))
			{
				Assert.Equal(new Size(32, 32), document!.Size);
			}

			string bare = Path.Combine(dir, "bare.exe");
			File.WriteAllBytes(bare, PeTestWriter.Image(new byte[16]));
			using (Icon? application = Icon.ExtractAssociatedIcon(bare))
			{
				Assert.Equal(new Size(32, 32), application!.Size);
			}

			string broken = Path.Combine(dir, "broken.dll");
			byte[] pe = PeTestWriter.Build(new (int, string?, byte[])[] { (1, null, MultiSize()) });
			pe[PeTestWriter.SectionOffset + 14] = 0xFF;
			pe[PeTestWriter.SectionOffset + 15] = 0xFF;
			File.WriteAllBytes(broken, pe);
			Assert.Null(Icon.ExtractIcon(broken, 0, 32));

			Assert.Throws<ArgumentNullException>(() => Icon.ExtractAssociatedIcon(null!));
			Assert.Throws<ArgumentException>(() => Icon.ExtractAssociatedIcon(string.Empty));
			Assert.Throws<FileNotFoundException>(() => Icon.ExtractAssociatedIcon(Path.Combine(dir, "missing.exe")));
		}
		finally
		{
			Directory.Delete(dir, true);
		}
	}

	[Fact]
	public void HandlesAreWindowsOnly()
	{
		if (OperatingSystem.IsWindows())
		{
			return;
		}

		using Icon icon = new(new MemoryStream(MultiSize()));
		Assert.Throws<PlatformNotSupportedException>(() => icon.Handle);
		Assert.Throws<PlatformNotSupportedException>(() => Icon.FromHandle((IntPtr)1));
		Assert.Throws<PlatformNotSupportedException>(() => Bitmap.FromHicon((IntPtr)1));
		using Bitmap bitmap = icon.ToBitmap();
		Assert.Throws<PlatformNotSupportedException>(() => bitmap.GetHicon());
	}

	[Fact]
	public void SerializationKeepsDataAndSize()
	{
		using Icon icon = new(new MemoryStream(MultiSize()), 48, 48);
		SerializationInfo info = new(typeof(Icon), new FormatterConverter());
		((ISerializable)icon).GetObjectData(info, default);
		Assert.Equal(MultiSize(), (byte[])info.GetValue("IconData", typeof(byte[]))!);
		Assert.Equal(new Size(48, 48), (Size)info.GetValue("IconSize", typeof(Size))!);
		var ctor = typeof(Icon).GetConstructor(Reflection.BindingFlags.NonPublic | Reflection.BindingFlags.Instance, new[] { typeof(SerializationInfo), typeof(StreamingContext) })!;
		using Icon copy = (Icon)ctor.Invoke(new object[] { info, default(StreamingContext) });
		Assert.Equal(new Size(48, 48), copy.Size);
		Assert.True(typeof(Icon).IsSerializable);
		Assert.Equal(typeof(IconConverter), System.ComponentModel.TypeDescriptor.GetConverter(typeof(Icon)).GetType());
	}

	[Fact]
	public void ToStringAndDispose()
	{
		Icon icon = new(new MemoryStream(MultiSize()));
		Assert.Equal("(Icon)", icon.ToString());
		icon.Dispose();
		icon.Dispose();
		Assert.Throws<ObjectDisposedException>(() => icon.Save(new MemoryStream()));
		Assert.Throws<ObjectDisposedException>(() => icon.Clone());
		Assert.Equal(new Size(32, 32), icon.Size);
	}

	internal static void AssertSamePixels(Bitmap a, Bitmap b)
	{
		Assert.Equal(a.Size, b.Size);
		for (int y = 0; y < a.Height; y++)
		{
			for (int x = 0; x < a.Width; x++)
			{
				Assert.Equal(a.GetPixel(x, y).ToArgb(), b.GetPixel(x, y).ToArgb());
			}
		}
	}
}
