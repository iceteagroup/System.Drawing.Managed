// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;
using System.Numerics;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Paint;

/// <summary>Micro benchmarks: an 800 x 600 fill through GetSpan, best of several runs (well under a second in all).</summary>
[Trait("Category", "Benchmark")]
public class PaintBenchmarks
{
	private const int Width = 800;
	private const int Height = 600;
	private readonly ITestOutputHelper output;

	public PaintBenchmarks(ITestOutputHelper output) => this.output = output;

	[Fact]
	public void FillRates()
	{
		LinearGradientDescription horizontal = LinearGradientDescription.FromRectangle(new RectangleF(0, 0, 800, 600), 0xFFFF0000, 0xFF0000FF, PaintLinearGradientMode.Horizontal);
		LinearGradientDescription angled = LinearGradientDescription.FromAngle(new RectangleF(0, 0, 133, 77), 0xFFFF0000, 0x800000FF, 30, true);
		angled.Blend = GradientBlend.SigmaBell(0.4f, 1);
		angled.WrapMode = PaintWrapMode.TileFlipXY;

		PointF[] square = [new(0, 0), new(800, 0), new(800, 600), new(0, 600)];
		PathGradientDescription pathUniform = new(square) { SurroundColors = [0xFF00FF00] };
		PathGradientDescription pathPerVertex = new(square) { SurroundColors = [0xFFFF0000, 0xFF00FF00, 0xFF0000FF, 0xFFFFFFFF] };
		PathGradientDescription pathFocus = new(square) { SurroundColors = [0xFFFF0000, 0xFF00FF00, 0xFF0000FF, 0xFFFFFFFF], FocusScales = new PointF(0.3f, 0.6f) };

		PixelBuffer image = new(64, 64, PixelLayout.Format32bppPArgb);
		new Random(1).NextBytes(image.Span);
		for (int i = 3; i < image.Span.Length; i += 4)
		{
			image.Data[i] = 255;
		}

		TextureDescription texture = new(image);
		TextureDescription rotated = new(image) { Transform = Matrix3x2.CreateRotation(0.5f) * Matrix3x2.CreateScale(1.5f) };

		this.Run("solid", new SolidPaint(0xFF336699));
		this.Run("hatch (DiagonalBrick)", new HatchPaint(PaintHatchStyle.DiagonalBrick, 0xFF000000, 0xFFFFFFFF));
		this.Run("linear horizontal", horizontal.CreatePaint(Matrix3x2.Identity, 0.5f));
		this.Run("linear 30deg sigma flipXY", angled.CreatePaint(Matrix3x2.CreateRotation(0.2f), 0.5f));
		this.Run("path uniform surround", pathUniform.CreatePaint(Matrix3x2.Identity, 0.5f));
		this.Run("path per-vertex colours", pathPerVertex.CreatePaint(Matrix3x2.Identity, 0.5f));
		this.Run("path per-vertex, non-uniform focus", pathFocus.CreatePaint(Matrix3x2.Identity, 0.5f));
		this.Run("texture tile copy", texture.CreatePaint(Matrix3x2.Identity, 0.5f));
		this.Run("texture rotated nearest", rotated.CreatePaint(Matrix3x2.Identity, 0.5f, PaintInterpolationMode.NearestNeighbor));
		this.Run("texture rotated bilinear", rotated.CreatePaint(Matrix3x2.Identity, 0.5f, PaintInterpolationMode.Bilinear));
	}

	private void Run(string name, IPaintSource paint)
	{
		uint[] row = new uint[Width];
		double best = double.MaxValue;
		Stopwatch total = Stopwatch.StartNew();
		for (int run = 0; run < 12 && (run < 3 || total.ElapsedMilliseconds < 80); run++)
		{
			long start = Stopwatch.GetTimestamp();
			for (int y = 0; y < Height; y++)
			{
				paint.GetSpan(0, y, row);
			}

			best = Math.Min(best, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
		}

		this.output.WriteLine($"{name,-38} {best,8:F3} ms per 800x600 ({best * 1e6 / (Width * Height),6:F2} ns/pixel)");
		Assert.True(best > 0);
	}
}
