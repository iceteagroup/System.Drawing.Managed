// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Gpu.Tests;

/// <summary>Large areas with a gradient around a point: with one change of colour the GPU calculates it without a table.</summary>
public class RadialSlopeTests : GpuTest
{
	public static TheoryData<string> Names => new() { "two", "even in the middle", "even at the edge", "translucent", "three", "a step", "same", "blend", "added", "elliptic", "a glow", "an added glow" };

	/// <summary>A background that covers everything, and a circle whose outside stays as it was: its edge, without coverage, may differ.</summary>
	[Theory]
	[MemberData(nameof(Names))]
	public void HasThePixelsOfTheCpu(string name)
	{
		foreach (float radius in new[] { 500F, 180F })
		{
			AssertSame(2, () =>
			{
				Bitmap bitmap = new(500, 400, PixelFormat.Format32bppPArgb);
				using Graphics g = Graphics.FromImage(bitmap);
				g.Clear(Color.FromArgb(200, 30, 60, 90));
				using GraphicsPath circle = new();
				float height = name is "elliptic" or "a glow" ? radius * 0.8F : radius;
				circle.AddEllipse(260.3F - radius, 190.7F - height, 2 * radius, 2 * height);
				using PathGradientBrush brush = new(circle) { CenterPoint = new PointF(260.3F, 190.7F), CenterColor = Color.Gold, SurroundColors = new[] { Color.Navy } };
				switch (name)
				{
					case "even in the middle": brush.InterpolationColors = Stops((0, Color.Navy), (0.6F, Color.Gold), (1, Color.Gold)); break;
					case "even at the edge": brush.InterpolationColors = Stops((0, Color.Navy), (0.3F, Color.Navy), (1, Color.Gold)); break;
					case "translucent": brush.InterpolationColors = Stops((0, Color.FromArgb(0, Color.Red)), (1, Color.FromArgb(220, Color.Lime))); break;
					case "three": brush.InterpolationColors = Stops((0, Color.Navy), (0.4F, Color.Red), (1, Color.Gold)); break;
					case "a step": brush.InterpolationColors = Stops((0, Color.Navy), (0.4F, Color.Navy), (0.4F, Color.Gold), (1, Color.Gold)); break;
					case "same": brush.InterpolationColors = Stops((0, Color.Navy), (1, Color.Navy)); break;
					case "blend": brush.Blend = new Blend(3) { Factors = new[] { 0, 0.2F, 1 }, Positions = new[] { 0, 0.7F, 1 } }; break;
					case "a glow":
						// Transparent in the outer part, which the GPU does not draw.
						brush.InterpolationColors = Stops((0, Color.FromArgb(0, Color.Red)), (0.45F, Color.FromArgb(0, Color.Red)), (0.7F, Color.FromArgb(90, Color.Lime)), (1, Color.FromArgb(220, Color.Gold)));
						brush.TranslateTransform(-260.3F, -190.7F, MatrixOrder.Append);
						brush.RotateTransform(25, MatrixOrder.Append);
						brush.TranslateTransform(260.3F, 190.7F, MatrixOrder.Append);
						break;
					case "an added glow":
						brush.InterpolationColors = Stops((0, Color.FromArgb(0, 0, 0, 0)), (0.5F, Color.FromArgb(0, 0, 0, 0)), (1, Color.FromArgb(160, Color.Gold)));
						g.AdditiveBlending = true;
						break;
					case "added": g.AdditiveBlending = true; break;
				}

				g.FillRectangle(brush, 0, 0, 500, 400);
				return bitmap;
			}, others: radius < 200 ? 30 : 0);
		}
	}

	private static ColorBlend Stops(params (float At, Color Color)[] stops)
		=> new() { Positions = Array.ConvertAll(stops, static s => s.At), Colors = Array.ConvertAll(stops, static s => s.Color) };
}
