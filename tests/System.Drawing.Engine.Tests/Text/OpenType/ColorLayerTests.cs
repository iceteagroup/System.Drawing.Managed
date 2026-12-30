// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;
using System.Numerics;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.OpenType;

/// <summary>
/// Layered color glyphs (COLR version 0 with CPAL) and the color glyph API for hosts (<see cref="ColorGlyphRenderer"/>).
/// </summary>
public class ColorLayerTests
{
	private static readonly Lazy<OpenTypeFace> LayerFace = new(() => FontFile.Load(TestBitmapTables.ColorLayerFont("Layer Test")).GetFace(0));

	[Fact]
	public void ReadsTheLayersAndThePalette()
	{
		ColorLayerTable table = Assert.IsType<ColorLayerTable>(LayerFace.Value.ColorLayers);
		Assert.Equal(1, table.Count);
		Assert.True(table.TryGetLayers(1, out ReadOnlySpan<ColorLayer> layers));
		Assert.Equal(2, layers.Length);
		Assert.Equal(new ColorLayer(2, 0xFFFF0000, false), layers[0]);
		Assert.True(layers[1].IsForeground);
		Assert.Equal(3, layers[1].Glyph);
		Assert.False(table.TryGetLayers(4, out _));
		Assert.False(table.Contains(2));
	}

	[Fact]
	public void LeavesOutWhatIsMalformed()
	{
		// Truncated tables, no base records, layers out of range: no layers.
		Assert.Null(ColorLayerTable.Create(new byte[10], [], 10));
		Assert.Null(ColorLayerTable.Create(TestBitmapTables.Colr([]), [], 10));
		Assert.Null(ColorLayerTable.Create(TestBitmapTables.Colr([(1, [(20, 0xFFFF)])]), [], 10));

		// A palette index past the palette, and a transparent color: those layers are left out.
		byte[] colr = TestBitmapTables.Colr([(1, [(2, 5), (3, 0), (4, 0xFFFF)])]);
		ColorLayerTable table = Assert.IsType<ColorLayerTable>(ColorLayerTable.Create(colr, TestBitmapTables.Cpal([0x00FF0000]), 10));
		Assert.True(table.TryGetLayers(1, out ReadOnlySpan<ColorLayer> layers));
		Assert.Equal(4, Assert.Single(layers.ToArray()).Glyph);
	}

	[Fact]
	public void MaskedTextPlacesTheLayersWithTheirColors()
	{
		TextLayout layout = Layout("AB");
		var geometry = new TextGeometry();
		geometry.BuildMaskedFill(layout, Matrix3x2.Identity, null, GlyphMaskMode.ExactArea);

		// 'A': two layer masks (red, then the brush); 'B': an ordinary mask. No contours.
		Assert.Equal(3, geometry.Placements.Count);
		Assert.Equal(0xFFFF0000u, geometry.Placements[0].LayerColor);
		Assert.Equal(0u, geometry.Placements[1].LayerColor);
		Assert.Equal(0u, geometry.Placements[2].LayerColor);
		Assert.True(geometry.Placements[0].Mask.OutlineBounds.Right <= geometry.Placements[1].Mask.OutlineBounds.Left + 1);
		Assert.Empty(geometry.ColorLayers);
	}

	[Fact]
	public void OutlinedTextFillsTheLayerContours()
	{
		TextLayout layout = Layout("AB");
		var geometry = new TextGeometry();
		geometry.BuildFill(layout, 1F, null);
		Assert.Equal(2, geometry.ColorLayers.Count);
		Assert.Equal(0xFFFF0000u, geometry.ColorLayers[0].Color);
		Assert.Equal(0u, geometry.ColorLayers[1].Color);

		// The layers, not the base glyph, are filled: the glyph contours are those of 'B' alone.
		Assert.Equal(1, geometry.Glyphs.FigureCount);
		RectangleF left = TextGeometry.GetBounds(geometry.ColorLayers[0].Figures);
		RectangleF right = TextGeometry.GetBounds(geometry.ColorLayers[1].Figures);
		Assert.Equal(left.Right, right.Left, 2);

		// A clip that cuts the glyph: the layer contours are clipped like the glyphs.
		geometry.BuildMaskedFill(layout, Matrix3x2.Identity, new RectangleF(0, 0, 20, 100), GlyphMaskMode.ExactArea);
		Assert.Equal(2, geometry.ColorLayers.Count);
		Assert.True(TextGeometry.GetBounds(geometry.ColorLayers[1].Figures).Right <= 20.01F);
	}

	[Fact]
	public void HostsAskAndDrawColorGlyphs()
	{
		var face = new LayoutFace(LayerFace.Value, false, false);
		Assert.True(face.IsColorGlyph(1));
		Assert.False(face.IsColorGlyph(4));

		var target = new PixelBuffer(60, 50, PixelLayout.Format32bppPArgb);
		var compositor = new Compositor(target);
		Assert.True(ColorGlyphRenderer.Draw(compositor, face, 1, 40F, new PointF(5, 40), 0xFF0000FF));
		Assert.False(ColorGlyphRenderer.Draw(compositor, face, 4, 40F, new PointF(5, 40), 0xFF0000FF));

		// One em is 40 px: the left layer spans x 5 + 4 to 5 + 20 (red), the right one 25 to 41 (the blue foreground),
		// from the baseline (y 40) up 28 px.
		Assert.Equal(0xFFFF0000u, Pixel(target, 14, 30));
		Assert.Equal(0xFF0000FFu, Pixel(target, 34, 30));
		Assert.Equal(0u, Pixel(target, 50, 30));
		Assert.Equal(0u, Pixel(target, 14, 45));
	}

	[Fact]
	public void HostsDrawColorBitmaps()
	{
		OpenTypeFace bitmapFace = FontFile.Load(TestBitmapTables.ColorBitmapFont("Bitmap Host Test", 8, 0, 255, 0)).GetFace(0);
		var face = new LayoutFace(bitmapFace, false, false);
		Assert.True(face.IsColorGlyph(1));
		Assert.False(face.IsColorGlyph(2));
		var target = new PixelBuffer(40, 40, PixelLayout.Format32bppPArgb);
		Assert.True(ColorGlyphRenderer.Draw(new Compositor(target), face, 1, 16F, new PointF(10, 30), 0xFF000000));

		// The 8 px green square scaled to 16 px, standing on the baseline.
		Assert.Equal(0xFF00FF00u, Pixel(target, 18, 22));
		Assert.Equal(0u, Pixel(target, 18, 34));
	}

	[SkippableFact]
	public void NotoColorEmojiIsAColorFont()
	{
		OpenTypeFace? noto = TestFonts.Load("NotoColorEmoji.ttf");
		if (noto is null)
		{
			throw new SkipException("Noto Color Emoji is not installed.");
		}

		var face = new LayoutFace(noto, false, false);
		int glyph = noto.GetGlyphIndex(0x1F600);
		Assert.NotEqual(0, glyph);
		Assert.True(face.IsColorGlyph(glyph));
		var target = new PixelBuffer(80, 80, PixelLayout.Format32bppPArgb);
		Assert.True(ColorGlyphRenderer.Draw(new Compositor(target), face, glyph, 64F, new PointF(4, 64), 0xFF000000));

		// The grinning face: yellow pixels.
		int yellow = 0;
		for (int y = 0; y < 80; y++)
		{
			for (int x = 0; x < 80; x++)
			{
				uint p = Pixel(target, x, y);
				yellow += (p >> 24) == 0xFF && ((p >> 16) & 0xFF) > 200 && ((p >> 8) & 0xFF) > 150 && (p & 0xFF) < 100 ? 1 : 0;
			}
		}

		Assert.True(yellow > 500, $"{yellow} yellow pixels");
	}

	private static TextLayout Layout(string text)
	{
		var layout = new TextLayout();
		layout.Run(text, new LayoutFont(new LayoutFace(LayerFace.Value, false, false), 40, false, false, null), new RectangleF(0, 0, 0, 0), TextLayoutFormat.Default);
		return layout;
	}

	private static uint Pixel(PixelBuffer buffer, int x, int y)
	{
		ReadOnlySpan<byte> row = buffer.Row(y);
		return (uint)(row[(4 * x) + 3] << 24 | row[(4 * x) + 2] << 16 | row[(4 * x) + 1] << 8 | row[4 * x]);
	}
}
