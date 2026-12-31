// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Paint;
using System.Numerics;
using Xunit;
using static System.Drawing.Engine.Tests.Paint.PaintTestHelpers;

namespace System.Drawing.Engine.Tests.Paint;

public class PathGradientPaintTests
{
	private const uint Center = 0xFF000000;
	private const uint S0 = 0xFFFF0000;
	private const uint S1 = 0xFF00FF00;
	private const uint S2 = 0xFF0000FF;
	private const uint S3 = 0xFFFFFFFF;

	private static PathGradientDescription Square(bool perVertex = true)
	{
		PathGradientDescription d = new([new PointF(0, 0), new PointF(100, 0), new PointF(100, 100), new PointF(0, 100)])
		{
			CenterColor = Center,
		};
		d.SurroundColors = perVertex ? [S0, S1, S2, S3] : [S1];
		return d;
	}

	// Weighted straight mix of colours, premultiplied.
	private static uint Mix(params (uint Color, double Weight)[] parts)
	{
		double Ch(int shift) => parts.Sum(p => ((p.Color >> shift) & 0xFF) * p.Weight);
		return Expected(Ch(24), Ch(16), Ch(8), Ch(0));
	}

	[Fact]
	public void DefaultsMatchGdiPlus()
	{
		PathGradientDescription d = new([new PointF(0, 0), new PointF(90, 0), new PointF(0, 90)]);
		Assert.Equal(new PointF(30, 30), d.CenterPoint);
		Assert.Equal(PaintWrapMode.Clamp, d.WrapMode);
		Assert.Equal([0xFFFFFFFFu], d.SurroundColors);
		Assert.Equal(new RectangleF(0, 0, 90, 90), d.Rectangle);
		Assert.Equal(0xFF000000u, d.CenterColor);
		Assert.False(d.CreatePaint(Matrix3x2.Identity, 0).IsOpaque);
	}

	[Fact]
	public void CornersCentreAndEdgesGetTheirColours()
	{
		IPaintSource paint = Square().CreatePaint(Matrix3x2.Identity, 0);
		Near(Center, Pixel(paint, 50, 50));
		Near(S0, Pixel(paint, 0, 0));
		Near(S1, Pixel(paint, 100, 0));
		Near(S2, Pixel(paint, 100, 100));
		Near(S3, Pixel(paint, 0, 100));
		Near(Mix((S0, 0.5), (S1, 0.5)), Pixel(paint, 50, 0));
		Near(Mix((S1, 0.25), (S2, 0.75)), Pixel(paint, 100, 75));
		Near(Mix((S3, 0.5), (S0, 0.5)), Pixel(paint, 0, 50));
	}

	[Theory]
	[InlineData(50, 25)]
	[InlineData(30, 20)]
	[InlineData(80, 10)]
	[InlineData(90, 60)]
	[InlineData(51, 99)]
	[InlineData(3, 40)]
	public void InteriorIsBarycentricInTheFanTriangle(int x, int y)
	{
		IPaintSource paint = Square().CreatePaint(Matrix3x2.Identity, 0);
		(PointF a, PointF b, uint ca, uint cb) = (x - 50, y - 50) switch
		{
			var (dx, dy) when dy <= 0 && Math.Abs(dx) <= -dy => (new PointF(0, 0), new PointF(100, 0), S0, S1),
			var (dx, dy) when dx >= 0 && Math.Abs(dy) <= dx => (new PointF(100, 0), new PointF(100, 100), S1, S2),
			var (dx, dy) when dy >= 0 && Math.Abs(dx) <= dy => (new PointF(100, 100), new PointF(0, 100), S2, S3),
			_ => (new PointF(0, 100), new PointF(0, 0), S3, S0),
		};

		// Barycentric weights of (x, y) in (C, a, b).
		double cx = 50, cy = 50;
		double det = ((a.X - cx) * (b.Y - cy)) - ((a.Y - cy) * (b.X - cx));
		double wa = (((x - cx) * (b.Y - cy)) - ((y - cy) * (b.X - cx))) / det;
		double wb = (((a.X - cx) * (y - cy)) - ((a.Y - cy) * (x - cx))) / det;
		Near(Mix((Center, 1 - wa - wb), (ca, wa), (cb, wb)), Pixel(paint, x, y));
	}

	[Fact]
	public void OutsideTheBoundaryIsTransparentWithClamp()
	{
		IPaintSource paint = Square().CreatePaint(Matrix3x2.Identity, 0);
		Assert.Equal(0u, Pixel(paint, 101, 50));
		Assert.Equal(0u, Pixel(paint, -1, -1));
		Assert.Equal(0u, Pixel(paint, 50, 150));
		Assert.All(Span(paint, -300, 50, 200), c => Assert.Equal(0u, c));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public void TilingRepeatsOrMirrorsTheBoundsRectangle(int wrap)
	{
		PathGradientDescription d = new([new PointF(0, 0), new PointF(100, 0), new PointF(100, 50), new PointF(0, 50)])
		{
			CenterColor = Center,
			CenterPoint = new PointF(30, 20),
			SurroundColors = [S0, S1, S2, S3],
			WrapMode = (PaintWrapMode)wrap,
		};
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0.5f);
		bool flipX = wrap is 1 or 3, flipY = wrap is 2 or 3;
		foreach ((int x, int y) in new[] { (110, 7), (250, 30), (-20, 12), (37, 60), (37, -40), (-130, -77), (333, 140) })
		{
			int tx = (int)Math.Floor(x / 100.0), ty = (int)Math.Floor(y / 50.0);
			int lx = x - (tx * 100), ly = y - (ty * 50);
			if (flipX && (tx & 1) != 0)
			{
				lx = 99 - lx;
			}

			if (flipY && (ty & 1) != 0)
			{
				ly = 49 - ly;
			}

			Near(Pixel(paint, lx, ly), Pixel(paint, x, y));
		}
	}

	[Fact]
	public void BlendRunsFromBoundaryToCentre()
	{
		foreach (bool perVertex in new[] { false, true })
		{
			PathGradientDescription d = Square(perVertex);
			d.Blend = new GradientBlend([0f, 1f, 0.5f], [0f, 0.5f, 1f]);
			IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0);
			uint boundary = perVertex ? Mix((S0, 0.5), (S1, 0.5)) : S1;
			uint edge = perVertex ? 0 : S1;

			// Along x = 50 above the centre: s = (50 - y) / 50, position 1 - s.
			Near(boundary, Pixel(paint, 50, 0));
			// y = 49: s = 0.02, position 0.98, factor 0.52.
			Near(perVertex ? Mix((S0, 0.24), (S1, 0.24), (Center, 0.52)) : Mix((S1, 0.48), (Center, 0.52)), Pixel(paint, 50, 49));
			// y = 37: s = 0.26, position 0.74, factor 1 - 0.5 * 0.24 / 0.5 = 0.76.
			Near(perVertex ? Mix((S0, 0.12), (S1, 0.12), (Center, 0.76)) : Mix((S1, 0.24), (Center, 0.76)), Pixel(paint, 50, 37));
			Near(perVertex ? Mix((S0, 0), (S1, 0), (Center, 1)) : Center, Pixel(paint, 50, 25));
		}
	}

	[Fact]
	public void InterpolationColorsGoFromBoundaryToCentre()
	{
		PathGradientDescription d = Square();
		d.InterpolationColors = new GradientColorBlend([0xFFFF0000, 0xFF00FF00, 0xFF0000FF], [0f, 0.4f, 1f]);
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0);
		Near(0xFFFF0000, Pixel(paint, 50, 0));
		Near(0xFFFF0000, Pixel(paint, 100, 30));
		Near(0xFF00FF00, Pixel(paint, 50, 20));
		Near(0xFF0000FF, Pixel(paint, 50, 50));
		Near(0xFF00FF00, Pixel(paint, 80, 50));
		Near(Mix((0xFF00FF00, 0.5), (0xFF0000FF, 0.5)), Pixel(paint, 65, 50));
	}

	[Fact]
	public void UniformFocusScalesFillTheInnerPolygonWithTheCentreColour()
	{
		PathGradientDescription d = Square(perVertex: false);
		d.FocusScales = new PointF(0.5f, 0.5f);
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0);
		Near(Center, Pixel(paint, 50, 40));
		Near(Center, Pixel(paint, 70, 70));
		Near(Center, Pixel(paint, 75, 50));
		Near(S1, Pixel(paint, 100, 50));

		// Pixel centres at y = 87.5 and 12.5: s = 0.75, level (0.75 - 0.5) / 0.5 = 0.5.
		IPaintSource half = d.CreatePaint(Matrix3x2.Identity, 0.5f);
		Near(Mix((S1, 0.5), (Center, 0.5)), Pixel(half, 50, 87));
		Near(Mix((S1, 0.5), (Center, 0.5)), Pixel(half, 50, 12));
		Near(Mix((S1, 0.5), (Center, 0.5)), Pixel(half, 12, 50));
	}

	[Fact]
	public void NonUniformFocusScalesScaleEachAxis()
	{
		PathGradientDescription d = Square(perVertex: false);
		d.FocusScales = new PointF(0.5f, 0f);
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0);

		// Right triangle: the inner right edge is at x = 50 + 50 * kx with kx = 0.5 + L * 0.5.
		Near(Center, Pixel(paint, 70, 50));
		Near(S1, Pixel(paint, 100, 50));
		Near(Mix((S1, 0.5), (Center, 0.5)), Pixel(d.CreatePaint(Matrix3x2.Identity, 0.5f), 87, 50));

		// Bottom triangle: fy = 0, the level is linear in y.
		Near(Mix((S1, 0.5), (Center, 0.5)), Pixel(paint, 50, 75));
		Near(Mix((S1, 0.2), (Center, 0.8)), Pixel(paint, 50, 60));
	}

	[Fact]
	public void GammaCorrectionMixesInLinearLight()
	{
		PathGradientDescription d = Square(perVertex: false);
		d.SurroundColors = [0xFFFFFFFF];
		d.GammaCorrection = true;
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0);
		double v = 255 * Math.Pow(0.5, 1 / 2.2);
		Near(Expected(255, v, v, v), Pixel(paint, 50, 25), 2);

		d.SurroundColors = [0xFFFFFFFF, 0xFF000000, 0xFF000000, 0xFF000000];
		paint = d.CreatePaint(Matrix3x2.Identity, 0);
		double w = 255 * Math.Pow(0.25, 1 / 2.2);
		Near(Expected(255, w, w, w), Pixel(paint, 50, 25), 2);
	}

	[Fact]
	public void BrushAndWorldTransformsApply()
	{
		PathGradientDescription d = Square();
		d.Transform = Matrix3x2.CreateScale(2) * Matrix3x2.CreateTranslation(10, 0);
		IPaintSource paint = d.CreatePaint(Matrix3x2.CreateTranslation(0, 5), 0);
		Near(Center, Pixel(paint, 110, 105));
		Near(S1, Pixel(paint, 210, 5));
		Near(Mix((S0, 0.5), (S1, 0.5)), Pixel(paint, 110, 5));

		d.Transform = Matrix3x2.CreateRotation(MathF.PI / 2, new Vector2(50, 50));
		paint = d.CreatePaint(Matrix3x2.Identity, 0);
		Near(S0, Pixel(paint, 100, 0));
		Near(S1, Pixel(paint, 100, 100));
	}

	[Fact]
	public void PixelOffsetMovesTheSamplePoint()
	{
		PathGradientDescription d = Square();
		Assert.Equal(Pixel(d.CreatePaint(Matrix3x2.CreateTranslation(0.5f, 0.5f), 0.5f), 50, 37), Pixel(d.CreatePaint(Matrix3x2.Identity, 0), 50, 37));
		Assert.Equal(0u, Pixel(d.CreatePaint(Matrix3x2.Identity, 0.5f), 100, 50));
		Assert.NotEqual(0u, Pixel(d.CreatePaint(Matrix3x2.Identity, 0f), 100, 50));
	}

	[Fact]
	public void StarShapedConcaveBoundaryIsFilledExactly()
	{
		List<PointF> star = [];
		for (int i = 0; i < 10; i++)
		{
			double r = (i & 1) == 0 ? 100 : 40;
			double a = (i * Math.PI / 5) - (Math.PI / 2);
			star.Add(new PointF((float)(100 + (r * Math.Cos(a))), (float)(100 + (r * Math.Sin(a)))));
		}

		PathGradientDescription d = new([.. star]) { CenterPoint = new PointF(100, 100), CenterColor = Center, SurroundColors = [S3] };
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0);
		Near(Center, Pixel(paint, 100, 100));
		Assert.NotEqual(0u, Pixel(paint, 100, 5));
		Assert.Equal(0u, Pixel(paint, 160, 50));
		Near(Mix((S3, 0.5), (Center, 0.5)), Pixel(paint, 100, 50));
	}

	[Fact]
	public void OverlappingFanStillPaintsTheTrianglesDeterministically()
	{
		// Centre outside the triangle: the fan folds over itself.
		PathGradientDescription d = new([new PointF(0, 0), new PointF(100, 0), new PointF(50, 50)])
		{
			CenterPoint = new PointF(50, 100),
			CenterColor = Center,
			SurroundColors = [S1],
		};
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0);
		Near(Center, Pixel(paint, 50, 100));
		Near(S1, Pixel(paint, 50, 0));
		Assert.Equal(0u, Pixel(paint, 300, 300));
		Assert.Equal(Span(paint, 0, 30, 100), Span(paint, 0, 30, 100));
	}

	[Fact]
	public void InvalidInputsThrowLikeGdiPlus()
	{
		Assert.Throws<OutOfMemoryException>(() => new PathGradientDescription([new PointF(1, 1)]));
		Assert.Throws<OutOfMemoryException>(() => new PathGradientDescription([]));
		Assert.Throws<ArgumentException>(() => new PathGradientDescription([new PointF(0, 0), new PointF(float.NaN, 1)]));
		PathGradientDescription d = Square();
		Assert.Throws<ArgumentException>(() => d.SurroundColors = [1, 2, 3, 4, 5]);
		Assert.Throws<ArgumentException>(() => d.SurroundColors = []);
		Assert.Throws<ArgumentException>(() => d.CenterPoint = new PointF(float.NaN, 0));
		Assert.Throws<ArgumentException>(() => d.Transform = Matrix3x2.CreateScale(0));
		Assert.Throws<ArgumentException>(() => d.WrapMode = (PaintWrapMode)9);
	}

	[Fact]
	public void DegenerateBoundariesPaintNothing()
	{
		PathGradientDescription line = new([new PointF(0, 0), new PointF(100, 0)]) { SurroundColors = [S1] };
		Assert.All(Span(line.CreatePaint(Matrix3x2.Identity, 0), -10, 0, 120), c => Assert.True(c == 0 || c >> 24 == 0xFF));
		line.WrapMode = PaintWrapMode.Tile; // zero-height tile
		Assert.All(Span(line.CreatePaint(Matrix3x2.Identity, 0), -10, 1, 120), c => Assert.Equal(0u, c));

		PathGradientDescription d = Square();
		Assert.All(Span(d.CreatePaint(Matrix3x2.CreateScale(0), 0), 0, 0, 50), c => Assert.Equal(0u, c));
		Assert.All(Span(d.CreatePaint(new Matrix3x2(float.NaN, 0, 0, 1, 0, 0), 0), 0, 0, 50), c => Assert.Equal(0u, c));
	}

	private static PathGradientDescription Ellipse(int count, float cx, float cy, float rx, float ry) =>
		new([.. Enumerable.Range(0, count).Select(i => new PointF((float)(cx + (rx * Math.Cos(i * 2 * Math.PI / count))), (float)(cy + (ry * Math.Sin(i * 2 * Math.PI / count)))))])
		{
			CenterColor = 0xFFFFE082u,
			SurroundColors = [0xE01E3A88u],
			CenterPoint = new PointF(cx, cy),
		};

	// The colours of an ellipse are calculated from the distance to the centre, those of a tiled one from the triangles.
	[Theory]
	[InlineData(0f, 0f, 0f)]
	[InlineData(0.3f, -0.2f, 0f)]
	[InlineData(-0.6f, 0.5f, 0f)]
	[InlineData(0f, 0f, 0.4f)]
	[InlineData(0.2f, 0.4f, 0.7f)]
	public void EllipsesHaveTheColoursAndTheOutlineOfTheirTriangles(float offsetX, float offsetY, float focusScale)
	{
		PathGradientDescription d = Ellipse(400, 150.3f, 110.6f, 140, 100);
		d.CenterPoint = new PointF(150.3f + (140 * offsetX), 110.6f + (100 * offsetY));
		d.FocusScales = new PointF(focusScale, focusScale);
		foreach (bool interpolation in new[] { false, true })
		{
			d.InterpolationColors = interpolation ? new GradientColorBlend([0xFFFF0000, 0x8000FF00, 0xFF0000FF], [0f, 0.4f, 1f]) : null;
			d.WrapMode = PaintWrapMode.Clamp;
			IPaintSource ellipse = d.CreatePaint(Matrix3x2.Identity, 0.5f);
			d.WrapMode = PaintWrapMode.Tile;
			IPaintSource triangles = d.CreatePaint(Matrix3x2.Identity, 0.5f);
			for (int y = 11; y < 210; y++)
			{
				uint[] actual = Span(ellipse, 11, y, 279), expected = Span(triangles, 11, y, 279);
				for (int i = 0; i < actual.Length; i++)
				{
					Assert.Equal(expected[i] == 0, actual[i] == 0);

					// The next entry of the colour table, at most: 2 with the rounding of translucent colours.
					Near(expected[i], actual[i], 2);
				}
			}
		}
	}

	[Fact]
	public void PixelsOfAnEllipseDoNotDependOnTheSpan()
	{
		PathGradientDescription d = Ellipse(400, 150, 110, 140, 100);
		d.CenterPoint = new PointF(120, 130);
		IPaintSource paint = d.CreatePaint(Matrix3x2.CreateRotation(0.3f), 0.5f);
		uint[] span = Span(paint, -150, 140, 600);
		for (int i = 0; i < span.Length; i++)
		{
			Assert.Equal(Pixel(paint, -150 + i, 140), span[i]);
		}
	}

	// A single pixel searches all triangles, a span starts at the triangle of the pixel before.
	[Theory]
	[InlineData(0f)]
	[InlineData(0.4f)]
	public void SpansFindTheTrianglesOfSinglePixels(float rotation)
	{
		foreach (int count in new[] { 3, 5, 12, 100, 1257 })
		{
			PathGradientDescription d = Ellipse(count, 100, 100, 90, 70);
			d.SurroundColors = [.. Enumerable.Range(0, count).Select(i => 0xFF000000u | ((uint)i * 6_700_417))];
			d.FocusScales = new PointF(0, 0.001f);
			IPaintSource paint = d.CreatePaint(Matrix3x2.CreateRotation(rotation, new Vector2(100, 100)), 0.5f);
			for (int y = 0; y < 200; y += 3)
			{
				uint[] span = Span(paint, 0, y, 200);
				for (int x = 0; x < span.Length; x++)
				{
					Assert.Equal(Pixel(paint, x, y), span[x]);
				}
			}
		}
	}

	[Fact]
	public void SpansMatchSinglePixels()
	{
		PathGradientDescription d = Square();
		d.FocusScales = new PointF(0.2f, 0.6f);
		d.WrapMode = PaintWrapMode.TileFlipXY;
		IPaintSource paint = d.CreatePaint(Matrix3x2.CreateRotation(0.4f), 0.5f);
		uint[] span = Span(paint, -200, 40, 600);
		for (int i = 0; i < span.Length; i += 7)
		{
			Assert.Equal(Pixel(paint, -200 + i, 40), span[i]);
		}
	}

	// A large gradient around the centre has a table by angle, a tiled one asks the triangles.
	[Theory]
	[InlineData(0f, 0f, false)]
	[InlineData(0.4f, -0.3f, false)]
	[InlineData(0f, 0f, true)]
	[InlineData(-0.3f, 0.5f, true)]
	public void GradientsAroundTheCentreHaveTheColoursOfTheirTriangles(float offsetX, float offsetY, bool steps)
	{
		const int Count = 257;
		PathGradientDescription d = Ellipse(Count, 200.3f, 160.6f, 190, 150);
		d.CenterPoint = new PointF(200.3f + (190 * offsetX), 160.6f + (150 * offsetY));
		uint[] around = new uint[Count];
		for (int i = 0; i < Count; i++)
		{
			// Without steps the colours go up and down again; with them there are steps at two places and at the start, and
			// one vertex has a colour of its own.
			uint c = (uint)(i < 128 ? i : 256 - i);
			around[i] = !steps ? 0xFF000000u | (c << 17) | (200 - c) : i == 77 ? 0xFFFFFFFFu : i < 60 ? 0xFF102030u : i < 190 ? 0x80C04000u + (uint)i : 0xFF00FF00u;
		}

		d.SurroundColors = around;
		d.Blend = new GradientBlend([0f, 0f], [0f, 1f]);
		foreach (float scale in new[] { 1f, 1.7f })
		{
			Matrix3x2 world = Matrix3x2.CreateScale(scale);
			d.WrapMode = PaintWrapMode.Clamp;
			IPaintSource table = d.CreatePaint(world, 0.5f);
			d.WrapMode = PaintWrapMode.Tile;
			IPaintSource triangles = d.CreatePaint(world, 0.5f);
			Assert.Equal(!steps, ((PathGradientPaint)table).TryBlend(100, 100, new uint[10]));
			int left = (int)(11 * scale) + 1, width = (int)(378 * scale);
			for (int y = (int)(11 * scale) + 1; y < 309 * scale; y += 2)
			{
				uint[] actual = Span(table, left, y, width), expected = Span(triangles, left, y, width);
				for (int i = 0; i < actual.Length; i++)
				{
					Assert.Equal(expected[i] == 0, actual[i] == 0);
					Near(expected[i], actual[i], 1);
				}
			}
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void BlendingAnEllipseGivesThePixelsOfItsColours(bool translucent)
	{
		PathGradientDescription d = Ellipse(400, 150, 110, 140, 100);
		d.InterpolationColors = new GradientColorBlend([0xFFFF0000, translucent ? 0x8000FF00 : 0xFF00FF00, 0xFF0000FF], [0f, 0.4f, 1f]);
		var paint = (PathGradientPaint)d.CreatePaint(Matrix3x2.Identity, 0.5f);
		for (int y = 0; y < 220; y += 3)
		{
			uint[] pixels = [.. Enumerable.Range(0, 290).Select(i => 0x80402010u + (uint)(i & 15))], expected = [.. pixels];
			Engine.Raster.PixelMath.Over(expected, Span(paint, 5, y, 290));
			Assert.Equal(!translucent, paint.TryBlend(5, y, pixels));
			if (!translucent)
			{
				Assert.Equal(expected, pixels);
			}
		}
	}
}
