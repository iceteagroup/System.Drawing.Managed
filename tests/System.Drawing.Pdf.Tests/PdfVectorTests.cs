// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Encoder = System.Drawing.Imaging.Encoder;
using Xunit;

namespace System.Drawing.Pdf.Tests;

/// <summary>Saving metafiles and SVG images as vector PDF pages (phase 2 of docs/pdf/PLAN.md).</summary>
public sealed class PdfVectorTests
{
	[Fact]
	public void SvgImageIsAVectorPage()
	{
		const string Svg = "<svg xmlns='http://www.w3.org/2000/svg' width='48' height='24'><rect width='48' height='24' fill='#ff0000'/></svg>";
		using Image svg = Image.FromStream(new MemoryStream(Encoding.UTF8.GetBytes(Svg)));
		PdfFileReader.Page page = Assert.Single(PdfFileReader.FromImage(svg).Pages);
		Assert.Equal(36, page.Width);
		Assert.Equal(18, page.Height);
		Assert.Empty(page.Images);

		// Device space is the page at 96 dpi, y down.
		Assert.StartsWith("0.75 0 0 -0.75 0 18 cm\n", page.Content);
		Assert.Contains("1 0 0 rg\n", page.Content);
		Assert.True(page.Content.Contains("\nf\n"), page.Content);
	}

	[Fact]
	public void MetafileIsAVectorPage()
	{
		using Metafile metafile = Record(g =>
		{
			g.FillRectangle(Brushes.Red, 0, 0, 10, 10);
			using Pen pen = new(Color.Blue, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round };
			g.DrawLine(pen, 2, 20, 40, 20);
		});

		PdfFileReader.Page page = Assert.Single(PdfFileReader.FromImage(metafile).Pages);
		Assert.Equal(36, page.Width);
		Assert.Equal(18, page.Height);
		Assert.Empty(page.Images);
		Assert.Contains("1 0 0 rg\n", page.Content);
		Assert.Contains("0 0 1 RG\n", page.Content);
		Assert.True(page.Content.Contains("3 w 1 J "), page.Content);
		Assert.Contains("\nS\n", page.Content);
	}

	[Fact]
	public void ClearOfAMetafileFillsThePage()
	{
		using Metafile metafile = Record(g =>
		{
			g.Clear(Color.Orange);
			g.SetClip(new Rectangle(10, 5, 20, 10));
			g.TranslateTransform(100, 100);
			g.Clear(Color.Blue);
		});
		using MemoryStream saved = new();
		metafile.Save(saved, ImageFormat.Pdf);
		saved.Position = 0;
		using Image pdf = Image.FromStream(saved);
		using Bitmap page = new(pdf);
		Assert.Equal(Color.Orange.ToArgb(), page.GetPixel(2, 2).ToArgb());
		Assert.Equal(Color.Orange.ToArgb(), page.GetPixel(45, 21).ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), page.GetPixel(20, 10).ToArgb());
		Assert.Equal(Color.Orange.ToArgb(), page.GetPixel(32, 10).ToArgb());
	}

	[Fact]
	public void TextIsSelectablePdfText()
	{
		using Metafile metafile = Record(g =>
		{
			using Font font = new(FontFamily.GenericSansSerif, 12, FontStyle.Underline);
			g.DrawString("Ab\u00E9", font, Brushes.Black, 2, 2);
		});

		PdfFileReader reader = PdfFileReader.FromImage(metafile);
		PdfFileReader.Page page = Assert.Single(reader.Pages);
		Assert.Empty(page.Images);
		Assert.Contains("BT\n", page.Content);
		Assert.Contains(" Tf\n", page.Content);
		Assert.Contains("] TJ\n", page.Content);

		// The underline is a filled path.
		Assert.Contains("ET\n", page.Content);
		Assert.Contains("\nf\nQ\n", page.Content);

		// A Type 0 font with an embedded TrueType subset and a ToUnicode CMap.
		Match font = Regex.Match(page.Dictionary, @"/Font << /F\d+ (\d+) 0 R >>");
		Assert.True(font.Success, page.Dictionary);
		string type0 = reader.Dictionary(int.Parse(font.Groups[1].Value, CultureInfo.InvariantCulture));
		Assert.Contains("/Subtype /Type0", type0);
		Assert.Contains("/Encoding /Identity-H", type0);
		Assert.Matches(@"/BaseFont /[A-Z]{6}\+", type0);

		string cmap = Encoding.ASCII.GetString(reader.Stream(PdfFileReader.Reference(type0, "ToUnicode"), out _));
		Assert.Matches(@"<[0-9A-F]{4}> <0041>", cmap);
		Assert.Matches(@"<[0-9A-F]{4}> <0062>", cmap);
		Assert.Matches(@"<[0-9A-F]{4}> <00E9>", cmap);

		string cidFont = reader.Dictionary(int.Parse(Regex.Match(type0, @"/DescendantFonts \[(\d+) 0 R\]").Groups[1].Value, CultureInfo.InvariantCulture));
		Assert.Contains("/Subtype /CIDFontType2", cidFont);
		Assert.Contains("/CIDToGIDMap /Identity", cidFont);
		string descriptor = reader.Dictionary(PdfFileReader.Reference(cidFont, "FontDescriptor"));
		byte[] fontFile = reader.Stream(PdfFileReader.Reference(descriptor, "FontFile2"), out _);

		// The subset is a font that loads.
		using PrivateFontCollection collection = new();
		IntPtr memory = Marshal.AllocCoTaskMem(fontFile.Length);
		try
		{
			Marshal.Copy(fontFile, 0, memory, fontFile.Length);
			collection.AddMemoryFont(memory, fontFile.Length);
			Assert.Single(collection.Families);
		}
		finally
		{
			Marshal.FreeCoTaskMem(memory);
		}
	}

	[Fact]
	public void FontsAreSharedByPages()
	{
		using Metafile first = Record(g => g.DrawString("One", SystemFonts.DefaultFont, Brushes.Black, 2, 2));
		using Metafile second = Record(g => g.DrawString("Two", SystemFonts.DefaultFont, Brushes.Black, 2, 2));
		ImageCodecInfo pdf = ImageCodecInfo.GetEncoder(ImageFormat.Pdf)!;
		using MemoryStream stream = new();
		using (EncoderParameters start = new(1))
		{
			start.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
			first.Save(stream, pdf, start);
		}

		using (EncoderParameters add = new(1))
		{
			add.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.FrameDimensionPage);
			first.SaveAdd(second, add);
		}

		using (EncoderParameters flush = new(1))
		{
			flush.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.Flush);
			first.SaveAdd(flush);
		}

		PdfFileReader reader = new(stream.ToArray());
		Assert.Equal(2, reader.Pages.Count);
		string font0 = Regex.Match(reader.Pages[0].Dictionary, @"/Font <<[^>]*>>").Value;
		Assert.NotEmpty(font0);
		Assert.Equal(font0, Regex.Match(reader.Pages[1].Dictionary, @"/Font <<[^>]*>>").Value);
	}

	[Fact]
	public void TextWithAGradientBrushIsShadedOutlines()
	{
		using Metafile metafile = Record(g =>
		{
			using LinearGradientBrush brush = new(new Point(0, 0), new Point(40, 0), Color.Red, Color.Blue);
			using Font font = new(FontFamily.GenericSansSerif, 12);
			g.DrawString("Ab", font, brush, 2, 2);
		});

		PdfFileReader.Page page = Assert.Single(PdfFileReader.FromImage(metafile).Pages);
		Assert.DoesNotContain("BT\n", page.Content);
		Assert.Contains(" sh\n", page.Content);
	}

	[Fact]
	public void TranslucentBrushesUseExtGState()
	{
		using Metafile metafile = Record(g =>
		{
			using SolidBrush brush = new(Color.FromArgb(128, 0, 128, 0));
			g.FillEllipse(brush, 4, 4, 20, 12);
		});

		PdfFileReader reader = PdfFileReader.FromImage(metafile);
		PdfFileReader.Page page = Assert.Single(reader.Pages);
		Assert.Contains("/Fa128 gs\n", page.Content);
		Assert.Contains("/Fa128 << /ca 0.502 >>", page.Dictionary);
	}

	[Fact]
	public void ClipsAreClipPaths()
	{
		using Metafile metafile = Record(g =>
		{
			g.SetClip(new Rectangle(5, 5, 20, 10));
			g.FillRectangle(Brushes.Red, 0, 0, 48, 24);
		});

		PdfFileReader.Page page = Assert.Single(PdfFileReader.FromImage(metafile).Pages);
		Assert.Contains("5 5 20 10 re W n\n", page.Content);
	}

	[Fact]
	public void LinearGradientsAreAxialShadings()
	{
		using Metafile metafile = Record(g =>
		{
			using LinearGradientBrush brush = new(new Point(0, 0), new Point(40, 0), Color.Red, Color.Blue);
			brush.SetSigmaBellShape(0.5F);
			g.FillEllipse(brush, 0, 0, 40, 20);
		});

		PdfFileReader reader = PdfFileReader.FromImage(metafile);
		PdfFileReader.Page page = Assert.Single(reader.Pages);
		Assert.Empty(page.Images);
		Assert.Contains(" W n\n", page.Content);
		Assert.Contains(" sh\n", page.Content);
		Match shading = Regex.Match(page.Dictionary, @"/Shading << /Sh\d+ (\d+) 0 R >>");
		Assert.True(shading.Success, page.Dictionary);
		string dictionary = reader.Dictionary(int.Parse(shading.Groups[1].Value, CultureInfo.InvariantCulture));
		Assert.Contains("/ShadingType 2", dictionary);
		Assert.Contains("/FunctionType 3", dictionary);
		Assert.Contains("/Extend [true true]", dictionary);
	}

	[Fact]
	public void TiledGradientsAreRasterIslands()
	{
		using Metafile metafile = Record(g =>
		{
			// The band is 10 pixels wide and tiles across the 40 pixel ellipse.
			using LinearGradientBrush brush = new(new Point(0, 0), new Point(10, 0), Color.Red, Color.Blue);
			g.FillEllipse(brush, 0, 0, 40, 20);
		});

		PdfFileReader.Page page = Assert.Single(PdfFileReader.FromImage(metafile).Pages);
		PdfFileReader.ImageXObject island = Assert.Single(page.Images).Value;

		// At twice the device resolution and clipped by the ellipse.
		Assert.InRange(island.Width, 78, 82);
		Assert.InRange(island.Height, 38, 42);
		Assert.Contains(" W n\n", page.Content);
		Assert.Contains(" Do\n", page.Content);
		Assert.DoesNotContain(" sh\n", page.Content);
	}

	[Fact]
	public void HatchesAreVectorTilingPatternsInDeviceSpace()
	{
		using Metafile metafile = Record(g =>
		{
			g.RenderingOrigin = new Point(3, 5);
			g.ScaleTransform(2, 2);
			using HatchBrush brush = new(HatchStyle.Cross, Color.Navy, Color.FromArgb(128, Color.Yellow));
			g.FillRectangle(brush, 0, 0, 40, 20);
			g.FillEllipse(brush, 40, 0, 20, 20);
		});

		PdfFileReader reader = PdfFileReader.FromImage(metafile);
		PdfFileReader.Page page = Assert.Single(reader.Pages);
		Assert.Empty(page.Images);
		Match pattern = Assert.Single(Regex.Matches(page.Dictionary, @"/(P\d+) (\d+) 0 R"));
		Assert.Contains("/Pattern cs /" + pattern.Groups[1].Value + " scn\n", page.Content);
		byte[] cell = reader.Stream(int.Parse(pattern.Groups[2].Value, CultureInfo.InvariantCulture), out string dictionary);
		Assert.Contains("/PatternType 1 /PaintType 1", dictionary);
		Assert.Contains("/XStep 8 /YStep 8", dictionary);

		// Device pixels to points, moved to the rendering origin; the world transform does not scale the hatch.
		Match matrix = Regex.Match(dictionary, @"/Matrix \[0.75 0 0 -0.75 2.25 ([\d.]+)\]");
		Assert.True(matrix.Success, dictionary);
		Assert.Equal(page.Height - 3.75, double.Parse(matrix.Groups[1].Value, CultureInfo.InvariantCulture), 3);
		Assert.Contains("/ca 0.502", dictionary);
		string text = Encoding.ASCII.GetString(cell);
		Assert.Contains(" re f\n", text);
		Assert.Contains("0 0 0.502 rg", text);
	}

	[Fact]
	public void TexturesAreImageTilingPatterns()
	{
		using Bitmap texture = new(6, 4, PixelFormat.Format24bppRgb);
		using (Graphics b = Graphics.FromImage(texture))
		{
			b.Clear(Color.Lime);
		}

		using Metafile metafile = Record(g =>
		{
			using TextureBrush brush = new(texture);
			brush.ScaleTransform(3, 3);
			g.FillEllipse(brush, 0, 0, 40, 20);
			g.FillRectangle(brush, 40, 0, 20, 20);

			using TextureBrush mirrored = new(texture, WrapMode.TileFlipX);
			g.FillRectangle(mirrored, 0, 20, 20, 10);
		});

		PdfFileReader reader = PdfFileReader.FromImage(metafile);
		PdfFileReader.Page page = Assert.Single(reader.Pages);
		Match pattern = Assert.Single(Regex.Matches(page.Dictionary, @"/(P\d+) (\d+) 0 R"));
		reader.Stream(int.Parse(pattern.Groups[2].Value, CultureInfo.InvariantCulture), out string dictionary);
		Assert.Contains("/XStep 6 /YStep 4", dictionary);
		Assert.Contains("/Matrix [2.25 0 0 -2.25 ", dictionary);
		int image = PdfFileReader.Reference(dictionary, "T");
		PdfFileReader.ImageXObject texels = new(reader, image);
		Assert.Equal(6, texels.Width);
		Assert.Equal(Color.Lime.ToArgb(), texels.Pixel(2, 1).ToArgb());

		// The flipped wrap mode stays a raster island.
		Assert.Single(page.Images);
	}

	[Fact]
	public void BitmapsInMetafilesAreImageXObjects()
	{
		using Bitmap bitmap = new(8, 4, PixelFormat.Format24bppRgb);
		using (Graphics b = Graphics.FromImage(bitmap))
		{
			b.Clear(Color.Lime);
		}

		using Metafile metafile = Record(g => g.DrawImage(bitmap, new Rectangle(10, 10, 16, 8)));
		PdfFileReader.Page page = Assert.Single(PdfFileReader.FromImage(metafile).Pages);
		PdfFileReader.ImageXObject image = Assert.Single(page.Images).Value;
		Assert.Equal(8, image.Width);
		Assert.Equal(4, image.Height);
		Assert.Equal(Color.Lime.ToArgb(), image.Pixel(3, 2).ToArgb());
	}

	[Fact]
	public void SaveAddMixesRasterAndVectorPages()
	{
		using Bitmap bitmap = new(40, 20, PixelFormat.Format24bppRgb);
		using Metafile metafile = Record(g => g.FillRectangle(Brushes.Red, 0, 0, 10, 10));
		ImageCodecInfo pdf = ImageCodecInfo.GetEncoder(ImageFormat.Pdf)!;
		using MemoryStream stream = new();
		using (EncoderParameters start = new(1))
		{
			start.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
			bitmap.Save(stream, pdf, start);
		}

		using (EncoderParameters add = new(1))
		{
			add.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.FrameDimensionPage);
			bitmap.SaveAdd(metafile, add);
		}

		using (EncoderParameters flush = new(1))
		{
			flush.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.Flush);
			bitmap.SaveAdd(flush);
		}

		PdfFileReader reader = new(stream.ToArray());
		Assert.Equal(2, reader.Pages.Count);
		Assert.Single(reader.Pages[0].Images);
		Assert.Empty(reader.Pages[1].Images);
		Assert.Contains("1 0 0 rg\n", reader.Pages[1].Content);
	}

	[Theory]
	[InlineData("exclude")]
	[InlineData("exclude-ellipse")]
	[InlineData("exclude-winding")]
	[InlineData("exclude-twice")]
	[InlineData("union")]
	[InlineData("xor")]
	[InlineData("complement")]
	[InlineData("fill-exclude")]
	[InlineData("fill-xor-gradient")]
	[InlineData("fill-infinite")]
	[InlineData("fill-inches")]
	[InlineData("fill-rotated")]
	public void CombinedRegionsClipThePage(string name)
	{
		void Draw(Graphics g)
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using GraphicsPath ellipse = new(name == "exclude-winding" ? FillMode.Winding : FillMode.Alternate);
			ellipse.AddEllipse(12, 4, 24, 16);
			using Region region = new(new Rectangle(4, 2, 30, 18));
			switch (name)
			{
				case "exclude":
					g.ExcludeClip(new Rectangle(10, 5, 20, 10));
					break;
				case "exclude-ellipse":
				case "exclude-winding":
					g.SetClip(ellipse, CombineMode.Exclude);
					break;
				case "exclude-twice":
					g.SetClip(new Rectangle(2, 2, 40, 20));
					g.ExcludeClip(new Rectangle(10, 5, 10, 10));
					g.ExcludeClip(new Rectangle(16, 8, 14, 12));
					break;
				case "union":
					g.SetClip(new Rectangle(2, 2, 16, 10));
					g.SetClip(new Rectangle(12, 8, 30, 12), CombineMode.Union);
					break;
				case "xor":
					g.SetClip(new Rectangle(2, 2, 26, 14));
					g.SetClip(new Rectangle(12, 8, 30, 12), CombineMode.Xor);
					break;
				case "complement":
					g.SetClip(new Rectangle(10, 6, 10, 10));
					g.SetClip(new Rectangle(4, 2, 36, 20), CombineMode.Complement);
					break;
				case "fill-exclude":
					region.Exclude(ellipse);
					g.FillRegion(Brushes.Red, region);
					return;
				case "fill-xor-gradient":
					region.Xor(new Rectangle(20, 10, 24, 12));
					using (LinearGradientBrush gradient = new(new Rectangle(0, 0, 48, 24), Color.Red, Color.Blue, 0F))
					{
						g.FillRegion(gradient, region);
					}

					return;
				case "fill-infinite":
					region.MakeInfinite();
					region.Exclude(new Rectangle(8, 6, 20, 10));
					g.FillRegion(Brushes.Red, region);
					return;
				case "fill-inches":
					// The page is 0.5 x 0.25 inch.
					g.PageUnit = GraphicsUnit.Inch;
					using (Region small = new(new RectangleF(0.125F, 0.0625F, 0.25F, 0.125F)))
					{
						small.Exclude(new RectangleF(0.1875F, 0.09375F, 0.0625F, 0.0625F));
						g.FillRegion(Brushes.Red, small);
					}

					return;
				case "fill-rotated":
					g.TranslateTransform(24, -8);
					g.RotateTransform(45);
					region.Xor(new Rectangle(10, 6, 10, 10));
					g.FillRegion(Brushes.Red, region);
					return;
			}

			g.FillRectangle(Brushes.Red, 0, 0, 48, 24);
			g.ResetClip();
			g.FillRectangle(Brushes.Blue, 44, 20, 4, 4);
		}

		using Bitmap expected = new(48, 24);
		using (Graphics g = Graphics.FromImage(expected))
		{
			g.Clear(Color.White);
			Draw(g);
		}

		// Drawn from the metafile, and drawn on the page of a print job.
		using Metafile metafile = Record(Draw);
		using MemoryStream saved = new();
		metafile.Save(saved, ImageFormat.Pdf);
		AssertLooksLike(expected, saved);

		using MemoryStream printed = new();
		using (PrintDocument document = new())
		{
			document.PrintController = new PdfPrintController(printed, leaveOpen: true) { VectorPages = true };
			document.PrintPage += (_, e) =>
			{
				e.Graphics!.PageUnit = GraphicsUnit.Pixel;
				Draw(e.Graphics);
			};
			document.Print();
		}

		AssertLooksLike(expected, printed);
	}

	/// <summary>A source rectangle larger than the image: the wrap mode fills the rest of the destination, as on the screen.</summary>
	[Theory]
	[InlineData(WrapMode.Tile, -10, -8, 40, 32)]
	[InlineData(WrapMode.TileFlipX, -10, -8, 40, 32)]
	[InlineData(WrapMode.TileFlipY, -10, -8, 40, 32)]
	[InlineData(WrapMode.TileFlipXY, -10, -8, 40, 32)]
	[InlineData(WrapMode.TileFlipXY, 10, 8, 40, 32)]
	[InlineData(WrapMode.Clamp, -10, -8, 40, 32)]
	[InlineData(WrapMode.Clamp, 10, 8, 40, 32)]
	[InlineData(WrapMode.Clamp, 30, 20, 20, 20)]
	public void ImagesFollowTheWrapModeBeyondTheirEdges(WrapMode mode, int x, int y, int width, int height)
	{
		using Bitmap picture = new(20, 16, PixelFormat.Format32bppArgb);
		using (Graphics p = Graphics.FromImage(picture))
		{
			p.Clear(Color.White);
			p.FillRectangle(Brushes.Red, 0, 0, 10, 8);
			p.FillRectangle(Brushes.Blue, 10, 8, 10, 8);
		}

		void Draw(Graphics g)
		{
			using ImageAttributes attributes = new();
			attributes.SetWrapMode(mode, Color.Green);
			g.InterpolationMode = InterpolationMode.NearestNeighbor;
			g.PixelOffsetMode = PixelOffsetMode.Half;
			g.DrawImage(picture, new Rectangle(10, 10, 160, 128), x, y, width, height, GraphicsUnit.Pixel, attributes);
		}

		using Bitmap expected = new(180, 150, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(expected))
		{
			g.Clear(Color.White);
			Draw(g);
		}

		MemoryStream stream = new();
		using (Metafile recording = new(stream, IntPtr.Zero, new Rectangle(0, 0, 180, 150), MetafileFrameUnit.Pixel, EmfType.EmfPlusOnly))
		using (Graphics g = Graphics.FromImage(recording))
		{
			Draw(g);
		}

		stream.Position = 0;
		using Metafile metafile = new(stream);
		using MemoryStream pdf = new();
		metafile.Save(pdf, ImageFormat.Pdf);
		pdf.Position = 0;
		using Image image = Image.FromStream(pdf);
		using Bitmap page = new(image);

		// The colors change every 40 x 32 pixels. The points keep away from there, where the page is smooth.
		for (int py = 14; py < 138; py += 8)
		{
			for (int px = 14; px < 170; px += 8)
			{
				Color a = expected.GetPixel(px, py), b = page.GetPixel(px, py);
				Assert.True(Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) <= 6, $"{a} became {b} at {px}, {py}.");
			}
		}
	}

	/// <summary>Compares the upper left corner of the page: at most a few pixels on the edges may differ clearly.</summary>
	private static void AssertLooksLike(Bitmap expected, MemoryStream pdf)
	{
		pdf.Position = 0;
		using Image image = Image.FromStream(pdf);
		using Bitmap page = new(image);
		int different = 0;
		for (int y = 0; y < expected.Height; y++)
		{
			for (int x = 0; x < expected.Width; x++)
			{
				Color a = expected.GetPixel(x, y), b = page.GetPixel(x, y);
				different += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) > 200 ? 1 : 0;
			}
		}

		Assert.True(different <= 30, $"{different} of {expected.Width * expected.Height} pixels differ.");
	}

	private static Metafile Record(Action<Graphics> draw)
	{
		MemoryStream stream = new();
		using (Metafile recording = new(stream, IntPtr.Zero, new Rectangle(0, 0, 48, 24), MetafileFrameUnit.Pixel, EmfType.EmfPlusDual))
		using (Graphics g = Graphics.FromImage(recording))
		{
			draw(g);
		}

		stream.Position = 0;
		return new Metafile(stream);
	}
}
