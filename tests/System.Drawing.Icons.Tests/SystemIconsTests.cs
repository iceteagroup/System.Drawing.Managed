// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Icons.Tests;

/// <summary>
/// <see cref="SystemIcons"/>, <see cref="IconConverter"/>, and icons used by 16 threads at once.
/// </summary>
public class SystemIconsTests
{
	public static TheoryData<string> Properties() => new()
	{
		nameof(SystemIcons.Application), nameof(SystemIcons.Asterisk), nameof(SystemIcons.Error), nameof(SystemIcons.Exclamation),
		nameof(SystemIcons.Hand), nameof(SystemIcons.Information), nameof(SystemIcons.Question), nameof(SystemIcons.Shield),
		nameof(SystemIcons.Warning), nameof(SystemIcons.WinLogo),
	};

	[Theory]
	[MemberData(nameof(Properties))]
	public void PropertiesAreSharedIcons(string name)
	{
		Func<Icon> get = () => (Icon)typeof(SystemIcons).GetProperty(name)!.GetValue(null)!;
		Icon icon = get();
		Assert.NotNull(icon);
		Assert.Same(icon, get());
		Assert.Equal(new Size(32, 32), icon.Size);

		// disposing a shared icon leaves it usable.
		icon.Dispose();
		using Bitmap bitmap = icon.ToBitmap();
		Assert.Equal(PixelFormat.Format32bppArgb, bitmap.PixelFormat);
		Assert.Equal(0, bitmap.GetPixel(0, 0).A);
		Assert.Contains(Enumerable.Range(0, 32 * 32), i => bitmap.GetPixel(i % 32, i / 32).A == 255);

		// every artwork size is in the icon.
		foreach (int size in new[] { 16, 24, 32, 48, 256 })
		{
			using Icon sized = new(icon, size, size);
			Assert.Equal(new Size(size, size), sized.Size);
		}
	}

	[Fact]
	public void Aliases()
	{
		Assert.Same(SystemIcons.Information, SystemIcons.Asterisk);
		Assert.Same(SystemIcons.Warning, SystemIcons.Exclamation);
		Assert.Same(SystemIcons.Error, SystemIcons.Hand);
		Assert.NotSame(SystemIcons.Error, SystemIcons.Warning);
	}

	[Fact]
	public void Colours()
	{
		// the centre-left of the information and question discs is blue, error red, warning (lower middle) yellow.
		static Color At(Icon icon, int x, int y)
		{
			using Bitmap b = icon.ToBitmap();
			return b.GetPixel(x, y);
		}

		Color info = At(SystemIcons.Information, 6, 16);
		Assert.True(info.B > info.R + 60, info.ToString());
		Color error = At(SystemIcons.Error, 6, 16);
		Assert.True(error.R > error.B + 60, error.ToString());
		Color warning = At(SystemIcons.Warning, 9, 25);
		Assert.True(warning.R > 200 && warning.G > 150 && warning.B < 100, warning.ToString());
	}

	[Fact]
	public void StockIcons()
	{
		foreach (StockIconId id in Enum.GetValues<StockIconId>())
		{
			using Icon icon = SystemIcons.GetStockIcon(id);
			Assert.Equal(new Size(32, 32), icon.Size);
			using Icon small = SystemIcons.GetStockIcon(id, StockIconOptions.SmallIcon);
			Assert.Equal(new Size(16, 16), small.Size);
		}

		using Icon sized = SystemIcons.GetStockIcon(StockIconId.Folder, 100);
		Assert.Equal(new Size(100, 100), sized.Size);
		using Icon exact = SystemIcons.GetStockIcon(StockIconId.Folder, 48);
		Assert.Equal(new Size(48, 48), exact.Size);
		Assert.NotSame(SystemIcons.GetStockIcon(StockIconId.Error), SystemIcons.GetStockIcon(StockIconId.Error));
		Assert.Throws<ArgumentException>(() => SystemIcons.GetStockIcon((StockIconId)14));
		Assert.Throws<ArgumentOutOfRangeException>(() => SystemIcons.GetStockIcon(StockIconId.Folder, -1));
		Assert.Throws<ArgumentOutOfRangeException>(() => SystemIcons.GetStockIcon(StockIconId.Folder, 70000));
	}

	[Fact]
	public void StockIconOptionsChangeTheImage()
	{
		using Icon plain = SystemIcons.GetStockIcon(StockIconId.DocumentNoAssociation);
		using Icon link = SystemIcons.GetStockIcon(StockIconId.DocumentNoAssociation, StockIconOptions.LinkOverlay);
		using Icon selected = SystemIcons.GetStockIcon(StockIconId.DocumentNoAssociation, StockIconOptions.Selected);
		using Bitmap a = plain.ToBitmap();
		using Bitmap b = link.ToBitmap();
		using Bitmap c = selected.ToBitmap();

		// the link arrow sits in the lower-left quarter; the upper-right is unchanged.
		Assert.Contains(Enumerable.Range(0, 16 * 16), i => a.GetPixel(i % 16, 16 + (i / 16)) != b.GetPixel(i % 16, 16 + (i / 16)));
		Assert.Equal(a.GetPixel(24, 6).ToArgb(), b.GetPixel(24, 6).ToArgb());

		// selected: bluer, same alpha.
		Color white = a.GetPixel(12, 10);
		Color tinted = c.GetPixel(12, 10);
		Assert.Equal(white.A, tinted.A);
		Assert.True(tinted.R < white.R && tinted.B >= tinted.R);
	}

	[Fact]
	public void ConverterRoundTrips()
	{
		TypeConverter converter = TypeDescriptor.GetConverter(typeof(Icon));
		Assert.IsType<IconConverter>(converter);
		Assert.True(converter.CanConvertFrom(typeof(byte[])));
		Assert.False(converter.CanConvertFrom(typeof(string)));
		Assert.True(converter.CanConvertTo(typeof(byte[])));
		Assert.True(converter.CanConvertTo(typeof(string)));
		Assert.True(converter.CanConvertTo(typeof(Image)));
		Assert.True(converter.CanConvertTo(typeof(Bitmap)));

		byte[] data = IconTests.MultiSize();
		using Icon icon = (Icon)converter.ConvertFrom(data)!;
		Assert.Equal(new Size(32, 32), icon.Size);
		Assert.Equal(data, (byte[])converter.ConvertTo(icon, typeof(byte[]))!);
		Assert.Equal("(Icon)", converter.ConvertTo(icon, typeof(string)));
		Assert.Equal("(none)", converter.ConvertTo(null, typeof(string)));
		using Bitmap bitmap = (Bitmap)converter.ConvertTo(icon, typeof(Bitmap))!;
		Assert.Equal(new Size(32, 32), bitmap.Size);
		using Image image = (Image)converter.ConvertTo(icon, typeof(Image))!;
		Assert.Equal(new Size(32, 32), image.Size);

		// a single-image icon converts to its encoded file and back.
		using Icon stock = SystemIcons.GetStockIcon(StockIconId.Lock, 20);
		using Icon back = (Icon)converter.ConvertFrom(converter.ConvertTo(stock, typeof(byte[]))!)!;
		Assert.Equal(new Size(20, 20), back.Size);

		Assert.Throws<NotSupportedException>(() => converter.ConvertFrom("icon"));
		Assert.Throws<NotSupportedException>(() => converter.ConvertTo(icon, typeof(int)));
	}

	[Fact]
	public void SixteenThreadsLoadAndDrawIcons()
	{
		byte[] data = IconTests.MultiSize();
		Icon shared = SystemIcons.Warning;

		// the expected result, single-threaded.
		static uint[] Draw(byte[] data, Icon shared, int size)
		{
			using Icon icon = new(new MemoryStream(data), size, size);
			using Icon stock = SystemIcons.GetStockIcon(StockIconId.Folder, size);
			using Bitmap canvas = new(96, 96, PixelFormat.Format32bppArgb);
			using (Graphics g = Graphics.FromImage(canvas))
			{
				g.Clear(Color.White);
				g.DrawIcon(icon, 2, 2);
				g.DrawIcon(shared, new Rectangle(40, 2, 48, 48));
				g.DrawIconUnstretched(stock, new Rectangle(2, 50, 10, 10));
				using Icon clone = (Icon)icon.Clone();
				g.DrawIcon(clone, 50, 50);
			}

			uint[] pixels = new uint[96 * 96];
			for (int i = 0; i < pixels.Length; i++)
			{
				pixels[i] = (uint)canvas.GetPixel(i % 96, i / 96).ToArgb();
			}

			return pixels;
		}

		int[] sizes = { 16, 24, 32, 48 };
		Dictionary<int, uint[]> expected = sizes.ToDictionary(s => s, s => Draw(data, shared, s));
		List<Exception> errors = new();
		Thread[] threads = Enumerable.Range(0, 16).Select(t => new Thread(() =>
		{
			try
			{
				for (int i = 0; i < 12; i++)
				{
					int size = sizes[(t + i) % sizes.Length];
					Assert.Equal(expected[size], Draw(data, shared, size));
				}
			}
			catch (Exception e)
			{
				lock (errors)
				{
					errors.Add(e);
				}
			}
		})).ToArray();
		foreach (Thread thread in threads)
		{
			thread.Start();
		}

		foreach (Thread thread in threads)
		{
			thread.Join();
		}

		Assert.Empty(errors);
	}
}
