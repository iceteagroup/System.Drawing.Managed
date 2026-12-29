// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Barcodes.Tests;

/// <summary>
/// What is drawn: every module where it belongs, on whole pixels.
/// </summary>
public sealed class BarcodeDrawingTests
{
	private const string Link = "https://systemdrawing-nt.org/docs/";

	private static bool IsDark(Bitmap bitmap, int x, int y) => bitmap.GetPixel(x, y).GetBrightness() < 0.5F;

	/// <summary>Checks that the picture has only two colors, and that every module is at its place.</summary>
	private static void AssertSharp(Barcode code, Bitmap bitmap, int left, int top, int module)
	{
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				int column = (int)Math.Floor((x - left) / (double)module);
				int row = (int)Math.Floor((y - top) / (double)module);
				bool dark = column >= 0 && row >= 0 && column < code.Columns && row < code.Rows && code[column, row];
				Color expected = dark ? Color.Black : Color.White;
				Assert.True(bitmap.GetPixel(x, y).ToArgb() == expected.ToArgb(), $"({x}, {y}) is {bitmap.GetPixel(x, y)}, not {expected}");
			}
		}
	}

	[Theory]
	[InlineData(BarcodeFormat.QrCode, 1, 4)]
	[InlineData(BarcodeFormat.QrCode, 5, 4)]
	[InlineData(BarcodeFormat.DataMatrix, 3, 2)]
	public void ToBitmapDrawsEveryModule(BarcodeFormat format, int module, int quiet)
	{
		Barcode code = Barcode.Create(Link, format);
		using Bitmap bitmap = code.ToBitmap(module);
		Assert.Equal((code.Columns + (2 * quiet)) * module, bitmap.Width);
		Assert.Equal((code.Rows + (2 * quiet)) * module, bitmap.Height);
		AssertSharp(code, bitmap, quiet * module, quiet * module, module);
	}

	[Theory]
	[InlineData(1F, 0F)]
	[InlineData(1.5F, 0F)]
	[InlineData(1.25F, 0.3F)]
	[InlineData(0.8F, -0.45F)]
	public void ModulesAreWholePixelsAtAnyScale(float scale, float offset)
	{
		Barcode code = Barcode.Create(Link);
		using Bitmap bitmap = new(300, 300);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			graphics.Clear(Color.White);
			graphics.ScaleTransform(scale, scale);
			code.Draw(graphics, new RectangleF((10 + offset) / scale, (10 + offset) / scale, 271.3F / scale, 277F / scale));
		}

		int module = (int)(271.3F / (code.Columns + 8));
		(int left, int top) = Find(bitmap);
		AssertSharp(code, bitmap, left, top, module);

		// In the middle of the rectangle.
		Assert.InRange(left + (code.Columns * module / 2F), 10 + offset + (271.3F / 2) - 1, 10 + offset + (271.3F / 2) + 1);
	}

	private static (int Left, int Top) Find(Bitmap bitmap)
	{
		int left = int.MaxValue;
		int top = int.MaxValue;
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				if (IsDark(bitmap, x, y))
				{
					left = Math.Min(left, x);
					top = Math.Min(top, y);
				}
			}
		}

		return (left, top);
	}

	[Fact]
	public void BarsHaveTheSameWidthsAtAnyScale()
	{
		Barcode code = Barcode.Create("SDM-2026", BarcodeFormat.Code128);
		using Bitmap bitmap = new(500, 80);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			graphics.Clear(Color.White);
			graphics.ScaleTransform(1.5F, 1.5F);
			code.Draw(graphics, new RectangleF(0, 0, 500 / 1.5F, 80 / 1.5F));
		}

		int module = 500 / (code.Columns + 20);
		int left = Find(bitmap).Left;
		for (int x = 0; x < code.Columns * module; x++)
		{
			Assert.Equal((code[x / module, 0] ? Color.Black : Color.White).ToArgb(), bitmap.GetPixel(left + x, 5).ToArgb());
		}
	}

	[Theory]
	[InlineData(BarcodeModuleShape.Rounded)]
	[InlineData(BarcodeModuleShape.Dot)]
	public void ShapesFillTheMiddleOfEachModule(BarcodeModuleShape shape)
	{
		Barcode code = Barcode.Create(Link);
		using Bitmap bitmap = code.ToBitmap(9, new() { ModuleShape = shape, ForeColor = Color.Navy });
		for (int row = 0; row < code.Rows; row++)
		{
			for (int column = 0; column < code.Columns; column++)
			{
				Color expected = code[column, row] ? Color.Navy : Color.White;
				Assert.Equal(expected.ToArgb(), bitmap.GetPixel(((column + 4) * 9) + 4, ((row + 4) * 9) + 4).ToArgb());
			}
		}

		// The corner of a single module is free.
		(int x, int y) = FindSingle(code);
		Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel((x + 4) * 9, (y + 4) * 9).ToArgb());
	}

	private static (int Column, int Row) FindSingle(Barcode code)
	{
		for (int row = 9; row < code.Rows - 9; row++)
		{
			for (int column = 9; column < code.Columns - 9; column++)
			{
				if (code[column, row] && !code[column - 1, row] && !code[column + 1, row] && !code[column, row - 1] && !code[column, row + 1])
				{
					return (column, row);
				}
			}
		}

		throw new InvalidOperationException("No single module.");
	}

	[Theory]
	[InlineData(90F)]
	[InlineData(180F)]
	[InlineData(30F)]
	public void Rotates(float angle)
	{
		Barcode code = Barcode.Create(Link);
		using Bitmap bitmap = new(400, 400);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			graphics.Clear(Color.White);
			graphics.TranslateTransform(200, 200);
			graphics.RotateTransform(angle);
			code.Draw(graphics, new RectangleF(-123, -123, 246, 246));
		}

		// Only right angles have whole pixels for a module.
		double radians = angle * Math.PI / 180;
		double module = 246.0 / (code.Columns + 8);
		module = angle % 90 == 0 ? Math.Floor(module) : module;
		for (int row = 0; row < code.Rows; row++)
		{
			for (int column = 0; column < code.Columns; column++)
			{
				double x = (column + 0.5 - (code.Columns / 2.0)) * module;
				double y = (row + 0.5 - (code.Rows / 2.0)) * module;
				int px = (int)Math.Floor(200 + (x * Math.Cos(radians)) - (y * Math.Sin(radians)));
				int py = (int)Math.Floor(200 + (x * Math.Sin(radians)) + (y * Math.Cos(radians)));
				Assert.True(code[column, row] == IsDark(bitmap, px, py), $"{column}, {row}");
			}
		}
	}

	[Fact]
	public void RecordsVectorsInAMetafile()
	{
		Barcode code = Barcode.Create(Link);
		using MemoryStream stream = new();
		using (Metafile recording = new(stream, IntPtr.Zero, new Rectangle(0, 0, 100, 100), MetafileFrameUnit.Pixel, EmfType.EmfPlusOnly))
		using (Graphics graphics = Graphics.FromImage(recording))
		{
			code.Draw(graphics, new RectangleF(0, 0, 100, 100));
		}

		stream.Position = 0;
		using Metafile metafile = new(stream);
		using Bitmap bitmap = new(800, 800);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			graphics.DrawImage(metafile, 0, 0, 800, 800);
		}

		// The recording has no pixels to align to: the whole rectangle is used, and the picture is sharp at any size.
		double module = 800.0 / (code.Columns + 8);
		for (int row = 0; row < code.Rows; row++)
		{
			for (int column = 0; column < code.Columns; column++)
			{
				Assert.Equal(code[column, row], IsDark(bitmap, (int)((column + 4.5) * module), (int)((row + 4.5) * module)));
			}
		}
	}

	[Fact]
	public void RestoresTheGraphics()
	{
		using Bitmap bitmap = new(200, 200);
		using Graphics graphics = Graphics.FromImage(bitmap);
		graphics.SmoothingMode = SmoothingMode.HighQuality;
		graphics.TranslateTransform(3, 4);
		SmoothingMode smoothing = graphics.SmoothingMode;
		Barcode.Create("9501101530003", BarcodeFormat.Ean13).Draw(graphics, new RectangleF(0, 0, 190, 100));
		Assert.Equal(smoothing, graphics.SmoothingMode);
		Assert.Equal(PixelOffsetMode.Default, graphics.PixelOffsetMode);
		using Matrix matrix = graphics.Transform;
		Assert.Equal(new[] { 1F, 0F, 0F, 1F, 3F, 4F }, matrix.Elements);
	}

	[Fact]
	public void TextAndGuardBars()
	{
		Barcode code = Barcode.Create("9501101530003", BarcodeFormat.Ean13);
		using Bitmap with = code.ToBitmap(4);
		using Bitmap without = code.ToBitmap(4, new() { ShowText = false });
		Assert.Equal((95 + 18) * 4, with.Width);
		Assert.Equal(79 * 4, with.Height);
		Assert.Equal(69 * 4, without.Height);

		// Below the other bars, the guard bars go on for 5 modules, with the digits between them.
		int y = 70 * 4;
		Assert.True(IsDark(with, 11 * 4, y) && IsDark(with, 13 * 4, y) && IsDark(with, 57 * 4, y));
		int dark = 0;
		for (int x = 15 * 4; x < 56 * 4; x++)
		{
			for (int row = 71 * 4; row < 79 * 4; row++)
			{
				dark += IsDark(with, x, row) ? 1 : 0;
			}
		}

		Assert.InRange(dark, 300, 3000);
	}

	[Fact]
	public void QuietZoneAndColors()
	{
		Barcode code = Barcode.Create("1");
		using Bitmap bitmap = code.ToBitmap(2, new() { QuietZone = 0, BackColor = Color.Transparent, ForeColor = Color.DarkGreen });
		Assert.Equal(new Size(42, 42), bitmap.Size);
		Assert.Equal(Color.DarkGreen.ToArgb(), bitmap.GetPixel(0, 0).ToArgb());
		Assert.Equal(0, bitmap.GetPixel(2, 2).A);
	}

	[Fact]
	public void ALogoIsOnlyAsLargeAsIsSafe()
	{
		using Bitmap logo = new(20, 10);
		using (Graphics graphics = Graphics.FromImage(logo))
		{
			graphics.Clear(Color.Red);
		}

		Barcode high = Barcode.Create(Link, BarcodeFormat.QrCode, new() { ErrorCorrection = BarcodeErrorCorrection.High });
		using Bitmap bitmap = high.ToBitmap(6, new() { Logo = logo });
		Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(bitmap.Width / 2, bitmap.Height / 2).ToArgb());
		int wide = Enumerable.Range(0, bitmap.Width).Count(x => bitmap.GetPixel(x, bitmap.Height / 2).ToArgb() == Color.Red.ToArgb());
		Assert.InRange(wide / 6.0 / high.Columns, 0.15, 0.25);

		Barcode low = Barcode.Create(BarcodeTests.Repeat("abcdefgh", 17), BarcodeFormat.QrCode, new() { ErrorCorrection = BarcodeErrorCorrection.Low });
		Assert.Equal(BarcodeErrorCorrection.Low, low.ErrorCorrection);
		Assert.Throws<InvalidOperationException>(() => low.ToBitmap(6, new() { Logo = logo, LogoSize = 0.3F }));
		Assert.Throws<ArgumentException>(() => Barcode.Create("1", BarcodeFormat.DataMatrix).ToBitmap(6, new() { Logo = logo }));
	}

	[Fact]
	public void RefusesARectangleWithoutRoom()
	{
		using Bitmap bitmap = new(200, 200);
		using Graphics graphics = Graphics.FromImage(bitmap);
		Assert.Throws<ArgumentException>(() => Barcode.Create("1").Draw(graphics, new RectangleF(0, 0, 0, 10)));
		Assert.Throws<ArgumentException>(() => Barcode.Create("1", BarcodeFormat.Code128).Draw(graphics, new RectangleF(0, 0, 200, 8)));
		Assert.Throws<ArgumentNullException>(() => Barcode.Create("1").Draw(null!, new RectangleF(0, 0, 10, 10)));
	}
}
