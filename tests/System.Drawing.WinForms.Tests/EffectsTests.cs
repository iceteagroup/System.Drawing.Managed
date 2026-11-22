// Copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Effects;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// The effects of System.Drawing.Imaging.Effects (.NET 9 and later): parameters as System.Drawing.Common keeps and
/// validates them, and the direction each effect changes pixels in (SDM computes them itself; GDI+ parity unverified).
/// </summary>
public class EffectsTests
{
	private static readonly Color Mid = Color.FromArgb(255, 100, 150, 200);

	[Fact]
	public void ParametersRoundTrip()
	{
		using BlurEffect blur = new(10, true);
		Assert.Equal(10F, blur.Radius);
		Assert.True(blur.ExpandEdge);
		using SharpenEffect sharpen = new(5, 50);
		Assert.Equal((5F, 50F), (sharpen.Radius, sharpen.Amount));
		using TintEffect tint = new(300, -40);
		Assert.Equal((300, -40), (tint.Hue, tint.Amount));
		using TintEffect white = new(Color.White, 50);
		Assert.Equal(0, white.Amount);
		using LevelsEffect levels = new(90, 10, 5);
		Assert.Equal((90, 10, 5), (levels.Highlight, levels.Midtone, levels.Shadow));
		using ColorBalanceEffect balance = new(10, -20, 30);
		Assert.Equal((10, -20, 30), (balance.CyanRed, balance.MagentaGreen, balance.YellowBlue));
		using BrightnessContrastEffect bc = new(-50, 20);
		Assert.Equal((-50, 20), (bc.BrightnessLevel, bc.ContrastLevel));
		ColorMatrix matrix = new();
		using ColorMatrixEffect cm = new(matrix);
		Assert.Same(matrix, cm.Matrix);
		using ExposureCurveEffect exposure = new(CurveChannel.Red, 30);
		Assert.Equal((CurveChannel.Red, 30), (exposure.Channel, exposure.Exposure));
		using DensityCurveEffect density = new(CurveChannel.All, -30);
		Assert.Equal(-30, density.Density);
		using ContrastCurveEffect contrast = new(CurveChannel.All, 20);
		Assert.Equal(20, contrast.Contrast);
		using HighlightCurveEffect highlight = new(CurveChannel.All, 20);
		Assert.Equal(20, highlight.Highlight);
		using ShadowCurveEffect shadow = new(CurveChannel.All, 20);
		Assert.Equal(20, shadow.Shadow);
		using MidtoneCurveEffect midtone = new(CurveChannel.All, 20);
		Assert.Equal(20, midtone.Midtone);
		using WhiteSaturationCurveEffect whiteSaturation = new(CurveChannel.All, 200);
		Assert.Equal(200, whiteSaturation.WhiteSaturation);
		using BlackSaturationCurveEffect blackSaturation = new(CurveChannel.All, 50);
		Assert.Equal(50, blackSaturation.BlackSaturation);

		byte[] table = new byte[256];
		table[1] = 7;
		using ColorLookupTableEffect lut = new(table, new byte[10], new byte[256], new byte[256]);
		Assert.Equal(7, lut.RedLookupTable.Span[1]);
		Assert.Equal(256, lut.GreenLookupTable.Length);
	}

	[Fact]
	public void ParametersOutOfRangeAreRejected()
	{
		Assert.Throws<ArgumentException>(() => new BlurEffect(-1, false));
		Assert.Throws<ArgumentException>(() => new BlurEffect(257, false));
		Assert.Throws<ArgumentException>(() => new SharpenEffect(5, 101));
		Assert.Throws<ArgumentOutOfRangeException>(() => new TintEffect(361, 10));
		Assert.Throws<ArgumentException>(() => new TintEffect(10, 101));
		Assert.Throws<ArgumentException>(() => new LevelsEffect(101, 0, 0));
		Assert.Throws<ArgumentException>(() => new LevelsEffect(100, -101, 0));
		Assert.Throws<ArgumentException>(() => new ColorBalanceEffect(0, 101, 0));
		Assert.Throws<ArgumentException>(() => new BrightnessContrastEffect(256, 0));
		Assert.Throws<ArgumentException>(() => new ExposureCurveEffect(CurveChannel.All, 257));
		Assert.Throws<ArgumentException>(() => new WhiteSaturationCurveEffect(CurveChannel.All, 0));
		Assert.Throws<ArgumentException>(() => new BlackSaturationCurveEffect(CurveChannel.All, 255));
		Assert.Throws<ArgumentException>(() => new ContrastCurveEffect((CurveChannel)7, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => new ColorLookupTableEffect(new byte[257], new byte[1], new byte[1], new byte[1]));
		Assert.Throws<ArgumentNullException>(() => new ColorMatrixEffect(null!));
		using Bitmap bitmap = new(2, 2);
		Assert.Throws<ArgumentNullException>(() => bitmap.ApplyEffect(null!));
	}

	[Fact]
	public void InvertInvertsAndGrayScaleEqualizesTheChannels()
	{
		Color inverted = Apply(new InvertEffect(), Mid);
		Assert.Equal((155, 105, 55, 255), (inverted.R, inverted.G, inverted.B, inverted.A));

		Color gray = Apply(new GrayScaleEffect(), Mid);
		Assert.Equal(gray.R, gray.G);
		Assert.Equal(gray.G, gray.B);

		Color sepia = Apply(new SepiaEffect(), Mid);
		Assert.True(sepia.R > sepia.G && sepia.G > sepia.B);

		Color vivid = Apply(new VividEffect(), Mid);
		Assert.True(vivid.B > Mid.B && vivid.R < Mid.R);
	}

	[Fact]
	public void ColorEffectsMoveTheChannelsTheDocumentedWay()
	{
		Assert.True(Apply(new BrightnessContrastEffect(100, 0), Mid).G > Mid.G);
		Assert.True(Apply(new BrightnessContrastEffect(-100, 0), Mid).G < Mid.G);
		Color contrast = Apply(new BrightnessContrastEffect(0, 50), Mid);
		Assert.True(contrast.R < Mid.R && contrast.B > Mid.B);

		Color balance = Apply(new ColorBalanceEffect(50, 0, -50), Mid);
		Assert.True(balance.R > Mid.R && balance.G == Mid.G && balance.B < Mid.B);

		Color tint = Apply(new TintEffect(0, 100), Mid);
		Assert.True(tint.R > tint.G && tint.R > tint.B);

		Assert.True(Apply(new LevelsEffect(100, 50, 0), Mid).G > Mid.G);
		Assert.Equal(0, Apply(new LevelsEffect(100, 0, 50), Color.FromArgb(255, 100, 100, 100)).R);

		Assert.True(Apply(new ExposureCurveEffect(CurveChannel.All, 64), Mid).R > Mid.R);
		Assert.True(Apply(new DensityCurveEffect(CurveChannel.All, 64), Mid).R > Mid.R);
		Assert.True(Apply(new MidtoneCurveEffect(CurveChannel.All, -50), Mid).G < Mid.G);
		Assert.True(Apply(new HighlightCurveEffect(CurveChannel.All, 50), Mid).B > Mid.B);
		Assert.Equal(Mid.R, Apply(new HighlightCurveEffect(CurveChannel.All, 50), Mid).R);
		Assert.True(Apply(new ShadowCurveEffect(CurveChannel.All, 50), Mid).R > Mid.R);
		Assert.Equal(255, Apply(new WhiteSaturationCurveEffect(CurveChannel.All, 200), Mid).B);
		Assert.Equal(0, Apply(new BlackSaturationCurveEffect(CurveChannel.All, 120), Mid).R);

		// One channel only.
		Color red = Apply(new ContrastCurveEffect(CurveChannel.Red, 80), Mid);
		Assert.True(red.R < Mid.R);
		Assert.Equal((Mid.G, Mid.B), (red.G, red.B));

		byte[] invert = new byte[256];
		for (int i = 0; i < 256; i++)
		{
			invert[i] = (byte)(255 - i);
		}

		byte[] identity = new byte[256];
		for (int i = 0; i < 256; i++)
		{
			identity[i] = (byte)i;
		}

		Color lut = Apply(new ColorLookupTableEffect(invert, identity, identity, identity), Mid);
		Assert.Equal((155, Mid.G, Mid.B, 255), (lut.R, lut.G, lut.B, lut.A));
	}

	[Fact]
	public void BlurSmoothsAndSharpenStrengthensAnEdge()
	{
		using Bitmap bitmap = Edge();
		bitmap.ApplyEffect(new BlurEffect(9, false));
		int left = bitmap.GetPixel(9, 5).R, right = bitmap.GetPixel(10, 5).R;
		Assert.InRange(left, 1, 254);
		Assert.InRange(right, 1, 254);
		Assert.Equal(255, bitmap.GetPixel(10, 5).A);

		using Bitmap sharp = Edge();
		using (Graphics g = Graphics.FromImage(sharp))
		{
			g.FillRectangle(new SolidBrush(Color.FromArgb(255, 100, 100, 100)), 0, 0, 10, 10);
			g.FillRectangle(new SolidBrush(Color.FromArgb(255, 150, 150, 150)), 10, 0, 10, 10);
		}

		sharp.ApplyEffect(new SharpenEffect(6, 100));
		Assert.True(sharp.GetPixel(9, 5).R < 100);
		Assert.True(sharp.GetPixel(10, 5).R > 150);
	}

	[Fact]
	public void TheAreaLimitsTheEffect()
	{
		using Bitmap bitmap = new(4, 1, PixelFormat.Format32bppArgb);
		for (int x = 0; x < 4; x++)
		{
			bitmap.SetPixel(x, 0, Mid);
		}

		bitmap.ApplyEffect(new InvertEffect(), new Rectangle(2, 0, 10, 1));
		Assert.Equal(Mid.ToArgb(), bitmap.GetPixel(1, 0).ToArgb());
		Assert.Equal(155, bitmap.GetPixel(2, 0).R);
		Assert.Equal(155, bitmap.GetPixel(3, 0).R);
	}

	[Fact]
	public void DrawImageWithAnEffect()
	{
		using Bitmap source = new(4, 4, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(source))
		{
			g.Clear(Mid);
		}

		using Bitmap target = new(10, 10, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(target))
		{
			g.DrawImage(source, new InvertEffect());
			using Matrix move = new();
			move.Translate(5, 5);
			g.DrawImage(source, new GrayScaleEffect(), new RectangleF(0, 0, 4, 4), move, GraphicsUnit.Pixel, null);
		}

		Assert.Equal(155, target.GetPixel(1, 1).R);
		Color gray = target.GetPixel(6, 6);
		Assert.Equal(gray.R, gray.B);
		Assert.Equal(0, target.GetPixel(4, 8).A);

		// The source is not changed.
		Assert.Equal(Mid.ToArgb(), source.GetPixel(0, 0).ToArgb());
	}

	private static Color Apply(Effect effect, Color color)
	{
		using (effect)
		{
			using Bitmap bitmap = new(1, 1, PixelFormat.Format32bppArgb);
			bitmap.SetPixel(0, 0, color);
			bitmap.ApplyEffect(effect);
			return bitmap.GetPixel(0, 0);
		}
	}

	private static Bitmap Edge()
	{
		Bitmap bitmap = new(20, 10, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.Black);
		g.FillRectangle(Brushes.White, 10, 0, 10, 10);
		return bitmap;
	}
}
#endif
