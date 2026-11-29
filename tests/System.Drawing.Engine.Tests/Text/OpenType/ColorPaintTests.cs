// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;
using System.Numerics;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.OpenType;

/// <summary>
/// COLR version 1 paint graphs (<see cref="ColorPaintTable"/>, <see cref="ColorPaintRenderer"/>): every paint format,
/// extend, transform and a range of composite modes against Chromium, the variable paints against the static instance
/// fontTools makes, and the malformed graphs.
/// </summary>
/// <remarks>
/// The fonts and the reference come from ColorFonts/make_color_fonts.py (fontTools) and ColorFonts/ColrV1Test-chromium.html
/// (a Chromium screenshot at 64 px, text color #208020, each case at (16, 16) of a 96 px cell, eight per row).
/// </remarks>
public class ColorPaintTests
{
	private const uint TextColor = 0xFF208020;
	private const int Cell = 96;

	private static readonly string[] Cases =
	[
		"linear pad", "linear repeat", "linear reflect", "linear rotated p2", "radial pad", "radial focal", "radial repeat",
		"sweep pad", "sweep reflect", "transform", "rotate around center", "skew", "scale around center", "translate",
		"multiply", "screen", "src in", "dest out", "xor", "hue", "difference", "overlay", "colr glyph", "foreground",
		"translucent stops", "layers", "radial cone", "nested clips",
	];

	private static readonly Lazy<OpenTypeFace> Face = new(() => FontFile.Load(Data("ColrV1Test.ttf")).GetFace(0));
	private static readonly Lazy<uint[]> Reference = new(() => LoadPng(Data("ColrV1Test-chromium.png"), out _, out _));

	public static TheoryData<int, string> CaseData()
	{
		var data = new TheoryData<int, string>();
		for (int i = 0; i < Cases.Length; i++)
		{
			data.Add(i, Cases[i]);
		}

		return data;
	}

	[Fact]
	public void ReadsTheGraphs()
	{
		PaintedGlyphs painted = Assert.IsType<PaintedGlyphs>(Face.Value.Painted);
		ColorPaintTable table = Assert.IsType<ColorPaintTable>(painted.Paints);
		Assert.Null(painted.Svg);
		Assert.Equal(Cases.Length, table.Count);
		for (int i = 0; i < Cases.Length; i++)
		{
			Assert.True(painted.Contains(Glyph(i)), Cases[i]);
		}

		// The shapes the graphs clip with are not color glyphs; nor is a glyph past the font.
		Assert.False(painted.Contains(1));
		Assert.False(painted.Contains(10_000));
		Assert.False(table.TryGetClipBox(Glyph(0), null, out _));
	}

	[Theory]
	[MemberData(nameof(CaseData))]
	public void MatchesChromium(int index, string name)
	{
		BitmapGlyph image = Assert.IsType<BitmapGlyph>(ColorPaintRenderer.Render(Face.Value, Face.Value.Painted!.Paints!, Glyph(index), 64F, TextColor, 256));

		// The image on white, its origin near Chromium's (left 16, baseline about 74): compared at the offset that fits best.
		uint[] cell = new uint[(Cell + 40) * (Cell + 40)];
		Array.Fill(cell, 0xFFFFFFFFu);
		int originX = 16 + 20, originY = 74 + 20;
		for (int y = 0; y < image.Height; y++)
		{
			for (int x = 0; x < image.Width; x++)
			{
				int cx = originX + image.BearingX + x, cy = originY - image.BearingY + y;
				if (cx >= 0 && cy >= 0 && cx < Cell + 40 && cy < Cell + 40)
				{
					cell[(cy * (Cell + 40)) + cx] = OverWhite(image.Pixels![(y * image.Width) + x]);
				}
			}
		}

		uint[] reference = Reference.Value;
		int refX = (index % 8) * Cell, refY = (index / 8) * Cell;
		double best = double.MaxValue;
		for (int dy = -12; dy <= 12; dy++)
		{
			for (int dx = -4; dx <= 4; dx++)
			{
				double sum = 0;
				for (int y = 0; y < Cell; y++)
				{
					for (int x = 0; x < Cell; x++)
					{
						uint a = reference[((refY + y) * 768) + refX + x];
						uint b = cell[((y + 20 + dy) * (Cell + 40)) + x + 20 + dx];
						sum += Math.Abs((int)((a >> 16) & 0xFF) - (int)((b >> 16) & 0xFF))
							+ Math.Abs((int)((a >> 8) & 0xFF) - (int)((b >> 8) & 0xFF))
							+ Math.Abs((int)(a & 0xFF) - (int)(b & 0xFF));
					}
				}

				best = Math.Min(best, sum / (Cell * Cell * 3));
			}
		}

		// Chromium and SDM differ by anti-aliasing at the edges: under 1 level per channel on average (0.1 to 0.7).
		Assert.True(best < 1.5, $"{name}: mean difference {best:F2} per channel");
	}

	[Fact]
	public void TheForegroundGraphTakesTheTextColor()
	{
		ColorPaintTable table = Face.Value.Painted!.Paints!;
		int foreground = Array.IndexOf(Cases, "foreground");
		for (int i = 0; i < Cases.Length; i++)
		{
			Assert.Equal(i == foreground, table.UsesForeground(Glyph(i)));
		}

		// The ring is the text color; the white disc inside is not.
		foreach (uint color in new[] { 0xFFFF0000u, 0xFF0000FFu })
		{
			BitmapGlyph image = ColorPaintRenderer.Render(Face.Value, table, Glyph(foreground), 100F, color, 256)!;
			Assert.Equal(color, PixelAt(image, 10, 50));
			Assert.Equal(0xFFFFFFFFu, PixelAt(image, 50, 50));
		}
	}

	[Fact]
	public void VariablePaintsMatchTheStaticInstance()
	{
		OpenTypeFace variable = FontFile.Load(Data("ColrV1VarTest.ttf")).GetFace(0, [900F]);
		OpenTypeFace instance = FontFile.Load(Data("ColrV1VarTest-wght900.ttf")).GetFace(0);
		OpenTypeFace defaults = FontFile.Load(Data("ColrV1VarTest.ttf")).GetFace(0);
		for (int i = 0; i < 3; i++)
		{
			int glyph = instance.GetGlyphIndex(0xE000 + i);
			BitmapGlyph a = ColorPaintRenderer.Render(variable, variable.Painted!.Paints!, glyph, 64F, TextColor, 256)!;
			BitmapGlyph b = ColorPaintRenderer.Render(instance, instance.Painted!.Paints!, glyph, 64F, TextColor, 256)!;
			BitmapGlyph c = ColorPaintRenderer.Render(defaults, defaults.Painted!.Paints!, glyph, 64F, TextColor, 256)!;
			Assert.Equal((b.Width, b.Height, b.BearingX, b.BearingY), (a.Width, a.Height, a.BearingX, a.BearingY));
			for (int p = 0; p < a.Pixels!.Length; p++)
			{
				Assert.True(Close(a.Pixels[p], b.Pixels![p], 2), $"case {i} pixel {p}: {a.Pixels[p]:X8} at wght 900, {b.Pixels[p]:X8} in the instance");
			}

			// The default instance differs (the deltas are applied).
			Assert.False(c.Width == b.Width && c.Height == b.Height && c.Pixels!.AsSpan().SequenceEqual(b.Pixels), $"case {i} does not vary");
		}
	}

	[Fact]
	public void UsesTheClipBox()
	{
		// Base glyph 7 paints glyph 1 (a box from 50 to 950 units) in red, clipped by the clip box (0, 0)-(500, 500).
		ColorPaintTable table = Assert.IsType<ColorPaintTable>(ColorPaintTable.Create(Colr(withClip: true), Cpal(0xFFFF0000), Face.Value.GlyphCount));
		Assert.True(table.TryGetClipBox(7, null, out RectangleF box));
		Assert.Equal(RectangleF.FromLTRB(0, 0, 500, 500), box);
		BitmapGlyph clipped = ColorPaintRenderer.Render(Face.Value, table, 7, 100F, TextColor, 256)!;
		Assert.Equal((50, 50), (clipped.Width, clipped.Height));
		Assert.Equal(0xFFFF0000u, PixelAt(clipped, 25, 25));

		ColorPaintTable open = ColorPaintTable.Create(Colr(withClip: false), Cpal(0xFFFF0000), Face.Value.GlyphCount)!;
		BitmapGlyph whole = ColorPaintRenderer.Render(Face.Value, open, 7, 100F, TextColor, 256)!;
		Assert.InRange(whole.Width, 90, 92);
	}

	[Fact]
	public void CyclesAndMalformedGraphsDrawNothing()
	{
		// Truncated, the wrong version, no base glyphs: no graphs.
		Assert.Null(ColorPaintTable.Create(new byte[10], default, 100));
		Assert.Null(ColorPaintTable.Create(Colr(withClip: false).AsSpan(0, 20).ToArray(), default, 100));
		byte[] v0 = Colr(withClip: false);
		v0[1] = 0;
		Assert.Null(ColorPaintTable.Create(v0, default, 100));

		// A glyph whose graph refers to itself, and a paint offset past the table: nothing drawn, no exception.
		byte[] cycle = Colr(withClip: false);
		cycle[44] = 11; // PaintColrGlyph
		cycle[45] = 0;
		cycle[46] = 7; // ... of glyph 7 itself
		ColorPaintTable cyclic = ColorPaintTable.Create(cycle, Cpal(0xFFFF0000), Face.Value.GlyphCount)!;
		Assert.Null(ColorPaintRenderer.Render(Face.Value, cyclic, 7, 64F, TextColor, 256));
		Assert.False(cyclic.UsesForeground(7));

		byte[] dangling = Colr(withClip: false);
		dangling[47] = 0x7F; // PaintGlyph's paint offset far past the end
		ColorPaintTable broken = ColorPaintTable.Create(dangling, Cpal(0xFFFF0000), Face.Value.GlyphCount)!;
		Assert.Null(ColorPaintRenderer.Render(Face.Value, broken, 7, 64F, TextColor, 256));
	}

	[Fact]
	public void PaintedGlyphsAreCachedBySizeAndByColorWhereItMatters()
	{
		PaintedGlyphs painted = Face.Value.Painted!;
		int plain = Glyph(0), foreground = Glyph(Array.IndexOf(Cases, "foreground"));
		BitmapGlyph a = painted.GetGlyph(plain, 32F, 0xFF000000)!;
		Assert.Same(a, painted.GetGlyph(plain, 32F, 0xFFFF0000));
		Assert.NotSame(a, painted.GetGlyph(plain, 33F, 0xFF000000));
		Assert.NotSame(painted.GetGlyph(foreground, 32F, 0xFF000000), painted.GetGlyph(foreground, 32F, 0xFFFF0000));
		Assert.Null(painted.GetGlyph(1, 32F, 0xFF000000));

		// A glyph larger than an image is drawn smaller, at the size it reports.
		BitmapGlyph large = painted.GetGlyph(plain, 1000F, 0xFF000000)!;
		Assert.True(large.Width <= PaintedGlyphs.MaxSide && large.Height <= PaintedGlyphs.MaxSide);
		Assert.True(large.PixelsPerEmX < 1000F);
	}

	[Fact]
	public void TheTextPipelineDrawsThePaintedGlyphs()
	{
		var face = new LayoutFace(Face.Value, false, false);
		Assert.True(face.IsColorGlyph(Glyph(0)));
		var layout = new TextLayout();
		layout.Run("", new LayoutFont(face, 40, false, false, null), new RectangleF(0, 0, 0, 0), TextLayoutFormat.Default);

		// Upright text: color masks; the glyph that takes the text color is resampled (masks are not keyed by color).
		var geometry = new TextGeometry { Foreground = 0xFFFF0000 };
		geometry.BuildMaskedFill(layout, Matrix3x2.Identity, null, GlyphMaskMode.ExactArea);
		Assert.Single(geometry.Placements, p => p.Mask.Pixels is not null);
		ColorGlyph resampled = Assert.Single(geometry.ColorGlyphs);
		Assert.Equal(0xFFFF0000u, resampled.Bitmap.Pixels![(resampled.Bitmap.Height / 2 * resampled.Bitmap.Width) + 2]);
		Assert.Equal(0, geometry.Glyphs.FigureCount);

		// Rotated text: both resampled.
		geometry = new TextGeometry();
		geometry.BuildFill(layout, 1F, null);
		Assert.Equal(2, geometry.ColorGlyphs.Count);

		// Outline-only output: no images (the outlines of these glyphs are empty).
		geometry = new TextGeometry { PaintColorGlyphs = false };
		geometry.BuildFill(layout, 1F, null);
		Assert.Empty(geometry.ColorGlyphs);

		// Hosts that place glyphs.
		var target = new PixelBuffer(60, 60, PixelLayout.Format32bppPArgb);
		Assert.True(ColorGlyphRenderer.Draw(new Compositor(target), face, Glyph(0), 40F, new PointF(5, 45), 0xFF000000));
		ReadOnlySpan<byte> row = target.Row(25);
		Assert.Equal(0xFF, row[(4 * 25) + 3]);
	}

	private static int Glyph(int index) => Face.Value.GetGlyphIndex(0xE000 + index);

	private static string Data(string file) => Path.Combine(AppContext.BaseDirectory, "Text", "OpenType", "ColorFonts", file);

	private static uint OverWhite(uint p)
	{
		uint a = p >> 24, k = 255 - a;
		uint r = ((p >> 16) & 0xFF) + k, g = ((p >> 8) & 0xFF) + k, b = (p & 0xFF) + k;
		return 0xFF000000u | (Math.Min(r, 255u) << 16) | (Math.Min(g, 255u) << 8) | Math.Min(b, 255u);
	}

	private static bool Close(uint a, uint b, int tolerance)
	{
		for (int shift = 0; shift < 32; shift += 8)
		{
			if (Math.Abs((int)((a >> shift) & 0xFF) - (int)((b >> shift) & 0xFF)) > tolerance)
			{
				return false;
			}
		}

		return true;
	}

	private static uint PixelAt(BitmapGlyph image, int x, int y) => image.Pixels![(y * image.Width) + x];

	private static uint[] LoadPng(string path, out int width, out int height)
	{
		DecodedImage image = PngDecoder.Decode(File.ReadAllBytes(path));
		PixelBuffer buffer = image.Frames[0].Pixels;
		width = buffer.Width;
		height = buffer.Height;
		var pixels = new uint[width * height];
		for (int y = 0; y < height; y++)
		{
			PixelConverter.ToPArgb(buffer.Layout, buffer.Row(y), 0, buffer.PaletteSpan, pixels.AsSpan(y * width, width));
		}

		return pixels;
	}

	/// <summary>
	/// A COLR version 1 table: base glyph 7 is PaintGlyph(glyph 1, PaintSolid(palette 0)), with or without the clip box
	/// (0, 0)-(500, 500). The paint of the base glyph is at offset 44.
	/// </summary>
	private static byte[] Colr(bool withClip)
	{
		var w = new List<byte>();
		void U8(int v) => w.Add((byte)v);
		void U16(int v) { w.Add((byte)(v >> 8)); w.Add((byte)v); }
		void U24(int v) { w.Add((byte)(v >> 16)); w.Add((byte)(v >> 8)); w.Add((byte)v); }
		void U32(long v) { U16((int)(v >> 16)); U16((int)(v & 0xFFFF)); }

		// Header (34 bytes): version 1, no version 0 records, BaseGlyphList at 34, ClipList at 56.
		U16(1); U16(0); U32(0); U32(0); U16(0);
		U32(34); U32(0); U32(withClip ? 56 : 0); U32(0); U32(0);

		// BaseGlyphList: one record, glyph 7, its paint 10 bytes after the list.
		U32(1); U16(7); U32(10);

		// 44: PaintGlyph (format 10): its paint 6 bytes after, glyph 1. 50: PaintSolid (format 2): palette 0, alpha 1.
		U8(10); U24(6); U16(1);
		U8(2); U16(0); U16(0x4000);
		U8(0);

		// 56: ClipList: format 1, one clip (glyphs 7-7, its box 12 bytes after the list). 68: ClipBox format 1.
		U8(1); U32(1); U16(7); U16(7); U24(12);
		U8(1); U16(0); U16(0); U16(500); U16(500);
		return w.ToArray();
	}

	private static byte[] Cpal(params uint[] colors)
	{
		var w = new List<byte>();
		void U16(int v) { w.Add((byte)(v >> 8)); w.Add((byte)v); }
		U16(0); U16(colors.Length); U16(1); U16(colors.Length); U16(0); U16(14); U16(0);
		foreach (uint c in colors)
		{
			w.Add((byte)c);
			w.Add((byte)(c >> 8));
			w.Add((byte)(c >> 16));
			w.Add((byte)(c >> 24));
		}

		return w.ToArray();
	}
}
