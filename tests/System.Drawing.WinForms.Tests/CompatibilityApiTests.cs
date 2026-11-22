// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Design;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Reflection;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// The System.Drawing.Common members compiled Windows Forms applications bind to that SDM lacked (WinForms-NT
/// docs/BINARY-COMPAT.md, "What System.Drawing.Managed lacks").
/// </summary>
public class CompatibilityApiTests
{
	[Fact]
	public void RotateFlipTypeAliasesHaveTheValuesOfSystemDrawingCommon()
	{
		Assert.Equal(RotateFlipType.Rotate180FlipX, RotateFlipType.RotateNoneFlipY);
		Assert.Equal(RotateFlipType.Rotate270FlipX, RotateFlipType.Rotate90FlipY);
		Assert.Equal(RotateFlipType.RotateNoneFlipX, RotateFlipType.Rotate180FlipY);
		Assert.Equal(RotateFlipType.Rotate90FlipX, RotateFlipType.Rotate270FlipY);
		Assert.Equal(RotateFlipType.Rotate180FlipNone, RotateFlipType.RotateNoneFlipXY);
		Assert.Equal(RotateFlipType.Rotate270FlipNone, RotateFlipType.Rotate90FlipXY);
		Assert.Equal(RotateFlipType.RotateNoneFlipNone, RotateFlipType.Rotate180FlipXY);
		Assert.Equal(RotateFlipType.Rotate90FlipNone, RotateFlipType.Rotate270FlipXY);
	}

	[Fact]
	public void HeifIsAnImageFormat()
	{
		Assert.Equal(new Guid("b96b3cb6-0728-11d3-9d7b-0000f81ef32e"), ImageFormat.Heif.Guid);
		Assert.Equal("Heif", ImageFormat.Heif.ToString());
	}

	[Fact]
	public void SmallTypesExist()
	{
		Assert.Equal(32, (int)StringUnit.Em);
		Assert.Equal((int)GraphicsUnit.Millimeter, (int)StringUnit.Millimeter);
		Assert.Equal(1, (int)ColorMode.Argb64Mode);
		Assert.Equal(4, (int)PaletteFlags.Halftone);
		Assert.NotNull(typeof(BitmapSuffixInSameAssemblyAttribute).GetCustomAttribute<AttributeUsageAttribute>());
		Assert.True(typeof(Attribute).IsAssignableFrom(typeof(BitmapSuffixInSatelliteAssemblyAttribute)));

		CategoryNameCollection names = new(["Layout", "Appearance"]);
		CategoryNameCollection copy = new(names);
		Assert.Equal(2, copy.Count);
		Assert.Equal("Appearance", copy[1]);
		Assert.True(copy.Contains("Layout"));
		Assert.Equal(1, copy.IndexOf("Appearance"));
	}

	[Fact]
	public void GetFamiliesOfAGraphicsAreTheInstalledFamilies()
	{
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
#pragma warning disable CS0618 // Obsolete, as in System.Drawing.Common
		Assert.Equal(FontFamily.Families, FontFamily.GetFamilies(g));
		Assert.Throws<ArgumentNullException>(() => FontFamily.GetFamilies(null!));
#pragma warning restore CS0618
	}

	[Fact]
	public void FontNameConverterIsDisposable()
	{
		using IDisposable converter = new FontConverter.FontNameConverter();
		Assert.NotNull(converter);
	}

	[Fact]
	public void PrivateFontCollectionOverridesDispose()
	{
		MethodInfo? dispose = typeof(PrivateFontCollection).GetMethod("Dispose", BindingFlags.Instance | BindingFlags.NonPublic, null, [typeof(bool)], null);
		Assert.NotNull(dispose);
		Assert.Equal(typeof(PrivateFontCollection), dispose.DeclaringType);
	}

	[Fact]
	public void MetafileCommentIsRecorded()
	{
		byte[] comment = "SDM metafile comment"u8.ToArray();
		using MemoryStream stream = new();
		using (Bitmap reference = new(1, 1))
		using (Graphics referenceGraphics = Graphics.FromImage(reference))
		{
			IntPtr hdc = IntPtr.Zero;
			using Metafile metafile = new(stream, hdc, new RectangleF(0, 0, 100, 100), MetafileFrameUnit.Pixel, EmfType.EmfPlusOnly);
			using Graphics g = Graphics.FromImage(metafile);
			g.AddMetafileComment(comment);
			Assert.Throws<ArgumentNullException>(() => g.AddMetafileComment(null!));

			// Nothing happens on a graphics that does not record.
			referenceGraphics.AddMetafileComment(comment);
		}

		Assert.True(stream.ToArray().AsSpan().IndexOf(comment) > 0);
	}

	[Fact]
	public void CachedBitmapIsDrawnAtItsPosition()
	{
		using Bitmap source = new(2, 2);
		source.SetPixel(0, 0, Color.Red);
		source.SetPixel(1, 1, Color.Blue);
		using Bitmap target = new(10, 10);
		using Graphics g = Graphics.FromImage(target);
		CachedBitmap cached = new(source, g);
		source.SetPixel(0, 0, Color.Green);
		g.DrawCachedBitmap(cached, 3, 4);
		Assert.Equal(Color.Red.ToArgb(), target.GetPixel(3, 4).ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), target.GetPixel(4, 5).ToArgb());

		// A translation is allowed, a scale is not.
		g.TranslateTransform(2, 0);
		g.DrawCachedBitmap(cached, 3, 4);
		Assert.Equal(Color.Red.ToArgb(), target.GetPixel(5, 4).ToArgb());
		g.ScaleTransform(2, 2);
		Assert.Throws<InvalidOperationException>(() => g.DrawCachedBitmap(cached, 0, 0));

		cached.Dispose();
		g.ResetTransform();
		Assert.Throws<ArgumentException>(() => g.DrawCachedBitmap(cached, 0, 0));
		Assert.Throws<ArgumentNullException>(() => new CachedBitmap(null!, g));
	}

	[Fact]
	public void ToolboxBitmapFromAFile()
	{
		string file = Path.Combine(Path.GetTempPath(), "sdm-toolbox-" + Guid.NewGuid().ToString("N") + ".bmp");
		try
		{
			using (Bitmap bmp = new(16, 16))
			{
				using (Graphics g = Graphics.FromImage(bmp))
				{
					g.Clear(Color.Magenta);
					g.FillRectangle(Brushes.Navy, 4, 4, 8, 8);
				}

				bmp.Save(file, ImageFormat.Bmp);
			}

			ToolboxBitmapAttribute attribute = new(file);
			Image? small = attribute.GetImage(typeof(object));
			Assert.NotNull(small);
			Assert.Equal(new Size(16, 16), small.Size);

			// The small image of a file is returned as read (System.Drawing.Common).
			Assert.Equal(Color.Magenta.ToArgb(), ((Bitmap)small).GetPixel(0, 15).ToArgb());
			Assert.Equal(Color.Navy.ToArgb(), ((Bitmap)small).GetPixel(8, 8).ToArgb());

			// The large image is the small one scaled, its bottom-left color made transparent.
			Image? large = attribute.GetImage(new object(), true);
			Assert.Equal(new Size(32, 32), large!.Size);
			Assert.Equal(0, ((Bitmap)large).GetPixel(0, 31).A);
			Assert.Null(attribute.GetImage((object?)null));
		}
		finally
		{
			File.Delete(file);
		}

		Assert.Null(ToolboxBitmapAttribute.Default.GetImage(typeof(CompatibilityApiTests)));
		Assert.Null(ToolboxBitmapAttribute.GetImageFromResource(typeof(CompatibilityApiTests), null, false));
		Assert.True(ToolboxBitmapAttribute.Default.Equals(ToolboxBitmapAttribute.Default));
	}

#if NET9_0_OR_GREATER
	[Theory]
	[InlineData(PaletteType.FixedBlackAndWhite, 2)]
	[InlineData(PaletteType.FixedHalftone8, 16)]
	[InlineData(PaletteType.FixedHalftone27, 35)]
	[InlineData(PaletteType.FixedHalftone64, 72)]
	[InlineData(PaletteType.FixedHalftone125, 133)]
	[InlineData(PaletteType.FixedHalftone216, 224)]
	[InlineData(PaletteType.FixedHalftone252, 252)]
	[InlineData(PaletteType.FixedHalftone256, 256)]
	public void FixedPalettesHaveTheDocumentedSizes(PaletteType type, int count)
	{
		ColorPalette palette = new(type);
		Assert.Equal(count, palette.Entries.Length);
		Assert.Equal(palette.Entries.Length, palette.Entries.Distinct().Count());
		Assert.Contains(Color.FromArgb(255, 255, 255, 255), palette.Entries);
	}

	[Fact]
	public void CustomAndOptimalAreNotFixedPalettes()
	{
		Assert.Throws<ArgumentException>(() => new ColorPalette(PaletteType.Custom));
		Assert.Throws<ArgumentException>(() => new ColorPalette(PaletteType.Optimal));
		ColorPalette custom = new(Color.Red, Color.Blue);
		Assert.Equal(0, custom.Flags);
		Assert.Equal(2, custom.Entries.Length);
	}

	[Fact]
	public void OptimalPaletteHasTheColorsOfTheBitmap()
	{
		using Bitmap bitmap = ThreeColors();
		ColorPalette palette = ColorPalette.CreateOptimalPalette(4, false, bitmap);
		Assert.InRange(palette.Entries.Length, 3, 4);
		Assert.Contains(Color.Red.ToArgb(), palette.Entries.Select(c => c.ToArgb()));
		Assert.Contains(Color.Lime.ToArgb(), palette.Entries.Select(c => c.ToArgb()));

		ColorPalette transparent = ColorPalette.CreateOptimalPalette(4, true, bitmap);
		Assert.Equal(0, transparent.Entries[^1].A);
		Assert.Throws<ArgumentException>(() => ColorPalette.CreateOptimalPalette(0, false, bitmap));
		Assert.Throws<ArgumentNullException>(() => ColorPalette.CreateOptimalPalette(4, false, null!));
	}

	[Fact]
	public void ConvertFormatToIndexedKeepsTheColors()
	{
		using Bitmap bitmap = ThreeColors();
		bitmap.ConvertFormat(PixelFormat.Format8bppIndexed);
		Assert.Equal(PixelFormat.Format8bppIndexed, bitmap.PixelFormat);
		Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(0, 0).ToArgb());
		Assert.Equal(Color.Lime.ToArgb(), bitmap.GetPixel(1, 0).ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), bitmap.GetPixel(2, 0).ToArgb());

		bitmap.ConvertFormat(PixelFormat.Format24bppRgb);
		Assert.Equal(PixelFormat.Format24bppRgb, bitmap.PixelFormat);
		Assert.Equal(Color.Blue.ToArgb(), bitmap.GetPixel(2, 0).ToArgb());
	}

	[Fact]
	public void ConvertFormatDithersGrayToBlackAndWhite()
	{
		foreach (DitherType dither in new[] { DitherType.ErrorDiffusion, DitherType.Ordered8x8 })
		{
			using Bitmap bitmap = new(16, 16);
			using (Graphics g = Graphics.FromImage(bitmap))
			{
				g.Clear(Color.FromArgb(128, 128, 128));
			}

			bitmap.ConvertFormat(PixelFormat.Format1bppIndexed, dither, PaletteType.FixedBlackAndWhite);
			Assert.Equal(PixelFormat.Format1bppIndexed, bitmap.PixelFormat);
			int white = 0;
			for (int y = 0; y < 16; y++)
			{
				for (int x = 0; x < 16; x++)
				{
					white += bitmap.GetPixel(x, y).R == 255 ? 1 : 0;
				}
			}

			Assert.InRange(white, 96, 160);
		}

		using Bitmap other = new(2, 2);
		Assert.Throws<ArgumentException>(() => other.ConvertFormat(PixelFormat.Format8bppIndexed, DitherType.None, PaletteType.Custom));
		Assert.Throws<ArgumentException>(() => other.ConvertFormat(PixelFormat.Format16bppGrayScale, DitherType.None));
	}

	private static Bitmap ThreeColors()
	{
		Bitmap bitmap = new(3, 1, PixelFormat.Format32bppArgb);
		bitmap.SetPixel(0, 0, Color.Red);
		bitmap.SetPixel(1, 0, Color.Lime);
		bitmap.SetPixel(2, 0, Color.Blue);
		return bitmap;
	}
#endif
}
