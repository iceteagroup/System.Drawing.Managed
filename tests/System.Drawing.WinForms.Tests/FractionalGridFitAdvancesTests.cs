// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Concurrency;
using System.Drawing.Imaging;
using System.Drawing.Text;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// The opt-in switch System.Drawing.Managed.FractionalGridFitAdvances: grid-fitting hints keep fractional advances.
/// </summary>
public class FractionalGridFitAdvancesTests
{
	private const string Text = "iiiiiiiiiimmmmWAVE";

	private static readonly string Family = RegisterFamily();

	[Theory]
	[InlineData(TextRenderingHint.AntiAliasGridFit)]
	[InlineData(TextRenderingHint.SystemDefault)]
	[InlineData(TextRenderingHint.SingleBitPerPixelGridFit)]
	[InlineData(TextRenderingHint.ClearTypeGridFit)]
	public void OffSnapsLetterPositionsOnSpacesThemLikeAntiAlias(TextRenderingHint hint)
	{
		float[] off = Positions(hint, fractional: false);
		float[] on = Positions(hint, fractional: true);
		float[] antialias = Positions(TextRenderingHint.AntiAlias, fractional: false);

		// Off (GDI+ behaviour): every letter on a whole pixel.
		Assert.All(off, x => Assert.Equal(MathF.Round(x), x));

		// On: the positions of AntiAlias text, fractional, the same step between equal letters.
		Assert.Equal(antialias, on);
		Assert.Contains(on, x => MathF.Abs(x - MathF.Round(x)) > 0.01F);
		float step = on[1] - on[0];
		for (int i = 1; i < 10; i++)
		{
			Assert.Equal(step, on[i] - on[i - 1], 3);
		}

		Assert.NotEqual(off, on);
	}

	[Fact]
	public void OnDrawStringMatchesMeasureString()
	{
		// The drawing differs from the default (positions) and from AntiAlias (the glyphs are still hinted); the measured
		// size is the AntiAlias one, which the fractional positions follow.
		using Font font = new(Family, 13, GraphicsUnit.Pixel);
		byte[] off = Draw(font, fractional: false);
		byte[] on = Draw(font, fractional: true);
		byte[] antialias = Draw(font, fractional: false, TextRenderingHint.AntiAlias);
		Assert.NotEqual(off, on);
		Assert.NotEqual(antialias, on);

		bool saved = TextLayoutBridge.FractionalGridFitAdvances;
		try
		{
			TextLayoutBridge.FractionalGridFitAdvances = true;
			using Bitmap bitmap = new(1, 1);
			using Graphics g = Graphics.FromImage(bitmap);
			g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
			SizeF measured = g.MeasureString(Text, font);
			g.TextRenderingHint = TextRenderingHint.AntiAlias;
			Assert.Equal(g.MeasureString(Text, font), measured);
		}
		finally
		{
			TextLayoutBridge.FractionalGridFitAdvances = saved;
		}
	}

	[Fact]
	public void SwitchIsOffByDefault()
		=> Assert.False(AppContext.TryGetSwitch(TextLayoutBridge.FractionalGridFitAdvancesSwitch, out bool on) && on);

	private static string RegisterFamily()
	{
		string family = "SDM Fractional Test";
		FontRegistry.AddMemoryFont(TestFontFiles.LiberationSansAs(family));
		return family;
	}

	private static float[] Positions(TextRenderingHint hint, bool fractional)
	{
		bool saved = TextLayoutBridge.FractionalGridFitAdvances;
		try
		{
			TextLayoutBridge.FractionalGridFitAdvances = fractional;
			using Bitmap bitmap = new(400, 40);
			using Graphics g = Graphics.FromImage(bitmap);
			g.TextRenderingHint = hint;
			using Font font = new(Family, 13, GraphicsUnit.Pixel);
			using StringFormat format = new();
			CharacterRange[] ranges = new CharacterRange[Text.Length];
			for (int i = 0; i < Text.Length; i++)
			{
				ranges[i] = new CharacterRange(i, 1);
			}

			float[] result = new float[Text.Length];
			for (int start = 0; start < Text.Length; start += 32)
			{
				int count = Math.Min(32, Text.Length - start);
				format.SetMeasurableCharacterRanges(ranges.AsSpan(start, count).ToArray());
				Region[] regions = g.MeasureCharacterRanges(Text, font, new RectangleF(0.25F, 0, 400, 40), format);
				for (int i = 0; i < count; i++)
				{
					result[start + i] = regions[i].GetBounds(g).X;
					regions[i].Dispose();
				}
			}

			return result;
		}
		finally
		{
			TextLayoutBridge.FractionalGridFitAdvances = saved;
		}
	}

	private static byte[] Draw(Font font, bool fractional, TextRenderingHint hint = TextRenderingHint.AntiAliasGridFit)
	{
		bool saved = TextLayoutBridge.FractionalGridFitAdvances;
		try
		{
			TextLayoutBridge.FractionalGridFitAdvances = fractional;
			using Bitmap bitmap = new(300, 30, PixelFormat.Format32bppArgb);
			using (Graphics g = Graphics.FromImage(bitmap))
			{
				g.Clear(Color.White);
				g.TextRenderingHint = hint;
				g.DrawString(Text, font, Brushes.Black, 0.3F, 2);
			}

			return RoundedRectangleTests.Pixels(bitmap).SelectMany(BitConverter.GetBytes).ToArray();
		}
		finally
		{
			TextLayoutBridge.FractionalGridFitAdvances = saved;
		}
	}
}
