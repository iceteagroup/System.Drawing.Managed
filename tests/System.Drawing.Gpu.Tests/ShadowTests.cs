// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Gpu.Tests;

/// <summary>Shadows, which the GPU draws as shapes with a blur, without a layer.</summary>
public class ShadowTests : GpuTest
{
	public static TheoryData<string, float> Cases
	{
		get
		{
			TheoryData<string, float> cases = new();
			foreach (string name in new[] { "ellipse", "turned ellipse", "star", "rectangle", "two", "clip", "scaled", "over the edge", "half a pixel" })
			{
				cases.Add(name, 3);
				cases.Add(name, 18);
			}

			return cases;
		}
	}

	[Theory]
	[MemberData(nameof(Cases))]
	public void HasThePixelsOfTheCpu(string name, float radius) => AssertSame(3, () =>
	{
		Bitmap bitmap = Picture(400, 340);
		using Graphics g = Graphics.FromImage(bitmap);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		using GraphicsPath path = new();
		switch (name)
		{
			case "star": path.AddPolygon(new PointF[] { new(200, 60), new(240, 250), new(90, 120), new(310, 130), new(140, 260) }); break;
			case "rectangle": path.AddRectangle(new RectangleF(90.5F, 80, 190, 140)); break;
			case "two": path.AddEllipse(60, 60, 120, 100); path.AddEllipse(150, 130, 140, 120); break;
			case "over the edge": path.AddEllipse(-70, 200, 300, 220); break;
			default: path.AddEllipse(80, 70, 210, 160); break;
		}

		switch (name)
		{
			case "turned ellipse": g.TranslateTransform(190, -60); g.RotateTransform(33); break;
			case "clip": g.SetClip(new Rectangle(120, 90, 100, 200)); break;
			case "scaled": g.ScaleTransform(1.3F, 0.8F); break;
			case "half a pixel": g.PixelOffsetMode = PixelOffsetMode.Half; break;
		}

		ImageEffects.DropShadow(g, path, Color.FromArgb(190, 60, 20, 90), radius, new PointF(6, 9));

		// What was set stays.
		Assert.Equal(0, g.BlurRadius);
		g.FillPath(Brushes.Gold, path);
		return bitmap;
	}, others: 900);
}
