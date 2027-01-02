// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Gpu.Tests;

/// <summary>Glass over a picture that the GPU has (<see cref="ImageEffects.DrawGlass"/>).</summary>
public class GlassTests : GpuTest
{
	[Theory]
	[InlineData(60, 50, 200, 54, 27, 1F)]
	[InlineData(20, 30, 220, 180, 20, 1F)]
	[InlineData(-15, -10, 120, 60, 12, 1F)]
	[InlineData(30, 20, 110, 30, 15, 2F)]
	[InlineData(40, 30, 130, 90, 0, 1.5F)]
	public void LooksAsOnTheCpu(int x, int y, int width, int height, float radius, float scale)
		=> AssertSame(6, () => Draw(g => ImageEffects.DrawGlass(g, new RectangleF(x, y, width, height), radius, GlassStyle.Light), scale), others: 120);

	/// <summary>The blurs differ by up to 4 levels, and twice the saturation makes that 8.</summary>
	[Fact]
	public void DarkThickGlassLooksAsOnTheCpu()
		=> AssertSame(9, () => Draw(g => ImageEffects.DrawGlass(g, new RectangleF(40, 40, 180, 90), 45, new GlassStyle { Tint = Color.FromArgb(90, 20, 30, 50), BlurRadius = 8, EdgeWidth = 30, Refraction = 60, Saturation = 2 }), 1F), others: 120);

	[Fact]
	public void ThePictureStaysOnTheGpu()
	{
		Start();
		GpuAcceleration.Mode = GpuMode.Full;
		using Bitmap bitmap = Draw(
			g =>
			{
				float? before = ImageEffects.MeasureBrightness(g, new RectangleF(0, 0, 100, 100));
				Assert.NotNull(before);
				ImageEffects.DrawGlass(g, new RectangleF(30, 30, 200, 60), 30, GlassStyle.Dark);
				ImageEffects.DrawGlass(g, new RectangleF(30, 110, 200, 60), 30, GlassStyle.Light);
			},
			1F);
		Assert.NotNull(bitmap.Raster.Remote);
		Assert.StartsWith("Ready", GpuAcceleration.Status, StringComparison.Ordinal);
	}

	[Fact]
	public void MeasuresTheSameBrightness()
	{
		float[] results = new float[2];
		Start();
		for (int i = 0; i < 2; i++)
		{
			GpuAcceleration.Mode = i == 0 ? GpuMode.Off : GpuMode.Full;
			using Bitmap bitmap = Draw(g => results[i] = ImageEffects.MeasureBrightness(g, new RectangleF(5, 5, 50, 60))!.Value, 1F);
			Assert.Equal(i == 1, bitmap.Raster.Remote is not null);
		}

		Assert.Equal(results[0], results[1], 0.005F);
	}

	private static Bitmap Draw(Action<Graphics> glass, float scale)
	{
		Bitmap bitmap = new(300, 260, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		using (LinearGradientBrush sky = new(new Point(0, 0), new Point(300, 260), Color.MidnightBlue, Color.LightSkyBlue))
		{
			g.FillRectangle(sky, 0, 0, 300, 260);
		}

		g.FillEllipse(Brushes.Coral, 40, 20, 90, 90);
		g.FillRectangle(Brushes.White, 150, 60, 80, 120);
		g.FillEllipse(Brushes.SeaGreen, 120, 130, 70, 90);

		// The antialiased edges of a picture differ by more than the glass.
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.ScaleTransform(scale, scale);
		glass(g);
		return bitmap;
	}
}
