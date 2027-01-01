// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Gpu.Tests;

/// <summary>A glow that is the same as in the picture before needs no passes of its own.</summary>
public class RepeatedBlurTests : GpuTest
{
	[Fact]
	public void TheSameGlowIsNotBlurredAgain()
	{
		int before = 0;
		List<int> passes = [];
		for (int frame = 0; frame < 8; frame++)
		{
			// The same twice, then at another place, with another blur, another shape, two of them, and one again.
			int kind = Math.Max(0, frame - 2);
			AssertSame(12, () =>
			{
				before = GpuDevice.SoftenedForTests;
				Bitmap bitmap = new(320, 300, PixelFormat.Format32bppPArgb);
				using Graphics g = Graphics.FromImage(bitmap);
				g.SmoothingMode = SmoothingMode.AntiAlias;
				g.FillRectangle(Brushes.DarkSlateBlue, 0, 0, 200 + frame, 300);
				g.BlurRadius = kind == 2 ? 7 : 5;
				Star(g, kind == 1 ? 30 : 0, kind == 3 ? 40 : 0);
				if (kind == 4)
				{
					Star(g, 90, 20);
				}

				return bitmap;
			});
			passes.Add(GpuDevice.SoftenedForTests - before);
		}

		// Another place on whole pixels has the same blur.
		Assert.Equal([1, 0, 0, 0, 1, 1, 1, 1], passes);
	}

	private static void Star(Graphics g, int x, int higher)
	{
		using SolidBrush brush = new(Color.FromArgb(200, 250, 180, 40));
		g.FillPolygon(brush, new PointF[] { new(x + 120, 60 - (higher / 2)), new(x + 150, 220), new(x + 50, 110), new(x + 190, 120), new(x + 70, 215) }, FillMode.Winding);
	}
}
