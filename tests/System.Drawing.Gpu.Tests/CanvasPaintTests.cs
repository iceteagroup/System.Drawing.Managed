// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine;
using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using System.Numerics;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Gpu.Tests;

/// <summary>What a UI toolkit draws with the engine: its own paints and masks, on the GPU and in memory.</summary>
public class CanvasPaintTests : GpuTest
{
	private const int Width = 320;
	private const int Height = 260;

	private static readonly Polygon Shape = MakePolygon(new PointF(12.3F, 20.5F), new PointF(300.2F, 4.75F), new PointF(311, 200), new PointF(150.6F, 255.1F), new PointF(4, 190));
	private static readonly Polygon Whole = MakePolygon(new PointF(0, 0), new PointF(Width, 0), new PointF(Width, Height), new PointF(0, Height));

	private static readonly Dictionary<string, Func<CanvasPaint>> Paints = new()
	{
		["line"] = () => Line(CanvasSpread.Pad),
		["line, repeated"] = () => Line(CanvasSpread.Repeat),
		["line, reflected"] = () => Line(CanvasSpread.Reflect),
		["circle"] = () => Circle(CanvasSpread.Pad, default),
		["circle, repeated"] = () => Circle(CanvasSpread.Repeat, default),
		["circle with a focus"] = () => Circle(CanvasSpread.Reflect, new Vector2(0.4F, -0.3F)),
		["image"] = () => Image(CanvasSpread.Pad, CanvasSpread.Pad),
		["image, transparent around"] = () => Image(CanvasSpread.Pad, CanvasSpread.Pad) with { Transparent = true, Opacity = 0.6F },
		["image, tiled"] = () => Image(CanvasSpread.Repeat, CanvasSpread.Repeat) with { Wraps = true },
		["image, mirrored"] = () => Image(CanvasSpread.Reflect, CanvasSpread.Repeat) with { Wraps = true, Opacity = 0.5F },
		["image, nearest"] = () => Image(CanvasSpread.Repeat, CanvasSpread.Reflect) with { Wraps = true, Nearest = true },
	};

	public static TheoryData<string> Names()
	{
		TheoryData<string> data = new();
		foreach (string name in Paints.Keys)
		{
			data.Add(name);
		}

		return data;
	}

	/// <summary>A toolkit asks only for the GPU of the process.</summary>
	private static new void Start()
	{
		GpuAcceleration.Mode = GpuMode.Full;
		GpuTest.Start();
	}

	[Theory]
	[MemberData(nameof(Names))]
	public void APaintIsTheSameOnTheGpu(string name)
	{
		Start();
		CanvasPaint paint = Paints[name]();
		PixelBuffer cpu = Draw(gpu: false, c => Fill(c, new Source(paint))), gpu = Draw(gpu: true, c => Fill(c, new Source(paint)));
		Assert.NotNull(gpu.Remote);
		Compare(cpu, gpu, 3);
	}

	/// <summary>The image is a layer that the GPU has: it is not copied to memory for the drawing.</summary>
	[Fact]
	public void AnImageOnTheGpuStaysThere()
	{
		Start();
		void Layer(Compositor c) => Fill(c, new Source(Circle(CanvasSpread.Pad, default)));
		PixelBuffer cpuLayer = Draw(gpu: false, Layer), gpuLayer = Draw(gpu: true, Layer);
		CanvasPaint paint = Image(CanvasSpread.Pad, CanvasSpread.Pad) with { Transparent = true, Size = new Vector2(Width, Height) };
		PixelBuffer cpu = Draw(gpu: false, c => Fill(c, new Source(paint with { Image = cpuLayer })));
		PixelBuffer gpu = Draw(gpu: true, c => Fill(c, new Source(paint with { Image = gpuLayer })));
		Assert.NotNull(gpuLayer.Remote);
		Compare(cpu, gpu, 3);
	}

	[Fact]
	public void AMaskKeepsWhatIsInside()
	{
		Start();
		PixelBuffer mask = Draw(gpu: true, c => Fill(c, new Source(Line(CanvasSpread.Pad))));
		PixelBuffer picture = Draw(gpu: true, c =>
		{
			c.SetSource(0xFF3060C0);
			c.FillPolygon(Whole, antialias: true, 0.5F);
			Assert.True(((PictureCanvas)c.Canvas!).TryKeepInside(mask));
		});
		Assert.NotNull(picture.Remote);
		Assert.NotNull(mask.Remote);
		ReadOnlySpan<uint> alpha = Pixels(mask), kept = Pixels(picture);
		for (int i = 0; i < kept.Length; i++)
		{
			uint a = alpha[i] >> 24;
			uint expected = a << 24 | 0x30 * a / 255 << 16 | 0x60 * a / 255 << 8 | 0xC0 * a / 255;
			Assert.True(Difference(expected, kept[i]) <= 1, $"Pixel {i}: {kept[i]:X8}, not {expected:X8}.");
		}
	}

	[Fact]
	public void ABlankMaskKeepsNothing()
	{
		Start();
		PixelBuffer picture = Draw(gpu: true, c =>
		{
			c.SetSource(0xFF3060C0);
			c.FillPolygon(Whole, antialias: true, 0.5F);
			Assert.True(((PictureCanvas)c.Canvas!).TryKeepInside(new PixelBuffer(Width, Height, PixelLayout.Format32bppPArgb)));
		});
		Assert.Equal(-1, Pixels(picture).IndexOfAnyExcept(0u));
	}

	[Fact]
	public void AMaskOfAnotherSizeOrInMemoryChangesNothing()
	{
		Start();
		PixelBuffer inMemory = Draw(gpu: false, c => Fill(c, new Source(Line(CanvasSpread.Pad))));
		PixelBuffer picture = Draw(gpu: true, c =>
		{
			c.SetSource(0xFF3060C0);
			c.FillPolygon(Whole, antialias: true, 0.5F);
			Assert.False(((PictureCanvas)c.Canvas!).TryKeepInside(new PixelBuffer(Width - 1, Height, PixelLayout.Format32bppPArgb)));
			Assert.False(((PictureCanvas)c.Canvas!).TryKeepInside(inMemory));
		});
		Assert.Equal(-1, Pixels(picture).IndexOfAnyExcept(0xFF3060C0));
	}

	private static Polygon MakePolygon(params PointF[] points)
	{
		Polygon polygon = new();
		polygon.Contours.Add(points);
		return polygon;
	}

	private static void Fill(Compositor compositor, IPaintSource paint) => compositor.FillPolygon(Shape, paint, antialias: true, 0.5F);

	private static PixelBuffer Draw(bool gpu, Action<Compositor> draw)
	{
		PixelBuffer buffer = new(Width, Height, PixelLayout.Format32bppPArgb);
		Compositor compositor = new(buffer);
		if (gpu)
		{
			compositor.Canvas = PixelAccelerator.Current!.TryOpen(buffer, new Rectangle(0, 0, Width, Height), AcceleratorMode.Default);
			Assert.NotNull(compositor.Canvas);
		}

		draw(compositor);
		return buffer;
	}

	private static Span<uint> Pixels(PixelBuffer buffer) => MemoryMarshal.Cast<byte, uint>(buffer.Span);

	private static int Difference(uint a, uint b)
	{
		int largest = 0;
		for (int shift = 0; shift < 32; shift += 8)
		{
			largest = Math.Max(largest, Math.Abs((int)(a >> shift & 255) - (int)(b >> shift & 255)));
		}

		return largest;
	}

	/// <summary>A few pixels may be on the other side of an edge between two tiles or texels.</summary>
	private static void Compare(PixelBuffer cpu, PixelBuffer gpu, int tolerance)
	{
		ReadOnlySpan<uint> a = Pixels(cpu), b = Pixels(gpu);
		int others = 0, drawn = 0;
		for (int i = 0; i < a.Length; i++)
		{
			others += Difference(a[i], b[i]) > tolerance ? 1 : 0;
			drawn += b[i] != 0 ? 1 : 0;
		}

		Assert.True(drawn > a.Length / 12, $"{drawn} pixels are drawn.");
		Assert.True(others <= a.Length / 400, $"{others} of {a.Length} pixels are different.");
	}

	private static CanvasPaint Line(CanvasSpread spread) => new()
	{
		Kind = CanvasPaintKind.Line, SpreadX = spread, Colors = Table(), XX = 0.007, YX = 0.004, X0 = -0.6,
	};

	private static CanvasPaint Circle(CanvasSpread spread, Vector2 focus) => new()
	{
		Kind = CanvasPaintKind.Circle, SpreadX = spread, Colors = Table(), Focus = focus, XX = 0.011, XY = 0.002, YX = -0.003, YY = 0.013, X0 = -1.4, Y0 = -1.9,
	};

	private static CanvasPaint Image(CanvasSpread x, CanvasSpread y) => new()
	{
		Kind = CanvasPaintKind.Image, SpreadX = x, SpreadY = y, Image = Photo, Size = new Vector2(40, 30), Opacity = 1,
		XX = 0.0083, XY = 0.0021, YX = -0.0017, YY = 0.0109, X0 = -0.52, Y0 = -0.61,
	};

	/// <summary>Colours from translucent red to opaque blue.</summary>
	private static uint[] Table()
	{
		uint[] colors = new uint[257];
		for (uint i = 0; i < colors.Length; i++)
		{
			uint a = 100 + (i * 155 / 256), blue = a * i / 256;
			colors[i] = a << 24 | (a - blue) << 16 | i / 4 << 8 | blue;
		}

		return colors;
	}

	private static PixelBuffer Photo
	{
		get
		{
			PixelBuffer image = new(40, 30, PixelLayout.Format32bppPArgb);
			Span<uint> pixels = Pixels(image);
			for (int i = 0; i < pixels.Length; i++)
			{
				uint x = (uint)i % 40, y = (uint)i / 40, a = 255 - (x * 3);
				pixels[i] = a << 24 | a * x / 40 << 16 | a * y / 30 << 8 | (x + y) % 2 * 60;
			}

			return image;
		}
	}

	/// <summary>The colours as <see cref="CanvasPaint"/> describes them.</summary>
	private sealed class Source(CanvasPaint paint) : ICanvasPaintSource
	{
		public bool IsOpaque => false;

		public bool TryDescribe(out CanvasPaint description)
		{
			description = paint;
			return true;
		}

		public void GetSpan(int x, int y, Span<uint> destination)
		{
			for (int i = 0; i < destination.Length; i++)
			{
				double dx = x + i + 0.5, dy = y + 0.5;
				double u = (dx * paint.XX) + (dy * paint.YX) + paint.X0, v = (dx * paint.XY) + (dy * paint.YY) + paint.Y0;
				destination[i] = paint.Kind switch
				{
					CanvasPaintKind.Line => this.Color(u),
					CanvasPaintKind.Circle => this.Color(this.Position(u, v)),
					_ => this.Sample(u, v),
				};
			}
		}

		private static double Spread(double t, CanvasSpread spread) => spread switch
		{
			CanvasSpread.Repeat => t - Math.Floor(t),
			CanvasSpread.Reflect => 1 - Math.Abs(t - (2 * Math.Floor(t / 2)) - 1),
			_ => t,
		};

		private uint Color(double t) => paint.Colors![(int)Math.Round(Math.Clamp(Spread(t, paint.SpreadX), 0, 1) * (paint.Colors.Length - 1))];

		/// <summary>The t of the point: focus + (p - focus) / t is on the unit circle.</summary>
		private double Position(double u, double v)
		{
			double fx = paint.Focus.X, fy = paint.Focus.Y, dx = u - fx, dy = v - fy, d = (dx * dx) + (dy * dy);
			double b = (fx * dx) + (fy * dy), c = (fx * fx) + (fy * fy) - 1;
			return d == 0 ? 0 : d / (Math.Sqrt((b * b) - (d * c)) - b);
		}

		private uint Sample(double u, double v)
		{
			double tx = (Spread(u, paint.SpreadX) * paint.Size.X) + paint.Origin.X, ty = (Spread(v, paint.SpreadY) * paint.Size.Y) + paint.Origin.Y;
			PixelBuffer image = paint.Image!;
			if (paint.Transparent && (tx < 0 || ty < 0 || tx >= image.Width || ty >= image.Height))
			{
				return 0;
			}

			ReadOnlySpan<uint> pixels = Pixels(image);
			if (paint.Nearest)
			{
				tx = Math.Floor(tx) + 0.5;
				ty = Math.Floor(ty) + 0.5;
			}

			double sx = tx - 0.5, sy = ty - 0.5;
			int left = (int)Math.Floor(sx), top = (int)Math.Floor(sy);
			uint result = 0;
			for (int shift = 0; shift < 32; shift += 8)
			{
				double sum = 0;
				for (int j = 0; j < 2; j++)
				{
					for (int i = 0; i < 2; i++)
					{
						uint texel = pixels[(this.Texel(top + j, image.Height, paint.SpreadY) * image.Width) + this.Texel(left + i, image.Width, paint.SpreadX)];
						sum += (texel >> shift & 255) * (i == 0 ? 1 - (sx - left) : sx - left) * (j == 0 ? 1 - (sy - top) : sy - top);
					}
				}

				result |= (uint)Math.Round(sum * paint.Opacity) << shift;
			}

			return result;
		}

		private int Texel(int i, int size, CanvasSpread spread) => !paint.Wraps || spread == CanvasSpread.Pad
			? Math.Clamp(i, 0, size - 1)
			: spread == CanvasSpread.Repeat ? ((i % size) + size) % size : i < 0 ? -i - 1 : i >= size ? (2 * size) - 1 - i : i;
	}
}
