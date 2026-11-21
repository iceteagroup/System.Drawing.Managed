// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Concurrency;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// The per-<see cref="Graphics"/> property <see cref="Graphics.FractionalGridFitAdvances"/>: seamless zooming of text
/// drawn with the grid-fitting hints on one surface, while the process-wide switch stays off.
/// </summary>
public class GraphicsFractionalGridFitTests
{
	private const string Text = "The quick brown fox jumps over the lazy dog";

	private static readonly string Family = RegisterFamily();

	[Fact]
	public void DefaultFollowsTheSwitchAndThePropertyOverridesIt()
	{
		bool saved = TextLayoutBridge.FractionalGridFitAdvances;
		try
		{
			using Bitmap bitmap = new(1, 1);
			using Graphics g = Graphics.FromImage(bitmap);
			TextLayoutBridge.FractionalGridFitAdvances = false;
			Assert.False(g.FractionalGridFitAdvances);
			TextLayoutBridge.FractionalGridFitAdvances = true;
			Assert.True(g.FractionalGridFitAdvances);

			g.FractionalGridFitAdvances = false;
			Assert.False(g.FractionalGridFitAdvances);
			TextLayoutBridge.FractionalGridFitAdvances = false;
			g.FractionalGridFitAdvances = true;
			Assert.True(g.FractionalGridFitAdvances);
		}
		finally
		{
			TextLayoutBridge.FractionalGridFitAdvances = saved;
		}
	}

	[Fact]
	public void PropertyDrawsLikeTheSwitch()
	{
		bool saved = TextLayoutBridge.FractionalGridFitAdvances;
		try
		{
			TextLayoutBridge.FractionalGridFitAdvances = true;
			byte[] viaSwitch = Draw(1.37F, null);
			TextLayoutBridge.FractionalGridFitAdvances = false;
			byte[] viaProperty = Draw(1.37F, true);
			byte[] off = Draw(1.37F, null);
			Assert.Equal(viaSwitch, viaProperty);
			Assert.NotEqual(off, viaProperty);
		}
		finally
		{
			TextLayoutBridge.FractionalGridFitAdvances = saved;
		}
	}

	[Fact]
	public void TextScalesLinearlyWhenZoomingWithTheProperty()
	{
		// The ink width of a line, divided by the zoom, over zooms 0.5 to 3: with the property it varies only by the
		// rounding of the ink to pixels; without it (GDI+ behaviour) the whole-pixel glyph positions make it jump.
		float onSpread = Spread(true);
		float offSpread = Spread(false);
		Assert.True(onSpread < 0.02F, $"spread with the property {onSpread:P2}");
		Assert.True(offSpread > onSpread * 2, $"spread without {offSpread:P2}, with {onSpread:P2}");
	}

	[Fact]
	public void SaveRestoreAndContainersKeepTheValue()
	{
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		bool initial = g.FractionalGridFitAdvances;

		GraphicsState state = g.Save();
		g.FractionalGridFitAdvances = !initial;
		g.Restore(state);
		Assert.Equal(initial, g.FractionalGridFitAdvances);

		g.FractionalGridFitAdvances = true;
		GraphicsContainer container = g.BeginContainer();
		g.FractionalGridFitAdvances = false;
		Assert.False(g.FractionalGridFitAdvances);
		g.EndContainer(container);
		Assert.True(g.FractionalGridFitAdvances);
	}

	[Fact]
	public void MeasurementIsTheSameEitherWay()
	{
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
		using Font font = new(Family, 12);
		g.FractionalGridFitAdvances = false;
		SizeF off = g.MeasureString(Text, font, 200);
		g.FractionalGridFitAdvances = true;
		SizeF on = g.MeasureString(Text, font, 200);
		Assert.Equal(off.Height, on.Height);
	}

	private static float Spread(bool fractional)
	{
		var widths = new List<float>();
		for (float zoom = 0.5F; zoom <= 3.0001F; zoom += 0.1F)
		{
			int width = (int)(420 * zoom) + 8, height = (int)(30 * zoom) + 8;
			using Bitmap bitmap = new(width, height, PixelFormat.Format32bppArgb);
			using (Graphics g = Graphics.FromImage(bitmap))
			{
				g.Clear(Color.White);
				g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
				g.FractionalGridFitAdvances = fractional;
				g.ScaleTransform(zoom, zoom);
				using Font font = new(Family, 12);
				g.DrawString(Text, font, Brushes.Black, 2, 2);
			}

			int min = int.MaxValue, max = -1;
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					if (bitmap.GetPixel(x, y).R < 128)
					{
						min = Math.Min(min, x);
						max = Math.Max(max, x);
					}
				}
			}

			widths.Add((max - min + 1) / zoom);
		}

		return (widths.Max() - widths.Min()) / widths.Average();
	}

	private static byte[] Draw(float zoom, bool? fractional)
	{
		using Bitmap bitmap = new(500, 50, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.White);
			g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
			if (fractional is bool value)
			{
				g.FractionalGridFitAdvances = value;
			}

			g.ScaleTransform(zoom, zoom);
			using Font font = new(Family, 11);
			g.DrawString(Text, font, Brushes.Black, 2, 2);
		}

		return RoundedRectangleTests.Pixels(bitmap).SelectMany(BitConverter.GetBytes).ToArray();
	}

	private static string RegisterFamily()
	{
		string family = "SDM Zoom Test";
		FontRegistry.AddMemoryFont(TestFontFiles.LiberationSansAs(family));
		return family;
	}
}
