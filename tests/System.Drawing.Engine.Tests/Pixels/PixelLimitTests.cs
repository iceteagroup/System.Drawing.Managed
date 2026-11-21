// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Pixels;
using System.Numerics;
using System.Runtime.InteropServices;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Pixels;

/// <summary>Randomized limit tests for the entry points whose sizes and coordinates come from callers.</summary>
public class PixelLimitTests
{
	private static readonly PixelLayout[] Layouts = ConversionTests.AllLayouts.Select(l => (PixelLayout)l).ToArray();

	[Fact]
	public void RandomLocksThrowOnlyArgumentOrStateErrors()
	{
		Random r = new Random(1234);
		for (int i = 0; i < 3000; i++)
		{
			PixelLayout layout = Layouts[r.Next(Layouts.Length)];
			PixelBuffer b = new PixelBuffer(r.Next(1, 40), r.Next(1, 20), layout);
			r.NextBytes(b.Span);
			Rectangle rect = new Rectangle(Edge(r, b.Width), Edge(r, b.Height), Edge(r, b.Width), Edge(r, b.Height));
			LockModeKind mode = (LockModeKind)r.Next(-1, 9);
			PixelLayout target = r.Next(10) == 0 ? (PixelLayout)r.Next() : Layouts[r.Next(Layouts.Length)];
			byte[] user = new byte[r.Next(0, 4096)];
			GCHandle h = GCHandle.Alloc(user, GCHandleType.Pinned);
			try
			{
				int stride = r.Next(-300, 300);
				// The length counts from the lowest row address; a bottom-up buffer starts its row 0 at the last row.
				IntPtr scan0 = h.AddrOfPinnedObject();
				long length = user.Length;
				if (stride < 0)
				{
					long lowest = rect.Height > 0 ? (long)(rect.Height - 1) * -stride : 0;
					if (lowest < user.Length)
					{
						scan0 += (nint)lowest;
					}
					else
					{
						length = 0;
					}
				}
				using PixelLock l = PixelLock.Lock(b, rect, mode, target, scan0, stride, length);
				for (int y = 0; y < l.Height; y++)
				{
					l.Row(y).Fill((byte)i);
				}
			}
			catch (ArgumentException)
			{
			}
			catch (InvalidOperationException)
			{
			}
			finally
			{
				h.Free();
			}

			Assert.False(b.IsLocked);
		}
	}

	[Fact]
	public void RandomClonesAndRotationsKeepInvariants()
	{
		Random r = new Random(99);
		for (int i = 0; i < 1500; i++)
		{
			PixelBuffer b = new PixelBuffer(r.Next(1, 30), r.Next(1, 30), Layouts[r.Next(Layouts.Length)]);
			r.NextBytes(b.Span);
			if (b.Palette != null && r.Next(3) == 0)
			{
				b.Palette = new uint[r.Next(1, 4)]; // short palette from a decoder
			}

			Rectangle rect = new Rectangle(Edge(r, b.Width), Edge(r, b.Height), Edge(r, b.Width), Edge(r, b.Height));
			try
			{
				PixelBuffer c = PixelOperations.Clone(b, rect, Layouts[r.Next(Layouts.Length)]);
				Assert.Equal((rect.Width, rect.Height), (c.Width, c.Height));
			}
			catch (ArgumentException)
			{
			}

			PixelBuffer rot = PixelOperations.RotateFlip(b, (RotateFlipKind)r.Next(8));
			Assert.Equal(b.Width * b.Height, rot.Width * rot.Height);
			_ = PixelOperations.GetPixel(rot, rot.Width - 1, rot.Height - 1);
		}
	}

	[Fact]
	public void RandomSamplersProduceValidPremultipliedSpans()
	{
		Random r = new Random(7);
		uint[] row = new uint[64];
		for (int i = 0; i < 2000; i++)
		{
			PixelBuffer b = new PixelBuffer(r.Next(1, 12), r.Next(1, 12), Layouts[r.Next(Layouts.Length)]);
			r.NextBytes(b.Span);
			Matrix3x2 m = new Matrix3x2(Coord(r), Coord(r), Coord(r), Coord(r), Coord(r), Coord(r));
			RectangleF rect = new RectangleF(Coord(r), Coord(r), Coord(r), Coord(r));
			try
			{
				ImageSampler s = new ImageSampler(b, rect, m, (InterpolationKind)r.Next(-1, 9), r.Next(2) == 0, (WrapModeKind)r.Next(0, 6), (uint)r.Next());
				Span<uint> span = row.AsSpan(0, r.Next(0, 64));
				s.Sample(r.Next(int.MinValue, int.MaxValue), r.Next(int.MinValue, int.MaxValue - 64), span);
				s.Sample(r.Next(-5, 15), r.Next(-5, 15), span);
				SamplerTests.AssertPremultiplied(span.ToArray());
			}
			catch (ArgumentException)
			{
			}
		}
	}

	[Fact]
	public void RandomRowConversionsThrowOnlyRangeErrors()
	{
		Random r = new Random(5);
		uint[] tmp = new uint[80];
		for (int i = 0; i < 5000; i++)
		{
			PixelLayout from = Layouts[r.Next(Layouts.Length)];
			PixelLayout to = Layouts[r.Next(Layouts.Length)];
			byte[] src = new byte[r.Next(0, 200)];
			byte[] dst = new byte[r.Next(0, 200)];
			r.NextBytes(src);
			uint[] palette = new uint[r.Next(0, 300)];
			try
			{
				PixelConverter.ConvertRow(from, src, r.Next(-2, 80), palette, to, dst, r.Next(-2, 80), new PaletteMapper(new uint[] { 0xFF000000, 0xFFFFFFFF }), r.Next(-2, 80));
				PixelConverter.ToPArgb(from, src, r.Next(0, 10), palette, tmp.AsSpan(0, r.Next(0, 80)));
			}
			catch (ArgumentOutOfRangeException)
			{
			}
		}
	}

	[Fact]
	public void LargestBufferDimensionIsEnforced()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new PixelBuffer(PixelBuffer.MaxDimension + 1, 1, PixelLayout.Format1bppIndexed));
		Assert.Throws<ArgumentOutOfRangeException>(() => new PixelBuffer(1, 0, PixelLayout.Format1bppIndexed));
		PixelBuffer wide = new PixelBuffer(PixelBuffer.MaxDimension, 1, PixelLayout.Format64bppPArgb);
		Assert.Equal(PixelBuffer.MaxDimension * 8, wide.Stride);
	}

	private static int Edge(Random r, int size) => r.Next(8) switch
	{
		0 => int.MaxValue,
		1 => int.MinValue,
		2 => -1,
		3 => 0,
		_ => r.Next(0, size + 2),
	};

	private static float Coord(Random r) => r.Next(10) switch
	{
		0 => float.NaN,
		1 => float.PositiveInfinity,
		2 => 1e30f,
		3 => -1e-30f,
		4 => 0,
		_ => (float)((r.NextDouble() * 40) - 20),
	};
}

/// <summary>
/// Stopwatch micro benchmarks against the coordinator's targets (Release, single thread, one 1920 x 1080 frame).
/// Each case runs warm (twice untimed for tiered JIT) and reports the best of five runs and the bytes allocated by a run.
/// </summary>
public class PixelBenchmarks
{
	private const int W = 1920;
	private const int H = 1080;

	private readonly ITestOutputHelper output;

	public PixelBenchmarks(ITestOutputHelper output)
	{
		this.output = output;
	}

	[Fact]
	[Trait("Category", "Benchmark")]
	public void ConvertFullHdRows()
	{
		uint[] row = new uint[W];
		PixelBuffer argb = Frame(PixelLayout.Format32bppArgb, 1, mostlyOpaque: false);
		PixelBuffer argbPhoto = Frame(PixelLayout.Format32bppArgb, 1, mostlyOpaque: true);
		PixelBuffer pargb = PixelOperations.ConvertTo(argb, PixelLayout.Format32bppPArgb);
		PixelBuffer pargbPhoto = PixelOperations.ConvertTo(argbPhoto, PixelLayout.Format32bppPArgb);
		PixelBuffer rgb24 = Frame(PixelLayout.Format24bppRgb, 2, false);
		PixelBuffer out32 = new PixelBuffer(W, H, PixelLayout.Format32bppArgb);
		PixelBuffer out24 = new PixelBuffer(W, H, PixelLayout.Format24bppRgb);

		this.Report("Baseline: copy 32bpp rows (memory bandwidth)", 0, () => Rows(y => argb.Row(y).CopyTo(out32.Row(y))));
		this.Report("Argb → PArgb (random alpha)", 1.5, () => Rows(y => PixelConverter.ToPArgb(PixelLayout.Format32bppArgb, argb.Row(y), 0, default, AsUInt(out32.Row(y)))));
		this.Report("Argb → PArgb (opaque, AA edges)", 1.5, () => Rows(y => PixelConverter.ToPArgb(PixelLayout.Format32bppArgb, argbPhoto.Row(y), 0, default, AsUInt(out32.Row(y)))));
		this.Report("PArgb → Argb (random alpha)", 1.5, () => Rows(y => PixelConverter.ToArgb(PixelLayout.Format32bppPArgb, pargb.Row(y), 0, default, AsUInt(out32.Row(y)))));
		this.Report("PArgb → Argb (opaque, AA edges)", 1.5, () => Rows(y => PixelConverter.ToArgb(PixelLayout.Format32bppPArgb, pargbPhoto.Row(y), 0, default, AsUInt(out32.Row(y)))));
		this.Report("24bpp → 32bpp", 2, () => Rows(y => PixelConverter.ToArgb(PixelLayout.Format24bppRgb, rgb24.Row(y), 0, default, AsUInt(out32.Row(y)))));
		this.Report("32bpp → 24bpp", 2, () => Rows(y => PixelConverter.FromArgb(AsUInt(argb.Row(y)), PixelLayout.Format24bppRgb, out24.Row(y), 0, null)));

		foreach (PixelLayout layout in new[] { PixelLayout.Format8bppIndexed, PixelLayout.Format16bppRgb565, PixelLayout.Format1bppIndexed, PixelLayout.Format64bppArgb, PixelLayout.Format48bppRgb })
		{
			PixelBuffer b = Frame(layout, 3, false);
			this.Report($"{layout} → PArgb", 0, () => Rows(y => PixelConverter.ToPArgb(layout, b.Row(y), 0, b.PaletteSpan, row)));
			PixelBuffer back = new PixelBuffer(W, H, layout);
			this.Report($"PArgb (opaque) → {layout}", 0, () =>
			{
				PaletteMapper? mapper = back.Palette != null ? new PaletteMapper(back.PaletteSpan) : null;
				Rows(y => PixelConverter.FromPArgb(AsUInt(pargbPhoto.Row(y)), layout, back.Row(y), 0, mapper));
			});
		}
	}

	[Fact]
	[Trait("Category", "Benchmark")]
	public void ResampleFullHd()
	{
		PixelBuffer half = Frame(PixelLayout.Format32bppPArgb, 4, true, W / 2, H / 2);
		PixelBuffer full = Frame(PixelLayout.Format32bppPArgb, 5, true);
		PixelBuffer quad = Frame(PixelLayout.Format32bppPArgb, 6, true, W * 2, H * 2);

		this.Sampler("Bilinear 2x upscale 960x540 → 1920x1080", 15, half, 0.5f, InterpolationKind.Bilinear, W, H);
		this.Sampler("Bilinear 2x downscale 3840x2160 → 1920x1080", 15, quad, 2f, InterpolationKind.Bilinear, W, H);
		this.Sampler("NearestNeighbor 2x upscale 960x540 → 1920x1080", 5, half, 0.5f, InterpolationKind.NearestNeighbor, W, H);
		this.Sampler("NearestNeighbor 2x downscale 3840x2160 → 1920x1080", 5, quad, 2f, InterpolationKind.NearestNeighbor, W, H);
		this.Sampler("Bilinear 2x upscale 1920x1080 → 3840x2160", 0, full, 0.5f, InterpolationKind.Bilinear, W * 2, H * 2);
		this.Sampler("Bilinear 2x downscale 1920x1080 → 960x540", 0, full, 2f, InterpolationKind.Bilinear, W / 2, H / 2);
		this.Sampler("Bicubic 2x upscale 960x540 → 1920x1080", 0, half, 0.5f, InterpolationKind.Bicubic, W, H);
		this.Sampler("HighQualityBilinear 2x downscale → 1920x1080", 0, quad, 2f, InterpolationKind.HighQualityBilinear, W, H);
		this.Sampler("HighQualityBicubic 2x downscale → 1920x1080", 0, quad, 2f, InterpolationKind.HighQualityBicubic, W, H);
		this.Sampler("Bilinear rotated 30° (general path)", 0, full, 1f, InterpolationKind.Bilinear, W, H, rotate: true);
	}

	[Fact]
	[Trait("Category", "Benchmark")]
	public void ColorMatrixFullHd()
	{
		PixelBuffer frame = Frame(PixelLayout.Format32bppArgb, 7, false);
		ImageAttributesState attrs = new ImageAttributesState();
		float[] m = { 0.3f, 0.3f, 0.3f, 0, 0, 0.59f, 0.59f, 0.59f, 0, 0, 0.11f, 0.11f, 0.11f, 0, 0, 0, 0, 0, 0.8f, 0, 0.05f, 0.05f, 0.05f, 0, 1 };
		attrs.SetColorMatrix(m, ColorMatrixFlagKind.Default, ColorAdjustKind.Bitmap);
		ColorTransform t = attrs.CreateTransform(ColorAdjustKind.Bitmap)!;
		this.Report("ColorMatrix (greyscale + alpha) over the frame", 8, () => Rows(y => t.Apply(AsUInt(frame.Row(y)))));

		attrs.SetColorMatrix(m, ColorMatrixFlagKind.SkipGrays, ColorAdjustKind.Bitmap);
		ColorTransform skip = attrs.CreateTransform(ColorAdjustKind.Bitmap)!;
		this.Report("ColorMatrix SkipGrays over the frame", 0, () => Rows(y => skip.Apply(AsUInt(frame.Row(y)))));

		attrs.SetGamma(2.2f, ColorAdjustKind.Bitmap);
		ColorTransform gamma = attrs.CreateTransform(ColorAdjustKind.Bitmap)!;
		this.Report("ColorMatrix SkipGrays + gamma over the frame", 0, () => Rows(y => gamma.Apply(AsUInt(frame.Row(y)))));
	}

	private static Span<uint> AsUInt(Span<byte> b) => MemoryMarshal.Cast<byte, uint>(b);

	private static void Rows(Action<int> row)
	{
		for (int y = 0; y < H; y++)
		{
			row(y);
		}
	}

	/// <summary>A frame of random pixels; "mostly opaque" keeps 1 in 16 pixels translucent, like antialiased edges.</summary>
	private static PixelBuffer Frame(PixelLayout layout, int seed, bool mostlyOpaque, int w = W, int h = H)
	{
		PixelBuffer b = new PixelBuffer(w, h, layout);
		new Random(seed).NextBytes(b.Span);
		if (layout == PixelLayout.Format32bppArgb || layout == PixelLayout.Format32bppPArgb)
		{
			Random r = new Random(seed + 100);
			for (int y = 0; y < h; y++)
			{
				Span<uint> row = AsUInt(b.Row(y));
				for (int x = 0; x < w; x++)
				{
					if (mostlyOpaque && r.Next(16) != 0)
					{
						row[x] |= 0xFF000000;
					}
				}

				if (layout == PixelLayout.Format32bppPArgb)
				{
					PixelConverter.PremultiplyInPlace(row);
				}
			}
		}

		return b;
	}

	private void Sampler(string name, double target, PixelBuffer src, float scale, InterpolationKind k, int w, int h, bool rotate = false)
	{
		Matrix3x2 m = Matrix3x2.CreateScale(scale);
		if (rotate)
		{
			m = Matrix3x2.CreateRotation(MathF.PI / 6, new Vector2(W / 2f, H / 2f));
		}

		using ImageSampler s = new ImageSampler(src, new RectangleF(0, 0, src.Width, src.Height), m, k, true);
		uint[] row = new uint[w];
		this.Report($"{name} ({w}x{h} out)", target, () =>
		{
			for (int y = 0; y < h; y++)
			{
				s.Sample(y, 0, row);
			}
		});
	}

	private void Report(string name, double target, Action run)
	{
		run();
		run();
		double best = double.MaxValue;
		long bytes = 0;
		for (int i = 0; i < 5; i++)
		{
			long before = GC.GetAllocatedBytesForCurrentThread();
			Stopwatch sw = Stopwatch.StartNew();
			run();
			best = Math.Min(best, sw.Elapsed.TotalMilliseconds);
			bytes = GC.GetAllocatedBytesForCurrentThread() - before;
		}

		string verdict = target <= 0 ? "(info)" : best <= target ? $"PASS (target < {target} ms)" : $"MISS (target < {target} ms)";
		this.output.WriteLine($"{name,-58} {best,8:F2} ms  {bytes,8} B allocated  {verdict}");
	}
}
