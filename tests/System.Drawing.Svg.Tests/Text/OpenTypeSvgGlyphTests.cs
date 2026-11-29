// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Text;
using Xunit;

namespace System.Drawing.Svg.Tests.Text;

/// <summary>
/// OpenType SVG glyphs (<see cref="SvgGlyphTable"/>, <see cref="SvgGlyphRenderer"/>) and the painted color glyphs drawn
/// through the public API (DrawString), with the test fonts of the engine tests (ColorFonts/make_color_fonts.py).
/// </summary>
/// <remarks>
/// SvgTest.ttf: U+E100 a linear gradient square, U+E101 a radial gradient square (gzip-compressed document), U+E102 a
/// currentColor ring around a white disc, U+E103 a green square in a 100-unit viewBox, U+E104 a use with a rotation,
/// U+E105 a translucent red disc in the same document as U+E104. Squares span 50-950 units of the 1000-unit em.
/// </remarks>
public class OpenTypeSvgGlyphTests
{
	private static readonly Lazy<OpenTypeFace> Face = new(() =>
	{
		// The renderer is registered with the installed fonts.
		_ = InstalledFonts.Index;
		return FontFile.Load(Data("SvgTest.ttf")).GetFace(0);
	});

	[Fact]
	public void ReadsTheDocuments()
	{
		PaintedGlyphs painted = Assert.IsType<PaintedGlyphs>(Face.Value.Painted);
		SvgGlyphTable table = Assert.IsType<SvgGlyphTable>(painted.Svg);
		Assert.Null(painted.Paints);

		// Six glyphs in five documents (the last two share one).
		Assert.Equal(5, table.Count);
		for (int i = 0; i < 6; i++)
		{
			Assert.True(painted.Contains(Glyph(i)), $"U+E10{i}");
		}

		Assert.False(painted.Contains(1));
		Assert.True(table.UsesForeground(Glyph(2)));
		Assert.False(table.UsesForeground(Glyph(0)));
		Assert.False(table.UsesForeground(Glyph(1)));
	}

	[Fact]
	public void DrawsTheGlyphs()
	{
		PaintedGlyphs painted = Face.Value.Painted!;

		// The linear gradient: red at the bottom left, blue at the top right; the square spans 90 of 100 pixels.
		BitmapGlyph linear = painted.GetGlyph(Glyph(0), 100F, 0xFF000000)!;
		Assert.Equal((90, 90, 5, 95), (linear.Width, linear.Height, linear.BearingX, linear.BearingY));
		Assert.True(IsReddish(Pixel(linear, 2, 87)), Pixel(linear, 2, 87).ToString("X8"));
		Assert.True(IsBluish(Pixel(linear, 87, 2)), Pixel(linear, 87, 2).ToString("X8"));

		// The radial gradient (a gzip-compressed document): red at the center, blue in the corners.
		BitmapGlyph radial = painted.GetGlyph(Glyph(1), 100F, 0xFF000000)!;
		Assert.True(IsReddish(Pixel(radial, 45, 45)), Pixel(radial, 45, 45).ToString("X8"));
		Assert.True(IsBluish(Pixel(radial, 1, 1)), Pixel(radial, 1, 1).ToString("X8"));

		// The viewBox document: 90 of 100 viewBox units, so 90 % of the em.
		BitmapGlyph viewBox = painted.GetGlyph(Glyph(3), 100F, 0xFF000000)!;
		Assert.Equal((90, 90), (viewBox.Width, viewBox.Height));
		Assert.Equal(0xFF1A9933u, Pixel(viewBox, 45, 45));

		// The use with a rotation, and the other glyph of its document: a translucent disc.
		BitmapGlyph use = painted.GetGlyph(Glyph(4), 100F, 0xFF000000)!;
		Assert.NotEqual(use.Width, use.Height);
		BitmapGlyph shared = painted.GetGlyph(Glyph(5), 100F, 0xFF000000)!;
		Assert.InRange(shared.Width, 59, 61);
		Assert.InRange((int)(Pixel(shared, 30, 30) >> 24), 150, 156);
	}

	[Fact]
	public void CurrentColorIsTheTextColor()
	{
		PaintedGlyphs painted = Face.Value.Painted!;
		foreach (uint color in new[] { 0xFFFF0000u, 0xFF0000FFu, 0xFF208020u })
		{
			BitmapGlyph ring = painted.GetGlyph(Glyph(2), 100F, color)!;
			Assert.Equal(color, Pixel(ring, 10, 45));
			Assert.Equal(0xFFFFFFFFu, Pixel(ring, 45, 45));
		}

		// Threads drawing the glyph in different colors at once each get their color (the document is restyled for each).
		Parallel.For(0, 16, i =>
		{
			uint color = (i & 1) == 0 ? 0xFFFF0000u : 0xFF0000FFu;
			BitmapGlyph ring = painted.GetGlyph(Glyph(2), 60F + i, color)!;
			Assert.Equal(color, Pixel(ring, 5, ring.Height / 2));
		});
	}

	[Fact]
	public void DocumentsThatCannotBeDrawnDrawNothing()
	{
		SvgGlyphRenderer renderer = SvgGlyphRenderer.Instance;
		Assert.Null(renderer.Load("not svg"u8.ToArray()));
		object? document = renderer.Load("<svg xmlns='http://www.w3.org/2000/svg'><rect id='glyph7' width='10' height='10'/></svg>"u8.ToArray());
		Assert.NotNull(document);
		uint[] pixels = new uint[100];
		Assert.False(renderer.Render(document!, 8, 1000F, 0.01F, 0F, 10F, 0xFF000000, pixels, 10, 10));
		Assert.True(renderer.Render(document!, 7, 1000F, 1F, 0F, 0F, 0xFF000000, pixels, 10, 10));
		Assert.Equal(0xFF000000u, pixels[55]);

		// Malformed tables: no documents.
		Assert.Null(SvgGlyphTable.Create(new byte[6], 100));
		Assert.Null(SvgGlyphTable.Create(new byte[] { 0, 0, 0, 0, 0, 10, 0, 0, 0, 0, 0, 1, 0, 1, 0, 1, 0, 0, 0, 0xFF, 0, 0, 0, 1 }, 100));
	}

	[Fact]
	public void LargeDocumentsAreReadPerGlyph()
	{
		// A document over the size that is parsed whole: glyph 7 uses a path and a gradient that refers to another, among
		// thousands of definitions; glyph 8 is only in a comment, glyph 9 only in an attribute value.
		const string Root = "<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink'>";
		const string Gradients = "<linearGradient id='g' x1='0' x2='100' gradientUnits='userSpaceOnUse'><stop offset='0' stop-color='#f00'/><stop offset='1' stop-color='#00f'/></linearGradient><linearGradient id='g2' xlink:href='#g'/>";
		const string Glyph = "<g id=\"glyph7\"><use xlink:href='#p50' fill='url(#g2)'/><rect x='0' y='-100' width='20' height='20' fill='#0f0'/></g>";
		var large = new System.Text.StringBuilder(Root + "<defs>");
		for (int i = 0; i < 8000; i++)
		{
			large.Append($"<path id='p{i}' d='M0,0 L100,0 L0,-{i % 100} Z'/>");
		}

		large.Append(Gradients).Append("</defs><!-- <g id=\"glyph8\"><rect width='9' height='9'/></g> -->");
		large.Append("<rect data-note='id=\"glyph9\"' width='1' height='1'/>").Append(Glyph).Append("</svg>");
		byte[] bytes = Encoding.UTF8.GetBytes(large.ToString());
		Assert.True(bytes.Length > SvgGlyphRenderer.LargeDocument);

		SvgGlyphRenderer renderer = SvgGlyphRenderer.Instance;
		object document = renderer.Load(bytes)!;
		uint[] pixels = new uint[100 * 100];
		Assert.True(renderer.Render(document, 7, 1000F, 1F, 0F, 100F, 0xFF000000, pixels, 100, 100));
		Assert.False(renderer.Render(document, 8, 1000F, 1F, 0F, 100F, 0xFF000000, new uint[100 * 100], 100, 100));
		Assert.False(renderer.Render(document, 9, 1000F, 1F, 0F, 100F, 0xFF000000, new uint[100 * 100], 100, 100));

		// The same as the glyph in a small document (parsed whole).
		object small = renderer.Load(Encoding.UTF8.GetBytes(Root + "<defs><path id='p50' d='M0,0 L100,0 L0,-50 Z'/>" + Gradients + "</defs>" + Glyph + "</svg>"))!;
		uint[] expected = new uint[100 * 100];
		Assert.True(renderer.Render(small, 7, 1000F, 1F, 0F, 100F, 0xFF000000, expected, 100, 100));
		Assert.Equal(expected, pixels);

		// The triangle with the gradient (red to blue) and the green square.
		Assert.True(IsReddish(pixels[(98 * 100) + 2]), pixels[(98 * 100) + 2].ToString("X8"));
		Assert.Equal(0xFF00FF00u, pixels[(10 * 100) + 10]);
	}

	[Fact]
	public void DrawStringDrawsSvgAndColrGlyphsInColor()
	{
		using var fonts = new PrivateFontCollection();
		fonts.AddFontFile(Data("SvgTest.ttf"));
		fonts.AddFontFile(Data("ColrV1Test.ttf"));
		FontFamily svg = fonts.Families.Single(f => f.Name == "Svg Test");
		FontFamily colr = fonts.Families.Single(f => f.Name == "Colr V1 Test");

		using var bitmap = new Bitmap(300, 120, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.White);
			using var svgFont = new Font(svg, 40, GraphicsUnit.Pixel);
			using var colrFont = new Font(colr, 40, GraphicsUnit.Pixel);
			using var red = new SolidBrush(Color.Red);
			g.DrawString("", svgFont, red, 0, 0, StringFormat.GenericTypographic);
			g.DrawString("", colrFont, red, 100, 0, StringFormat.GenericTypographic);

			// Rotated: the images are resampled.
			g.TranslateTransform(200, 60);
			g.RotateTransform(30);
			g.DrawString("", svgFont, red, -20, -20, StringFormat.GenericTypographic);
		}

		// The currentColor ring and the COLR foreground ring in the brush color; the viewBox square green, upright and rotated.
		Assert.True(Count(bitmap, new Rectangle(0, 0, 40, 60), c => c.R > 200 && c.G < 60 && c.B < 60) > 100);
		Assert.True(Count(bitmap, new Rectangle(40, 0, 50, 60), c => c.G > 120 && c.R < 60) > 500);
		Assert.True(Count(bitmap, new Rectangle(100, 0, 50, 60), c => c.R > 200 && c.G < 60 && c.B < 60) > 100);
		Assert.True(Count(bitmap, new Rectangle(160, 20, 100, 100), c => c.G > 120 && c.R < 60) > 500);
	}

	private static int Glyph(int index) => Face.Value.GetGlyphIndex(0xE100 + index);

	private static string Data(string file) => Path.Combine(AppContext.BaseDirectory, "ColorFonts", file);

	private static uint Pixel(BitmapGlyph image, int x, int y) => image.Pixels![(y * image.Width) + x];

	private static bool IsReddish(uint p) => ((p >> 16) & 0xFF) > 180 && (p & 0xFF) < 120;

	private static bool IsBluish(uint p) => (p & 0xFF) > 180 && ((p >> 16) & 0xFF) < 120;

	private static int Count(Bitmap bitmap, Rectangle area, Func<Color, bool> match)
	{
		int n = 0;
		for (int y = area.Top; y < area.Bottom; y++)
		{
			for (int x = area.Left; x < area.Right; x++)
			{
				n += match(bitmap.GetPixel(x, y)) ? 1 : 0;
			}
		}

		return n;
	}
}
