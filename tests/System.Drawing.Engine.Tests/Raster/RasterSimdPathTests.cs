// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using System.Drawing.Engine.Tests.Pixels;
using System.Numerics;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Engine.Tests.Raster;

/// <summary>
/// The vectorized rasterizer and blending kernels: the box-filter sweep against the event-list rasterizer it replaced
/// (<see cref="EventListRasterizer"/>), the band rasterizer of antialiased hairlines against the sweep, and every
/// kernel on every path (native, 128-bit, scalar).
/// </summary>
[Collection(SimdPathCollection.Name)]
public class RasterSimdPathTests
{
	private static readonly int[] Lengths = { 1, 2, 3, 4, 5, 7, 8, 9, 12, 15, 16, 17, 31, 33, 64, 65, 100 };

	[Fact]
	public void SweepGivesTheCoverageOfTheEventList()
	{
		var random = new Random(41);
		for (int i = 0; i < 400; i++)
		{
			Polylines figures = RandomFigures(random, 1 + random.Next(4), 3 + random.Next(20), 60, 40);
			FillRule rule = random.Next(2) == 0 ? FillRule.NonZero : FillRule.EvenOdd;
			float center = random.Next(2) * 0.5f;
			Rectangle bounds = random.Next(3) == 0 ? new Rectangle(random.Next(-3, 20), random.Next(-3, 15), random.Next(1, 50), random.Next(1, 35)) : new Rectangle(-2, -2, 64, 44);
			byte[] expected = Reference(figures, rule, bounds, center);
			SimdPaths.AssertSame(() => Sweep(figures, rule, bounds, center, eventSegments: false), $"figures {i}");
			Assert.Equal(expected, Sweep(figures, rule, bounds, center, eventSegments: false));
		}
	}

	[Fact]
	public void EventSegmentsAreTheRunsAndSpansOfTheEventList()
	{
		var random = new Random(42);
		for (int i = 0; i < 300; i++)
		{
			Polylines figures = RandomFigures(random, 1 + random.Next(3), 3 + random.Next(12), 50, 30);
			FillRule rule = random.Next(2) == 0 ? FillRule.NonZero : FillRule.EvenOdd;
			float center = random.Next(2) * 0.5f;
			var bounds = new Rectangle(-1, -1, 52, 32);
			var expected = new CallSink { Calls = new List<string>() };
			new EventListRasterizer().Rasterize(figures, rule, bounds, center, ref expected);
			var actual = new CallSink { Calls = new List<string>() };
			new SupersampleRasterizer { EventSegments = true }.Rasterize(figures, rule, bounds, center, ref actual);
			Assert.Equal(expected.Calls, actual.Calls);
		}
	}

	[Fact]
	public void SweepHandlesLargeAndDegenerateFigures()
	{
		var random = new Random(43);
		foreach (float scale in new[] { 1e-3f, 1f, 1e3f, 1e5f })
		{
			Polylines figures = RandomFigures(random, 3, 30, 40 * scale, 30 * scale);
			figures.BeginFigure();
			figures.Add(new PointF(5, 5));
			figures.Add(new PointF(5, 5));
			figures.Add(new PointF(30, 5));
			figures.EndFigure(true);
			var bounds = new Rectangle(0, 0, 41, 31);
			Assert.Equal(Reference(figures, FillRule.NonZero, bounds, 0.5f), Sweep(figures, FillRule.NonZero, bounds, 0.5f, eventSegments: false));
		}
	}

	[Fact]
	public void BandsGiveTheCoverageOfTheSweep()
	{
		var random = new Random(44);
		for (int i = 0; i < 300; i++)
		{
			// Polylines with long and short segments, repeated points and closed figures.
			var lines = new Polylines();
			int figures = 1 + random.Next(4);
			for (int f = 0; f < figures; f++)
			{
				lines.BeginFigure();
				int n = 1 + random.Next(12);
				float x = (float)(random.NextDouble() * 60), y = (float)(random.NextDouble() * 40);
				for (int k = 0; k < n; k++)
				{
					lines.Add(new PointF(x, y));
					double step = random.Next(4) switch { 0 => 0, 1 => 1e-4, 2 => 0.7, _ => 12 };
					x += (float)((random.NextDouble() - 0.5) * step);
					y += (float)((random.NextDouble() - 0.5) * step);
				}

				lines.EndFigure(random.Next(3) == 0);
			}

			var bands = new Polylines();
			HairlineRasterizer.ToBands(lines, bands, 0.5);
			float center = random.Next(2) * 0.5f;
			Rectangle bounds = random.Next(3) == 0 ? new Rectangle(random.Next(0, 20), random.Next(0, 15), random.Next(1, 50), random.Next(1, 35)) : new Rectangle(-2, -2, 64, 44);
			byte[] expected = Sweep(bands, FillRule.NonZero, bounds, center, eventSegments: false);
			SimdPaths.AssertSame(() => Bands(bands, bounds, center), $"bands {i}");
			Assert.Equal(expected, Bands(bands, bounds, center));
		}
	}

	[Fact]
	public void BandsInStripesAndWithMixedOrientationsGiveTheCoverageOfTheSweep()
	{
		// A canvas wider than one stripe of the band rasterizer, and quadrilaterals of both orientations (the stripes
		// holding the reversed one fall back to the sweep).
		var random = new Random(45);
		var lines = new Polylines();
		for (int f = 0; f < 40; f++)
		{
			lines.BeginFigure();
			lines.Add(new PointF((float)(random.NextDouble() * 2400), (float)(random.NextDouble() * 900)));
			lines.Add(new PointF((float)(random.NextDouble() * 2400), (float)(random.NextDouble() * 900)));
			lines.EndFigure(false);
		}

		var bands = new Polylines();
		HairlineRasterizer.ToBands(lines, bands, 0.5);
		var bounds = new Rectangle(0, 0, 2400, 900);
		Assert.Equal(Sweep(bands, FillRule.NonZero, bounds, 0.5f, eventSegments: false), Bands(bands, bounds, 0.5f));

		// Two squares of opposite orientations: one of them is the other way round from the bands.
		foreach (PointF[] square in new[]
		{
			new[] { new PointF(100.3f, 100.6f), new PointF(140.3f, 100.6f), new PointF(140.3f, 130.6f), new PointF(100.3f, 130.6f) },
			new[] { new PointF(120.3f, 700.6f), new PointF(120.3f, 730.6f), new PointF(160.3f, 730.6f), new PointF(160.3f, 700.6f) },
		})
		{
			bands.BeginFigure();
			foreach (PointF p in square)
			{
				bands.Add(p);
			}

			bands.EndFigure(true);
		}

		Assert.Equal(Sweep(bands, FillRule.NonZero, bounds, 0.5f, eventSegments: false), Bands(bands, bounds, 0.5f));
	}

	[Fact]
	public void CoverageBlendingIsTheSameOnEveryPath()
	{
		var random = new Random(46);
		foreach (int n in Lengths)
		{
			uint[] destination = Enumerable.Range(0, n).Select(_ => PixelMath.Premultiply((uint)random.NextInt64(0, 1L << 32))).ToArray();
			uint[] source = Enumerable.Range(0, n).Select(_ => PixelMath.Premultiply((uint)random.NextInt64(0, 1L << 32))).ToArray();
			byte[] coverage = Enumerable.Range(0, n).Select(_ => random.Next(4) switch { 0 => (byte)0, 1 => (byte)255, _ => (byte)random.Next(256) }).ToArray();
			if (n >= 8)
			{
				coverage.AsSpan(0, 4).Clear();
			}

			foreach (bool copy in new[] { false, true })
			{
				foreach (bool paint in new[] { false, true })
				{
					uint solid = PixelMath.Premultiply(0x80C04020u);
					uint[] expected = (uint[])destination.Clone();
					for (int i = 0; i < n; i++)
					{
						uint c = coverage[i];
						uint s = paint ? source[i] : solid;
						if (c != 0)
						{
							expected[i] = copy ? (c == 255 ? s : PixelMath.Lerp(expected[i], s, c)) : PixelMath.Over(expected[i], PixelMath.Scale(s, c));
						}
					}

					SimdPaths.AssertSame(
						() =>
						{
							uint[] d = (uint[])destination.Clone();
							PixelMath.BlendCoverage(d, paint ? source : default, solid, coverage, copy);
							Assert.Equal(expected, d);
							return d;
						},
						$"blend coverage {n} copy {copy} paint {paint}");
				}
			}
		}
	}

	[Fact]
	public void SourceOverSpansAreTheSameOnEveryPath()
	{
		// The span form of source over (layers composited with DrawImage), 512-bit lanes included.
		var random = new Random(47);
		foreach (int n in Lengths.Concat(new[] { 129, 1000 }))
		{
			uint[] destination = Enumerable.Range(0, n).Select(_ => PixelMath.Premultiply((uint)random.NextInt64(0, 1L << 32))).ToArray();
			uint[] source = Enumerable.Range(0, n).Select(i => (i % 7) switch
			{
				0 => 0u,
				1 => (uint)random.NextInt64(0, 1L << 32) | 0xFF000000u,
				_ => PixelMath.Premultiply((uint)random.NextInt64(0, 1L << 32)),
			}).ToArray();
			uint[] expected = destination.Select((d, i) => PixelMath.Over(d, source[i])).ToArray();
			SimdPaths.AssertSame(
				() =>
				{
					uint[] d = (uint[])destination.Clone();
					PixelMath.Over(d, source);
					Assert.Equal(expected, d);
					return d;
				},
				$"over {n}");
		}
	}

	[Fact]
	public void OpacityMasksAreTheSameOnEveryPath()
	{
		var random = new Random(53);
		foreach (int n in Lengths.Concat(new[] { 129, 1000 }))
		{
			uint[] pixels = Enumerable.Range(0, n).Select(_ => PixelMath.Premultiply((uint)random.NextInt64(0, 1L << 32))).ToArray();
			uint[] mask = Enumerable.Range(0, n).Select(i => (i % 5) switch
			{
				0 => 0u,
				1 => 0xFF000000u,
				_ => (uint)random.NextInt64(0, 1L << 32),
			}).ToArray();
			uint[] expected = pixels.Select((p, i) => PixelMath.Scale(p, mask[i] >> 24)).ToArray();
			SimdPaths.AssertSame(
				() =>
				{
					uint[] d = (uint[])pixels.Clone();
					PixelMath.MultiplyByAlpha(d, mask);
					Assert.Equal(expected, d);
					return d;
				},
				$"mask {n}");
		}
	}

	[Fact]
	public void BilinearBlendIsTheSameOnEveryPath()
	{
		var random = new Random(47);
		foreach (int n in Lengths)
		{
			uint[] Texels() => Enumerable.Range(0, n).Select(_ => (uint)random.NextInt64(0, 1L << 32)).ToArray();
			uint[] c00 = Texels(), c10 = Texels(), c01 = Texels(), c11 = Texels();
			ulong[] fx = Enumerable.Range(0, n).Select(_ => (ulong)random.Next(257) * 0x0001000100010001UL).ToArray();
			ulong[] fy = Enumerable.Range(0, n).Select(_ => (ulong)random.Next(257) * 0x0001000100010001UL).ToArray();
			SimdPaths.AssertSame(
				() =>
				{
					uint[] d = new uint[n];
					ImageSampler.BilinearBlend(c00, c10, c01, c11, fx, fy, d);
					return d;
				},
				$"bilinear blend {n}");
		}
	}

	[Fact]
	public void RotatedBilinearDrawsAreTheSameOnEveryPath()
	{
		// The in-place opaque sources (24 and 32 bpp RGB) and a premultiplied one, every wrap mode, a rotation and a
		// skew, and a transform that sends coordinates far outside.
		var random = new Random(48);
		foreach (PixelLayout layout in new[] { PixelLayout.Format24bppRgb, PixelLayout.Format32bppRgb, PixelLayout.Format32bppPArgb })
		{
			var texture = new PixelBuffer(37, 29, layout);
			for (int y = 0; y < texture.Height; y++)
			{
				random.NextBytes(texture.Row(y));
			}

			Matrix3x2[] transforms =
			{
				Matrix3x2.CreateRotation(0.7f, new Vector2(18, 14)) * Matrix3x2.CreateScale(0.9f),
				new Matrix3x2(1, 0.18f, 0.36f, 1, -3, -2),
				new Matrix3x2(3e8f, 1e8f, -2e8f, 3e8f, 0, 0),
			};
			foreach (Matrix3x2 deviceToSource in transforms)
			{
				foreach (WrapModeKind wrap in Enum.GetValues<WrapModeKind>())
				{
					SimdPaths.AssertSame(
						() =>
						{
							using var sampler = new ImageSampler(texture, new RectangleF(0, 0, 37, 29), deviceToSource, InterpolationKind.Bilinear, wrap: wrap, borderColor: 0x80402010u);
							uint[] result = new uint[90 * 40];
							for (int y = 0; y < 40; y++)
							{
								sampler.GetSpan(-5, y - 5, result.AsSpan(y * 90, 90));
							}

							return result;
						},
						$"bilinear {layout} {wrap} {deviceToSource}");
				}
			}
		}
	}

	[Fact]
	public void PathGradientsAreTheSameOnEveryPath()
	{
		PointF[] hexagon = Enumerable.Range(0, 6).Select(i => new PointF(40 + (35 * MathF.Cos(i * MathF.PI / 3)), 30 + (28 * MathF.Sin(i * MathF.PI / 3)))).ToArray();
		var descriptions = new List<PathGradientDescription>
		{
			new(hexagon) { CenterColor = 0xFFFFFFFFu, SurroundColors = [0xFFE53935u, 0xFFFDD835u, 0xFF43A047u, 0xFF00ACC1u, 0xFF1E88E5u, 0x808E24AAu] },
			new(hexagon) { CenterColor = 0x40102030u, SurroundColors = [0xFF00FF00u], FocusScales = new PointF(0.4f, 0.4f) },
			new(hexagon) { CenterColor = 0xFF000000u, SurroundColors = [0x20FF0000u, 0xFF00FF00u], FocusScales = new PointF(1, 1) },
		};
		descriptions[1].Blend = new GradientBlend([0, 0.3f, 1], [0, 0.8f, 1]);

		// Fans of many triangles (the triangle of a pixel is looked up several triangles at a time): counts that
		// leave 0 to 3 triangles after the vector steps, and a repeated point (a triangle without area).
		foreach (int count in new[] { 7, 36, 37, 38, 39 })
		{
			PointF[] ring = Enumerable.Range(0, count).Select(i => new PointF(40 + (36 * MathF.Cos(i * 2 * MathF.PI / count)), 30 + (29 * MathF.Sin(i * 2 * MathF.PI / count)))).ToArray();
			ring[count / 2] = ring[(count / 2) - 1];
			descriptions.Add(new(ring) { CenterColor = 0xFFFFFFFFu, SurroundColors = [0xFF1E88E5u], CenterPoint = new PointF(52, 24) });
			descriptions.Add(new(ring) { CenterColor = 0xC0FFE082u, SurroundColors = Enumerable.Range(0, count).Select(i => 0xFF000000u | (uint)(i * 6_700_417)).ToArray() });
		}

		// Ellipses, calculated without the triangles: with the centre point in the middle and elsewhere.
		PointF[] ellipse = Enumerable.Range(0, 200).Select(i => new PointF(40 + (36 * MathF.Cos(i * MathF.PI / 100)), 30 + (29 * MathF.Sin(i * MathF.PI / 100)))).ToArray();
		descriptions.Add(new(ellipse) { CenterColor = 0xFFFFFFFFu, SurroundColors = [0xFF1E88E5u] });
		descriptions.Add(new(ellipse) { CenterColor = 0xC0FFE082u, SurroundColors = [0xFF1E88E5u], CenterPoint = new PointF(58, 20), FocusScales = new PointF(0.2f, 0.2f) });

		// A large one with colours around the centre point only: calculated from the angle.
		PointF[] large = Enumerable.Range(0, 256).Select(i => new PointF(40 + (200 * MathF.Cos(i * MathF.PI / 128)), 30 + (150 * MathF.Sin(i * MathF.PI / 128)))).ToArray();
		uint[] around = Enumerable.Range(0, 256).Select(i => 0xC0204060u + (uint)(i < 128 ? i : 255 - i)).ToArray();
		descriptions.Add(new(large) { SurroundColors = around, CenterPoint = new PointF(35, 25), Blend = new GradientBlend([0f, 0f], [0f, 1f]) });

		// A large one with the centre point in the middle: whole blocks of pixels are inside.
		descriptions.Add(new(large) { CenterColor = 0xFFFFFFFFu, SurroundColors = [0xFF1E88E5u] });
		foreach (PathGradientDescription description in descriptions)
		{
			SimdPaths.AssertSame(
				() =>
				{
					IPaintSource paint = description.CreatePaint(Matrix3x2.CreateRotation(0.1f), 0.5f);
					uint[] result = new uint[90 * 70];
					for (int y = 0; y < 70; y++)
					{
						paint.GetSpan(-5, y - 5, result.AsSpan(y * 90, 90));
					}

					return result;
				},
				$"path gradient {description.CenterColor:X8}");
		}
	}

	[Fact]
	public void SolidFillsBlendTheCoverageOfTheRasterizer()
	{
		// Fills and hairline bands of a solid colour over premultiplied pixels go from the sample counts to the pixels
		// in one step (SolidRow): the same as blending the coverage, for every colour and inside a rectangular clip.
		var random = new Random(48);
		const int Width = 131, Height = 60;
		for (int i = 0; i < 200; i++)
		{
			bool hairlines = random.Next(3) == 0;
			Polylines figures = RandomFigures(random, 1 + random.Next(3), 3 + random.Next(6), Width, Height);
			if (hairlines)
			{
				var bands = new Polylines();
				HairlineRasterizer.ToBands(figures, bands, 0.5);
				figures = bands;
			}

			FillRule rule = hairlines || random.Next(2) == 0 ? FillRule.NonZero : FillRule.EvenOdd;
			float center = random.Next(2) * 0.5f;
			uint argb = (uint)random.NextInt64(0, 1L << 32) | (random.Next(2) == 0 ? 0xFF000000u : 0);
			var all = new Rectangle(0, 0, Width, Height);
			Rectangle area = random.Next(2) == 0 ? all : Rectangle.Intersect(all, new Rectangle(random.Next(-5, 60), random.Next(-5, 30), random.Next(1, 90), random.Next(1, 50)));
			uint[] background = Enumerable.Range(0, Width * Height).Select(_ => PixelMath.Premultiply((uint)random.NextInt64(0, 1L << 32))).ToArray();
			byte[] coverage = Reference(figures, rule, area, center);
			uint[] expected = (uint[])background.Clone();
			for (int y = 0; y < area.Height; y++)
			{
				for (int x = 0; x < area.Width; x++)
				{
					ref uint pixel = ref expected[((area.Y + y) * Width) + area.X + x];
					pixel = PixelMath.Over(pixel, PixelMath.Scale(PixelMath.Premultiply(argb), coverage[(y * area.Width) + x]));
				}
			}

			SimdPaths.AssertSame(
				() =>
				{
					var target = new PixelBuffer(Width, Height, PixelLayout.Format32bppPArgb);
					for (int y = 0; y < Height; y++)
					{
						MemoryMarshal.AsBytes(background.AsSpan(y * Width, Width)).CopyTo(target.Row(y));
					}

					var compositor = new Compositor(target) { BoxFilter = true, Clip = area == all ? null : new RasterClip(ScanRegion.FromRectangle(area)) };
					compositor.SetSource(argb);
					if (hairlines)
					{
						compositor.FillBands(figures, center);
					}
					else
					{
						compositor.FillFigures(figures, rule, true, center);
					}

					uint[] result = MemoryMarshal.Cast<byte, uint>(SimdPaths.Bytes(target)).ToArray();
					Assert.Equal(expected, result);
					return result;
				},
				$"solid fill {i}");
		}
	}

	[Fact]
	public void ContoursThatLieApartAreTheSameAsTogether()
	{
		// Many small contours (glyphs with holes, some touching or over each other) are rasterized in groups: the pixels
		// of one sweep over all of them.
		var random = new Random(49);
		const int Width = 180, Height = 70;
		for (int i = 0; i < 150; i++)
		{
			var figures = new Polylines();
			int count = random.Next(12, 70), size = random.Next(3, 22);
			for (int f = 0; f < count; f++)
			{
				// On quarters, so that sides and samples meet, or anywhere.
				bool grid = random.Next(2) == 0;
				float x = random.Next(-10, Width), y = random.Next(-10, Height);
				figures.BeginFigure();
				for (int k = random.Next(3, 8); k > 0; k--)
				{
					figures.Add(grid
						? new PointF(x + (random.Next(size * 4) / 4f), y + (random.Next(size * 4) / 4f))
						: new PointF(x + (float)(random.NextDouble() * size), y + (float)(random.NextDouble() * size)));
				}

				figures.EndFigure(true);
			}

			FillRule rule = random.Next(2) == 0 ? FillRule.NonZero : FillRule.EvenOdd;
			float center = random.Next(2) * 0.5f;
			Rectangle area = random.Next(2) == 0 ? new Rectangle(0, 0, Width, Height) : new Rectangle(random.Next(60), random.Next(30), random.Next(1, 120), random.Next(1, 40));
			byte[] coverage = Reference(figures, rule, area, center);
			SimdPaths.AssertSame(
				() =>
				{
					var target = new PixelBuffer(Width, Height, PixelLayout.Format32bppPArgb);
					var compositor = new Compositor(target) { BoxFilter = true, Clip = new RasterClip(ScanRegion.FromRectangle(area)) };
					compositor.SetSource(0xFFFFFFFFu);
					compositor.FillFigures(figures, rule, true, center);
					uint[] pixels = MemoryMarshal.Cast<byte, uint>(SimdPaths.Bytes(target)).ToArray();
					for (int y = 0; y < Height; y++)
					{
						for (int x = 0; x < Width; x++)
						{
							int expected = area.Contains(x, y) ? coverage[((y - area.Y) * area.Width) + x - area.X] : 0;
							Assert.Equal((uint)expected * 0x01010101u, pixels[(y * Width) + x]);
						}
					}

					return pixels;
				},
				$"contours apart {i}");
		}
	}

	private static Polylines RandomFigures(Random random, int count, int points, float width, float height)
	{
		var figures = new Polylines();
		for (int f = 0; f < count; f++)
		{
			figures.BeginFigure();
			float previousY = 0;
			for (int k = 0; k < points; k++)
			{
				float x = random.Next(4) switch
				{
					0 => random.Next(-4, (int)width + 4),
					1 => (random.Next(-8, ((int)width + 4) * 8) / 8f),
					_ => (float)((random.NextDouble() * (width + 8)) - 4),
				};
				float y = random.Next(5) == 0 && k > 0 ? previousY : (float)((random.NextDouble() * (height + 8)) - 4);
				if (random.Next(4) == 0)
				{
					y = random.Next(-8, ((int)height + 4) * 4) / 4f;
				}

				figures.Add(new PointF(x, y));
				previousY = y;
			}

			figures.EndFigure(true);
		}

		return figures;
	}

	private static byte[] Reference(Polylines figures, FillRule rule, Rectangle bounds, float center)
	{
		var sink = new MapSink(bounds);
		new EventListRasterizer().Rasterize(figures, rule, bounds, center, ref sink);
		return sink.Map;
	}

	private static byte[] Sweep(Polylines figures, FillRule rule, Rectangle bounds, float center, bool eventSegments)
	{
		var sink = new MapSink(bounds);
		new SupersampleRasterizer { EventSegments = eventSegments }.Rasterize(figures, rule, bounds, center, ref sink);
		return sink.Map;
	}

	private static byte[] Bands(Polylines bands, Rectangle bounds, float center)
	{
		var sink = new MapSink(bounds);
		Assert.True(new BandRasterizer().Rasterize(bands, bounds, center, new SupersampleRasterizer(), ref sink));
		return sink.Map;
	}

	/// <summary>Collects coverage into a map of the bounds; every pixel may be emitted once, with coverage.</summary>
	private struct MapSink : ICoverageSink
	{
		public readonly byte[] Map;
		private readonly Rectangle bounds;

		public MapSink(Rectangle bounds)
		{
			this.bounds = bounds;
			this.Map = new byte[Math.Max(0, bounds.Width) * Math.Max(0, bounds.Height)];
		}

		public void Span(int y, int x, ReadOnlySpan<byte> coverage)
		{
			for (int i = 0; i < coverage.Length; i++)
			{
				this.Run(y, x + i, 1, coverage[i]);
			}
		}

		public void Run(int y, int x, int length, byte coverage)
		{
			Assert.True(coverage != 0, "coverage 0 emitted");
			for (int i = 0; i < length; i++)
			{
				Assert.True(this.bounds.Contains(x + i, y), $"pixel ({x + i}, {y}) outside the bounds");
				ref byte cell = ref this.Map[((y - this.bounds.Y) * this.bounds.Width) + (x + i - this.bounds.X)];
				Assert.True(cell == 0, $"pixel ({x + i}, {y}) emitted twice");
				cell = coverage;
			}
		}
	}

	/// <summary>Records the calls, to compare the runs and spans themselves.</summary>
	private struct CallSink : ICoverageSink
	{
		public List<string> Calls;

		public void Span(int y, int x, ReadOnlySpan<byte> coverage) => this.Calls.Add($"S {y} {x} {Convert.ToHexString(coverage)}");

		public void Run(int y, int x, int length, byte coverage) => this.Calls.Add($"R {y} {x} {length} {coverage}");
	}
}
