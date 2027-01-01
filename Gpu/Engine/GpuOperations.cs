// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Pixels;
using System.Numerics;

namespace System.Drawing.Gpu;

/// <summary>
/// The operations on the GPU, from pixels in memory to pixels in memory: the counterparts of <see cref="GaussianBlur"/>
/// and <see cref="ImageSampler"/>, whose algorithms the shaders follow.
/// </summary>
internal static unsafe class GpuOperations
{
	/// <summary>A reduction from which <see cref="ImageSampler"/> averages boxes first, and the kernels get long.</summary>
	private const float MaxReduction = 8;

	/// <summary>
	/// Returns whether a shader does this blur: below a deviation of 2 SDM uses a sampled kernel, and the integer sums of
	/// boxes above 255 do not fit 32 bits.
	/// </summary>
	public static bool Supports(float deviation) => deviation >= 2 && BoxSize(deviation) <= 255;

	/// <summary>Returns whether a shader samples this image like the CPU, and how much work it is.</summary>
	public static bool Supports(ImageSampler sampler, Rectangle region, out SamplerKernel kernel, out GpuWork work)
	{
		work = default;
		if (!sampler.TryDescribe(out kernel) || kernel.ScaleX >= MaxReduction || kernel.ScaleY >= MaxReduction
			|| region.Width > 65535)
		{
			return false;
		}

		Rectangle texels = Texels(sampler, kernel.Source, Reach(kernel) + 1, region);
		if (texels.IsEmpty)
		{
			return false;
		}

		Matrix3x2 m = kernel.DeviceToSource;
		double texelsPerPixel = Math.Abs(((double)m.M11 * m.M22) - ((double)m.M12 * m.M21));
		double covered = Math.Min((double)region.Width * region.Height, (double)texels.Width * texels.Height / texelsPerPixel);
		if (kernel.AxisAligned)
		{
			work = GpuWork.Image(GpuOperation.Resize, region.Size, texels.Size, covered, kernel.PixelCost, TapCount(kernel, kernel.ScaleX), TapCount(kernel, kernel.ScaleY));
			return true;
		}

		int taps = 2 * Reach(kernel);
		work = GpuWork.Image(kernel.Bilinear ? GpuOperation.RotateBilinear : GpuOperation.Rotate, region.Size, texels.Size, covered, kernel.PixelCost, taps, taps);
		return true;
	}

	/// <summary>Returns the shaders a blur needs.</summary>
	public static string[] Shaders(in BlurJob job) => Shaders(job.Deviation, job.Alpha != null);

	/// <summary>Returns the shaders a blur needs.</summary>
	public static string[] Shaders(float deviation, bool alphaOnly)
	{
		string name = alphaOnly ? "blur-alpha" : "blur";
		bool even = (BoxSize(deviation) & 1) == 0;
		return new[] { BlurShader(name, rows: false, even), BlurShader(name, rows: true, even) };
	}

	/// <summary>Returns the shaders an image needs.</summary>
	public static string[] Shaders(in SamplerKernel kernel)
		=> kernel.AxisAligned ? new[] { "scale-columns", "scale-rows" } : new[] { Rotate(kernel.Bilinear, kernel.Tent, Reach(kernel)) };

	/// <summary>Compiles the shaders; those of reduced rotated images wait for the first one.</summary>
	public static void CompileAll(GpuDevice gpu)
	{
		foreach (bool rows in new[] { false, true })
		{
			foreach (bool even in new[] { false, true })
			{
				gpu.Pipeline(BlurShader("blur", rows, even));
				gpu.Pipeline(BlurShader("blur-alpha", rows, even));
			}
		}

		gpu.Pipeline("scale-columns");
		gpu.Pipeline("scale-rows");
		gpu.Pipeline(Rotate(bilinear: false, tent: false, reach: 2));
		gpu.Pipeline(Rotate(bilinear: true, tent: false, reach: 1));
	}

	/// <summary>Blurs pixels in place, or their alpha into <see cref="BlurJob.Alpha"/>.</summary>
	/// <returns><see langword="false"/> when the pixels do not fit the buffers of the GPU.</returns>
	/// <exception cref="GpuException">The device failed; nothing is written.</exception>
	public static bool Blur(GpuDevice gpu, in BlurJob job)
	{
		int w = job.Size.Width, h = job.Size.Height;
		if (job.Alpha == null)
		{
			if (!gpu.Fits((long)w * h * 8))
			{
				return false;
			}

			gpu.Begin();
			gpu.Upload("source", (void*)job.Pixels, job.Stride, w * 4, h);
			BlurLoaded(gpu, job.Size, job.Deviation, job.Edge);
			gpu.Finish("result", (void*)job.Pixels, job.Stride, w * 4, h);
			return true;
		}

		// One byte per pixel, in rows of whole 32-bit words.
		int w4 = (w + 3) & ~3, h4 = (h + 3) & ~3;
		if (!gpu.Fits((long)w4 * h4 * 2))
		{
			return false;
		}

		byte[] alpha = ArrayBuffers<byte>.Rent(checked(w4 * h4));
		try
		{
			for (int y = 0; y < h; y++)
			{
				byte* row = (byte*)job.Pixels + ((long)y * job.Stride);
				Span<byte> a = alpha.AsSpan(y * w4, w4);
				a.Slice(w).Clear();
				for (int x = 0; x < w; x++)
				{
					a[x] = row[(x * 4) + 3];
				}
			}

			fixed (byte* a = alpha)
			{
				gpu.Begin();
				gpu.Upload("source", a, w4, w4, h);
				gpu.Create("plane", (long)w4 * h4 * 2);
				gpu.Create("result", (long)w4 * h4);
				BlurAxis(gpu, "blur-alpha", "x", job.Deviation, job.Edge, w, h, rows: false, "source", "plane");
				BlurAxis(gpu, "blur-alpha", "y", job.Deviation, job.Edge, h, w, rows: true, "plane", "result");
				gpu.Finish("result", a, w4, w4, h);
			}

			for (int y = 0; y < h; y++)
			{
				alpha.AsSpan(y * w4, w).CopyTo(job.Alpha.AsSpan(y * w));
			}

			return true;
		}
		finally
		{
			ArrayBuffers<byte>.Return(alpha);
		}
	}

	/// <summary>Records the blur of the premultiplied pixels in "source" into "result".</summary>
	public static void BlurLoaded(GpuDevice gpu, Size size, float deviation, BlurEdge edge)
	{
		int w = size.Width, h = size.Height;
		gpu.Create("plane", (long)w * h * 8);
		gpu.Create("result", (long)w * h * 4);
		BlurAxis(gpu, "blur", "x", deviation, edge, w, h, rows: false, "source", "plane");
		BlurAxis(gpu, "blur", "y", deviation, edge, h, w, rows: true, "plane", "result");
	}

	/// <summary>Samples the pixels of <paramref name="region"/>.</summary>
	/// <returns><see langword="false"/> when the pixels do not fit the buffers of the GPU.</returns>
	/// <exception cref="GpuException">The device failed; nothing is written.</exception>
	public static bool Resample(GpuDevice gpu, ImageSampler sampler, in SamplerKernel kernel, Rectangle region, uint[] result)
	{
		// Only the texels the region reads: a small part of a large image stays cheap.
		Rectangle part = Texels(sampler, kernel.Source, Reach(kernel) + 1, region);
		int sw = part.Width, sh = part.Height, w = region.Width, h = region.Height;
		Matrix3x2 m = kernel.DeviceToSource;
		if (!gpu.Fits(Math.Max(Math.Max((long)sw * sh, (long)w * h) * 4, kernel.AxisAligned ? (long)sw * h * 16 : 0)))
		{
			return false;
		}

		gpu.Begin();
		ReadOnlySpan<uint> texels = sampler.Texels(out int origin, out int pitch, out byte[]? rented);
		try
		{
			fixed (uint* t = texels)
			{
				gpu.Upload("source", t + origin + ((long)part.Y * pitch) + part.X, pitch * 4L, sw * 4, sh);
			}
		}
		finally
		{
			if (rented != null)
			{
				ArrayBuffers<byte>.Return(rented);
			}
		}

		gpu.Create("result", (long)w * h * 4);
		if (kernel.AxisAligned)
		{
			(double u, double v) = sampler.TexelAt(region.X, region.Y);
			(int[] firstX, float[] weightsX, int tapsX) = Taps(u - part.X, m.M11, w, sw, kernel, kernel.ScaleX);
			(int[] firstY, float[] weightsY, int tapsY) = Taps(v - part.Y, m.M22, h, sh, kernel, kernel.ScaleY);
			gpu.Upload("scale-params", new[] { sw, w, h, tapsX, tapsY, 0, 0, 0 }, uniform: true);
			gpu.Upload("firstX", firstX);
			gpu.Upload("firstY", firstY);
			gpu.Upload("weightsX", weightsX);
			gpu.Upload("weightsY", weightsY);
			gpu.Create("columns", (long)sw * h * 16);
			gpu.Dispatch("scale-columns", Groups(sw), Groups(h), "scale-params", "source", "firstY", "weightsY", "columns");
			gpu.Dispatch("scale-rows", Groups(w), Groups(h), "scale-params", "columns", "firstX", "weightsX", "result");
		}
		else
		{
			// Floats have too few bits for the coordinates of large images: the shader steps along the rows in 32.32
			// fixed point, from the first pixels computed here.
			int[] whole = new int[h * 2];
			uint[] fraction = new uint[h * 2];
			for (int y = 0; y < h; y++)
			{
				(double u, double v) = sampler.TexelAt(region.X, region.Y + y);
				(whole[y * 2], fraction[y * 2]) = Fixed(u - part.X);
				(whole[(y * 2) + 1], fraction[(y * 2) + 1]) = Fixed(v - part.Y);
			}

			(int stepX, uint stepXFraction) = Fixed(m.M11);
			(int stepY, uint stepYFraction) = Fixed(m.M12);
			gpu.Upload("rotate-params", new[] { sw, sh, w, h, stepX, stepY, (int)stepXFraction, (int)stepYFraction, Bits(kernel.ScaleX), Bits(kernel.ScaleY), 0, 0 }, uniform: true);
			gpu.Upload("whole", whole);
			gpu.Upload("fraction", fraction);
			gpu.Dispatch(Rotate(kernel.Bilinear, kernel.Tent, Reach(kernel)), Groups(w), Groups(h), "rotate-params", "source", "whole", "fraction", "result");
		}

		fixed (uint* r = result)
		{
			gpu.Finish("result", r, w * 4L, w * 4, h);
		}

		return true;
	}

	/// <summary>Returns the texels that the pixels of a region read.</summary>
	/// <param name="sampler">The image.</param>
	/// <param name="source">The number of its texels.</param>
	/// <param name="reach">The texels the kernel reaches on each side, and one more for the rounding of the shader.</param>
	/// <param name="region">The device pixels.</param>
	public static Rectangle Texels(ImageSampler sampler, Size source, int reach, Rectangle region)
	{
		double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
		for (int corner = 0; corner < 4; corner++)
		{
			(double u, double v) = sampler.TexelAt((corner & 1) == 0 ? region.Left : region.Right - 1, corner < 2 ? region.Top : region.Bottom - 1);
			left = Math.Min(left, u);
			right = Math.Max(right, u);
			top = Math.Min(top, v);
			bottom = Math.Max(bottom, v);
		}

		int x0 = (int)Math.Max(0, Math.Floor(left) - reach), y0 = (int)Math.Max(0, Math.Floor(top) - reach);
		int x1 = (int)Math.Min(source.Width, Math.Ceiling(right) + reach + 1), y1 = (int)Math.Min(source.Height, Math.Ceiling(bottom) + reach + 1);
		return x1 > x0 && y1 > y0 ? Rectangle.FromLTRB(x0, y0, x1, y1) : Rectangle.Empty;
	}

	/// <summary>Returns a coordinate as a whole number and a fraction in 1/2^32.</summary>
	private static (int Whole, uint Fraction) Fixed(double value)
	{
		long bits = (long)Math.Round(value * 4294967296.0);
		return ((int)(bits >> 32), (uint)bits);
	}

	private static int Reach(in SamplerKernel kernel)
		=> kernel.Bilinear ? 1 : (int)MathF.Ceiling((Radius(kernel) * Math.Max(kernel.ScaleX, kernel.ScaleY)) - 1e-3f);

	/// <summary>The texels the kernel reaches on each side when it is not widened.</summary>
	private static int Radius(in SamplerKernel kernel) => kernel.Tent ? 1 : 2;

	private static int TapCount(in SamplerKernel kernel, float scale) => (int)MathF.Ceiling(2 * Radius(kernel) * scale) + 1;

	private static string BlurShader(string name, bool rows, bool even)
		=> $"{name}:ROWS={(rows ? "true" : "false")},EVEN={(even ? "true" : "false")}";

	private static string Rotate(bool bilinear, bool tent, int reach)
		=> $"rotate:TAPS={2 * reach},REACH={reach},BILINEAR={(bilinear ? "true" : "false")},TENT={(tent ? "true" : "false")}";

	private static uint Groups(int size) => (uint)((size + 7) / 8);

	private static int Bits(float value) => *(int*)&value;

	/// <summary>Returns the size of the first two of the three boxes of a blur (BlurPlan.FromBoxSize).</summary>
	public static int BoxSize(float deviation) => (int)Math.Floor((deviation * 3.0 * Math.Sqrt(2.0 * Math.PI) / 4.0) + 0.5);

	/// <summary>Records one axis: <paramref name="lines"/> lines of <paramref name="length"/> pixels.</summary>
	private static void BlurAxis(GpuDevice gpu, string shader, string id, float deviation, BlurEdge edge, int lines, int length, bool rows, string source, string result)
	{
		// Boxes of d, d and d pixels, or d, d and d + 1 for an even d (BlurPlan.FromBoxSize).
		int d = BoxSize(deviation), half = d / 2;
		bool even = (d & 1) == 0;
		uint product = (uint)(d * d * (even ? d + 1 : d));

		// 8.8 fixed point as in SDM, or fewer bits when the sum of the three boxes would not fit 32 bits.
		int shift = 8;
		while ((((ulong)product * 255) << shift) > uint.MaxValue)
		{
			shift--;
		}

		float factor = (rows ? 1f / (1 << shift) : 1f) / product;
		int near = even ? half - 1 : half;

		// Whole words of the results of blur-alpha.
		int segment = Math.Max(64, ((3 * d) + 3) & ~3);
		int[] parameters = { lines, length, edge == BlurEdge.Duplicate ? 1 : 0, shift, half, near, half, 0, near, half, half, 0, Bits(factor), segment, 0, 0 };
		gpu.Upload("blur-" + id, parameters, uniform: true);
		int perGroup = shader == "blur" ? 32 : 4 * 32;
		gpu.Dispatch(BlurShader(shader, rows, even), (uint)((lines + perGroup - 1) / perGroup), (uint)((length + (2 * segment) - 1) / (2 * segment)), "blur-" + id, source, result);
	}

	/// <summary>
	/// The taps of one axis (ImageSampler.BuildTaps): per output pixel the first texel and the weights, those
	/// outside the source left out (transparent).
	/// </summary>
	public static (int[] First, float[] Weights, int Taps) Taps(double origin, double step, int count, int size, in SamplerKernel kernel, float scale)
	{
		int taps = TapCount(kernel, scale);
		float radius = Radius(kernel) * scale;
		int[] first = new int[count];
		float[] weights = new float[count * taps];
		double u = origin;
		for (int k = 0; k < count; k++, u += step)
		{
			int from = (int)Math.Floor(u - radius) + 1, to = (int)Math.Floor(u + radius);
			float sum = 0;
			for (int i = from; i <= to; i++)
			{
				sum += Weight(kernel, (float)((i - u) / scale));
			}

			first[k] = MathCompat.Clamp(from, 0, size - 1);
			for (int i = Math.Max(from, 0); i <= to && i < size; i++)
			{
				float weight = Weight(kernel, (float)((i - u) / scale));
				weights[(k * taps) + i - first[k]] = scale > 1 ? weight / sum : weight;
			}
		}

		return (first, weights, taps);
	}

	private static float Weight(in SamplerKernel kernel, float t) => kernel.Tent ? Math.Max(0, 1 - Math.Abs(t)) : ImageSampler.Cubic(t);
}
