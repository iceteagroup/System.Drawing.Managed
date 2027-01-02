// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Svg.Tests.Api;

/// <summary><see cref="ImageEffects.DrawSurface"/>, and the light and dark of glass.</summary>
public class SurfaceTests
{
	private static Bitmap Draw(SurfaceStyle style, float radius = 20)
	{
		Bitmap b = new(200, 120, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(b);
		g.Clear(Color.White);
		ImageEffects.DrawSurface(g, new RectangleF(40, 30, 120, 60), radius, style);
		return b;
	}

	[Fact]
	public void BrushedMetalHasAGrainAndItsColour()
	{
		using Bitmap b = Draw(new MetalStyle { Color = Color.FromArgb(217, 178, 90) });
		Color[] column = [.. Enumerable.Range(40, 40).Select(y => b.GetPixel(60, y))];
		Assert.InRange(column.Average(c => c.R), 190, 245);
		Assert.InRange(column.Average(c => c.B), 65, 125);
		Assert.True(column.Zip(column.Skip(1), (p, q) => Math.Abs(p.G - q.G)).Count(d => d > 2) > 8, "no scratches");
	}

	[Fact]
	public void PolishedMetalIsSmoothWithAHorizon()
	{
		using Bitmap b = Draw(new MetalStyle { Polished = true });
		Assert.Equal(b.GetPixel(70, 45).ToArgb(), b.GetPixel(130, 45).ToArgb());
		Assert.True(b.GetPixel(100, 57).G > b.GetPixel(100, 63).G + 15, "no horizon");
	}

	[Fact]
	public void CornersShadowAndMargin()
	{
		MetalStyle style = new();
		using Bitmap b = Draw(style), flat = Draw(new MetalStyle { ShadowColor = Color.Transparent });
		Assert.Equal(Color.White.ToArgb(), flat.GetPixel(41, 31).ToArgb());
		Assert.Equal(Color.White.ToArgb(), flat.GetPixel(100, 94).ToArgb());
		Assert.True(b.GetPixel(100, 94).G < 245, "no shadow");
		for (int x = 0; x < b.Width; x++)
		{
			Assert.True(x >= 40 - style.Margin && x < 160 + style.Margin || b.GetPixel(x, 60).ToArgb() == Color.White.ToArgb());
		}
	}

	[Fact]
	public void AlphaOfTheColourIsNotUsed()
	{
		using Bitmap a = Draw(new MetalStyle { Color = Color.FromArgb(10, 120, 60, 30) }), b = Draw(new MetalStyle { Color = Color.FromArgb(120, 60, 30) });
		Assert.Equal(b.GetPixel(100, 60).ToArgb(), a.GetPixel(100, 60).ToArgb());
	}

	[Fact]
	public void TextOnIt()
	{
		Assert.False(new MetalStyle().IsDark);
		Assert.False(new MetalStyle { Color = Color.Gold }.IsDark);
		Assert.True(new MetalStyle { Color = Color.FromArgb(74, 79, 88) }.IsDark);
	}

	[Fact]
	public void SmallPlatesAndWrongArguments()
	{
		using Bitmap b = new(20, 20);
		using Graphics g = Graphics.FromImage(b);
		ImageEffects.DrawMetal(g, RectangleF.Empty, 4, new MetalStyle());
		Assert.Equal(0, b.GetPixel(0, 0).A);
		ImageEffects.DrawMetal(g, new RectangleF(5, 5, 1, 1), 0, new MetalStyle());
		ImageEffects.DrawMetal(g, new RectangleF(5, 5, 2, 8), 50, new MetalStyle { Polished = true });
		Assert.Throws<ArgumentNullException>(() => ImageEffects.DrawMetal(null!, new RectangleF(0, 0, 9, 9), 4, new MetalStyle()));
		Assert.Throws<ArgumentNullException>(() => ImageEffects.DrawSurface(g, new RectangleF(0, 0, 9, 9), 4, null!));
		Assert.Throws<ArgumentOutOfRangeException>(() => ImageEffects.DrawMetal(g, new RectangleF(0, 0, 9, 9), -1, new MetalStyle()));
		Assert.Throws<ArgumentOutOfRangeException>(() => new MetalStyle { Highlight = -1 });
	}

	[Fact]
	public void GlassTurnsDarkWithoutFlicker()
	{
		Assert.True(GlassStyle.IsDarkOver(0.3f, false));
		Assert.False(GlassStyle.IsDarkOver(0.42f, false));
		Assert.True(GlassStyle.IsDarkOver(0.42f, true));
		Assert.False(GlassStyle.IsDarkOver(0.55f, true));

		// A strong tint of its own counts more than the picture.
		Assert.True(GlassStyle.IsDarkOver(1f, false, Color.FromArgb(230, Color.Navy)));
		Assert.False(GlassStyle.IsDarkOver(0f, true, Color.FromArgb(230, Color.White)));
	}

	[Fact]
	public void TintsMix()
	{
		Color light = GlassStyle.FrostedLight.Tint, dark = GlassStyle.FrostedDark.Tint;
		Assert.Equal(light, GlassStyle.MixTint(light, dark, -1));
		Assert.Equal(dark, GlassStyle.MixTint(light, dark, 2));
		Assert.Equal(Color.FromArgb(141, 143, 144, 150), GlassStyle.MixTint(light, dark, 0.5f));
	}

	public static TheoryData<SurfaceStyle> All =>
	[
		new MetalStyle(), new MetalStyle { Polished = true }, new WoodStyle(), new CarbonFiberStyle(), new LeatherStyle(), new LeatherStyle { Stitched = true },
		new PaperStyle(), new StoneStyle(), new StoneStyle { Pattern = StonePattern.Slate }, new StoneStyle { Pattern = StonePattern.Concrete },
		new PlasticStyle(), new PlasticStyle { Matte = true }, new SoftStyle(), new SoftStyle { Pressed = true }, new HolographicStyle(),
	];

	[Theory]
	[MemberData(nameof(All))]
	public void EveryMaterialCoversItsPlateAndStaysInItsMargin(SurfaceStyle style)
	{
		foreach (Color color in new[] { Color.Empty, Color.FromArgb(30, 60, 50), Color.FromArgb(240, 200, 180) })
		{
			style.Color = color;
			using Bitmap b = new(200, 120, PixelFormat.Format32bppPArgb);
			using (Graphics g = Graphics.FromImage(b))
			{
				ImageEffects.DrawSurface(g, new RectangleF(40, 30, 120, 60), 12, style);
			}

			double brightness = 0;
			for (int y = 0; y < b.Height; y++)
			{
				for (int x = 0; x < b.Width; x++)
				{
					Color c = b.GetPixel(x, y);
					bool inside = x is >= 54 and < 146 && y is >= 32 and < 88;
					brightness += inside ? ((0.2126 * c.R) + (0.7152 * c.G) + (0.0722 * c.B)) / (92 * 56 * 255) : 0;
					Assert.True(!inside || c.A == 255, $"({x}, {y}) is not covered");
					Assert.True(c.A == 0 || (x >= 39 - style.Margin && x <= 160 + style.Margin && y >= 29 - style.Margin && y <= 90 + style.Margin), $"({x}, {y}) is outside the margin");
				}
			}

			// Text in the colour IsDark asks for can be read.
			Assert.True(style.IsDark ? brightness < 0.5 : brightness > 0.55, $"{brightness} for {(style.IsDark ? "white" : "black")} text");
		}
	}

	[Fact]
	public void TheMethodOfAMaterialDrawsItsStyle()
	{
		RectangleF r = new(40, 30, 120, 60);
		Check(g => ImageEffects.DrawMetal(g, r, 20), new MetalStyle());
		Check(g => ImageEffects.DrawWood(g, r, 20), new WoodStyle());
		Check(g => ImageEffects.DrawCarbonFiber(g, r, 20), new CarbonFiberStyle());
		Check(g => ImageEffects.DrawLeather(g, r, 20), new LeatherStyle());
		Check(g => ImageEffects.DrawPaper(g, r, 20), new PaperStyle());
		Check(g => ImageEffects.DrawStone(g, r, 20), new StoneStyle());
		Check(g => ImageEffects.DrawPlastic(g, r, 20), new PlasticStyle());
		Check(g => ImageEffects.DrawSoft(g, r, 20), new SoftStyle());
		Check(g => ImageEffects.DrawHolographic(g, r, 20), new HolographicStyle());

		static void Check(Action<Graphics> draw, SurfaceStyle style)
		{
			using Bitmap expected = Draw(style), b = new(200, 120, PixelFormat.Format32bppPArgb);
			using (Graphics g = Graphics.FromImage(b))
			{
				g.Clear(Color.White);
				draw(g);
			}

			for (int x = 30; x < 170; x += 7)
			{
				Assert.Equal(expected.GetPixel(x, 61).ToArgb(), b.GetPixel(x, 61).ToArgb());
			}
		}
	}

	[Fact]
	public void SoftIsRaisedOrPressedIn()
	{
		using Bitmap raised = Draw(new SoftStyle { Color = Color.FromArgb(200, 205, 212) }), pressed = Draw(new SoftStyle { Color = Color.FromArgb(200, 205, 212), Pressed = true });
		Assert.True(raised.GetPixel(100, 94).G < 240, "no shadow below the raised one");
		Assert.Equal(Color.White.ToArgb(), pressed.GetPixel(100, 94).ToArgb());
		Assert.True(pressed.GetPixel(100, 32).G < pressed.GetPixel(100, 60).G - 5, "no shadow in the pressed one");
	}
}
