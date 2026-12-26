// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Pixels;

/// <summary>
/// The Gaussian blur of premultiplied pixels (<see cref="GaussianBlur"/>): the CSS/SVG box approximation against a
/// double-precision reference, its invariants, and the same bytes on every SIMD path.
/// </summary>
[Collection(SimdPathCollection.Name)]
public class GaussianBlurTests
{
	private static readonly float[] Deviations = { 0.6f, 1.5f, 2f, 3.3f, 8f, 14f, 40f };

	[Theory]
	[InlineData(2f, 4)]
	[InlineData(3f, 6)]
	[InlineData(14f, 26)]
	[InlineData(0.5f, 0)]
	public void BoxSizesFollowFilterEffects(float deviation, int size)
	{
		BlurPlan plan = BlurPlan.Create(deviation);
		if (size == 0)
		{
			// Below 2: a sampled Gaussian kernel of radius ceil(3s) whose weights sum to KernelOne.
			Assert.NotNull(plan.Kernel);
			Assert.Equal((2 * (int)Math.Ceiling(3 * deviation)) + 1, plan.Kernel!.Length);
			Assert.Equal(BlurPlan.KernelOne, plan.Kernel.Sum());
			return;
		}

		// Odd d: three boxes of size d; even d: two of size d (off centre, one each way) and one of size d + 1.
		Assert.Null(plan.Kernel);
		Assert.Equal(3, plan.Boxes.Length);
		Assert.Equal(size, plan.Boxes[0].Left + plan.Boxes[0].Right + 1);
		Assert.Equal(size, plan.Boxes[1].Left + plan.Boxes[1].Right + 1);
		Assert.Equal(size % 2 == 0 ? size + 1 : size, plan.Boxes[2].Left + plan.Boxes[2].Right + 1);
		if (size % 2 == 0)
		{
			Assert.Equal(plan.Boxes[0].Left, plan.Boxes[1].Right);
			Assert.Equal(plan.Boxes[0].Right, plan.Boxes[1].Left);
		}

		Assert.Equal(size, (int)Math.Floor((deviation * 3 * Math.Sqrt(2 * Math.PI) / 4) + 0.5));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	public void MatchesTheDoublePrecisionReference(int edgeMode)
	{
		var edge = (BlurEdge)edgeMode;
		var random = new Random(71 + edgeMode);
		foreach (float s in Deviations)
		{
			byte[] pixels = RandomPremultiplied(random, 61, 37, out int stride);
			double[] expected = Reference(pixels, stride, 61, 37, s, edge);
			byte[] actual = (byte[])pixels.Clone();
			GaussianBlur.BlurPArgb(actual, stride, new Rectangle(0, 0, 61, 37), s, s, edge);
			for (int i = 0; i < expected.Length; i++)
			{
				int y = i / (61 * 4);
				byte a = actual[(y * stride) + (i % (61 * 4))];
				Assert.True(Math.Abs(a - expected[i]) <= 1.0, $"s {s} {edge}: value {i} is {a}, reference {expected[i]:F2}");
			}
		}
	}

	[Fact]
	public void IsCloseToATrueGaussianAndKeepsTheMass()
	{
		// One opaque pixel in the middle: the result is the (approximated) kernel, symmetric, and its alpha sums to 255
		// within the rounding of the pixels.
		foreach (float s in new[] { 1.2f, 3f, 6f })
		{
			const int N = 81;
			byte[] pixels = new byte[N * N * 4];
			int c = ((N / 2 * N) + (N / 2)) * 4;
			pixels[c] = pixels[c + 1] = pixels[c + 2] = pixels[c + 3] = 255;
			GaussianBlur.BlurPArgb(pixels, N * 4, new Rectangle(0, 0, N, N), s, s, BlurEdge.Transparent);
			long mass = 0;
			for (int i = 3; i < pixels.Length; i += 4)
			{
				mass += pixels[i];
			}

			Assert.InRange(mass, 255 - (N * N / 8), 255 + (N * N / 8));
			double peak = 255.0 / (2 * Math.PI * s * s);
			Assert.InRange(pixels[c + 3], peak * 0.8 - 1, (peak * 1.2) + 1);
			for (int d = 1; d < 3 * s; d++)
			{
				int left = (((N / 2) * N) + (N / 2) - d) * 4;
				int right = (((N / 2) * N) + (N / 2) + d) * 4;
				Assert.InRange(pixels[left + 3] - pixels[right + 3], -1, 1);
			}
		}
	}

	[Fact]
	public void KeepsPremultipliedPixelsValidAndTransparentTransparent()
	{
		var random = new Random(73);
		foreach (float s in Deviations)
		{
			foreach (BlurEdge edge in new[] { BlurEdge.Transparent, BlurEdge.Duplicate })
			{
				byte[] pixels = RandomPremultiplied(random, 45, 29, out int stride);
				GaussianBlur.BlurPArgb(pixels, stride, new Rectangle(0, 0, 45, 29), s, s, edge);
				for (int i = 0; i < pixels.Length; i += 4)
				{
					Assert.True(pixels[i] <= pixels[i + 3] && pixels[i + 1] <= pixels[i + 3] && pixels[i + 2] <= pixels[i + 3], $"s {s} {edge}: pixel {i / 4} is not premultiplied");
				}

				byte[] clear = new byte[45 * 29 * 4];
				GaussianBlur.BlurPArgb(clear, 45 * 4, new Rectangle(0, 0, 45, 29), s, s, edge);
				Assert.All(clear, b => Assert.Equal(0, b));
			}
		}
	}

	[Fact]
	public void EdgeModesReadTransparentOrTheEdgePixels()
	{
		// A uniform area keeps its colour with duplicated edges and fades towards transparent ones; only the area is
		// read and written.
		const int W = 40, H = 30;
		byte[] pixels = new byte[(W + 4) * H * 4];
		for (int i = 0; i < pixels.Length; i += 4)
		{
			pixels[i] = 40;
			pixels[i + 1] = 80;
			pixels[i + 2] = 120;
			pixels[i + 3] = 200;
		}

		byte[] duplicate = (byte[])pixels.Clone();
		GaussianBlur.BlurPArgb(duplicate, (W + 4) * 4, new Rectangle(2, 0, W, H), 5, 5, BlurEdge.Duplicate);
		Assert.Equal(pixels, duplicate);

		byte[] transparent = (byte[])pixels.Clone();
		GaussianBlur.BlurPArgb(transparent, (W + 4) * 4, new Rectangle(2, 0, W, H), 5, 5, BlurEdge.Transparent);
		int corner = 2 * 4;
		int centre = (((H / 2) * (W + 4)) + 2 + (W / 2)) * 4;
		Assert.True(transparent[corner + 3] < 100, $"corner alpha {transparent[corner + 3]}");
		Assert.Equal(200, transparent[centre + 3]);
		for (int y = 0; y < H; y++)
		{
			// The two columns on each side are outside the area: untouched.
			for (int x = 0; x < W + 4; x += W + 2)
			{
				for (int k = 0; k < 8; k++)
				{
					Assert.Equal(pixels[(((y * (W + 4)) + x) * 4) + k], transparent[(((y * (W + 4)) + x) * 4) + k]);
				}
			}
		}
	}

	[Fact]
	public void AlphaBlurIsTheAlphaOfTheColourBlur()
	{
		var random = new Random(79);
		foreach (float s in Deviations)
		{
			byte[] pixels = RandomPremultiplied(random, 50, 33, out int stride);
			byte[] alpha = new byte[50 * 33];
			GaussianBlur.BlurAlpha(pixels, stride, new Rectangle(0, 0, 50, 33), s, s, BlurEdge.Transparent, alpha);
			GaussianBlur.BlurPArgb(pixels, stride, new Rectangle(0, 0, 50, 33), s, s, BlurEdge.Transparent);
			for (int y = 0; y < 33; y++)
			{
				for (int x = 0; x < 50; x++)
				{
					Assert.Equal(pixels[(y * stride) + (x * 4) + 3], alpha[(y * 50) + x]);
				}
			}
		}
	}

	[Fact]
	public void BlurIsTheSameOnEveryPath()
	{
		var random = new Random(83);
		foreach ((int w, int h) in new[] { (1, 1), (3, 70), (17, 9), (61, 37), (130, 45) })
		{
			foreach (float s in Deviations)
			{
				foreach (BlurEdge edge in new[] { BlurEdge.Transparent, BlurEdge.Duplicate })
				{
					byte[] pixels = RandomPremultiplied(random, w, h, out int stride);
					SimdPaths.AssertSame(
						() =>
						{
							byte[] p = (byte[])pixels.Clone();
							GaussianBlur.BlurPArgb(p, stride, new Rectangle(0, 0, w, h), s, s * 0.7f, edge);
							byte[] alpha = new byte[w * h];
							GaussianBlur.BlurAlpha(pixels, stride, new Rectangle(0, 0, w, h), s, s, edge, alpha);
							return p.Concat(alpha).ToArray();
						},
						$"blur {w}x{h} s {s} {edge}");
				}
			}
		}
	}

	[Fact]
	public void BlurIsThreeBoxesPerDirectionOverTheWholeArea()
	{
		// The sweep that runs the boxes line by line against the boxes one after the other over the whole area, the
		// columns first: the same bytes, for images smaller and larger than the windows and any edge.
		var random = new Random(97);
		foreach ((int w, int h) in new[] { (1, 1), (2, 90), (90, 2), (16, 64), (33, 50), (150, 40) })
		{
			foreach (float s in new[] { 2f, 5.3f, 17f, 18f, 60f })
			{
				foreach (BlurEdge edge in new[] { BlurEdge.Transparent, BlurEdge.Duplicate })
				{
					byte[] pixels = RandomPremultiplied(random, w, h, out int stride);
					int[] values = new int[w * h * 4];
					for (int i = 0; i < values.Length; i++)
					{
						values[i] = pixels[(i / (w * 4) * stride) + (i % (w * 4))] << 8;
					}

					(int Left, int Right)[] boxes = BlurPlan.Create(s).Boxes;
					long product = boxes.Aggregate(1L, (p, b) => p * (b.Left + b.Right + 1));
					bool once = product * 65280 <= int.MaxValue;
					foreach (bool vertical in new[] { true, false })
					{
						float scale = vertical ? 1f : 1f / 256;
						for (int i = 0; i < 3; i++)
						{
							(int left, int right) = boxes[i];
							float factor = once ? (i < 2 ? 0 : scale / product) : i < 2 ? 1f / (left + right + 1) : 1f / (left + right + 1) * scale;
							int[] next = new int[values.Length];
							if (vertical)
							{
								GaussianBlur.BoxColumns(values, w * 4, next, w * 4, h, w * 4, left, right, factor, edge);
							}
							else
							{
								for (int y = 0; y < h; y++)
								{
									GaussianBlur.BoxLine(values.AsSpan(y * w * 4, w * 4), next.AsSpan(y * w * 4, w * 4), w, 4, left, right, factor, edge);
								}
							}

							values = next;
						}
					}

					GaussianBlur.BlurPArgb(pixels, stride, new Rectangle(0, 0, w, h), s, s, edge);
					for (int i = 0; i < values.Length; i++)
					{
						int actual = pixels[(i / (w * 4) * stride) + (i % (w * 4))];
						Assert.True(values[i] == actual, $"{w}x{h} s {s} {edge}: value {i} is {actual}, not {values[i]}");
					}
				}
			}
		}
	}

	[Fact]
	public void SharedBoxPassesAreTheSameOnEveryPathAndSumTheWindow()
	{
		// The passes the SVG feGaussianBlur runs too: raw window sums (factor 0) and divided ones.
		var random = new Random(89);
		foreach (int channels in new[] { 1, 4 })
		{
			foreach (int n in new[] { 1, 2, 7, 33, 100 })
			{
				int[] line = Enumerable.Range(0, n * channels).Select(_ => random.Next(0, 65281)).ToArray();
				foreach ((int left, int right) in new[] { (0, 0), (1, 0), (3, 4), (40, 40) })
				{
					foreach (BlurEdge edge in new[] { BlurEdge.Transparent, BlurEdge.Duplicate })
					{
						foreach (float factor in new[] { 0f, 1f / (left + right + 1) })
						{
							int[] expected = WindowSums(line, n, channels, left, right, factor, edge);
							SimdPaths.AssertSame(
								() =>
								{
									int[] d = new int[n * channels];
									GaussianBlur.BoxLine(line, d, n, channels, left, right, factor, edge);
									Assert.Equal(expected, d);
									return d;
								},
								$"box line n {n} c {channels} ({left}, {right}) {edge} {factor}");

							// The same values as one column of rows, cols wide (the vertical pass).
							int cols = channels;
							SimdPaths.AssertSame(
								() =>
								{
									int[] d = new int[n * cols];
									GaussianBlur.BoxColumns(line, cols, d, cols, n, cols, left, right, factor, edge);
									Assert.Equal(expected, d);
									return d;
								},
								$"box columns n {n} c {channels} ({left}, {right}) {edge} {factor}");
						}
					}
				}
			}
		}
	}

	private static int[] WindowSums(int[] line, int n, int channels, int left, int right, float factor, BlurEdge edge)
	{
		int[] result = new int[line.Length];
		for (int i = 0; i < n; i++)
		{
			for (int c = 0; c < channels; c++)
			{
				int sum = 0;
				for (int j = i - left; j <= i + right; j++)
				{
					int k = j >= 0 && j < n ? j : edge == BlurEdge.Duplicate ? Math.Clamp(j, 0, n - 1) : -1;
					sum += k >= 0 ? line[(k * channels) + c] : 0;
				}

				result[(i * channels) + c] = factor != 0 ? (int)((sum * factor) + 0.5f) : sum;
			}
		}

		return result;
	}

	/// <summary>The blur in double precision: the same plan (boxes or sampled kernel), columns then rows.</summary>
	private static double[] Reference(byte[] pixels, int stride, int w, int h, float s, BlurEdge edge)
	{
		BlurPlan plan = BlurPlan.Create(s);
		double[] v = new double[w * h * 4];
		for (int y = 0; y < h; y++)
		{
			for (int i = 0; i < w * 4; i++)
			{
				v[(y * w * 4) + i] = pixels[(y * stride) + i];
			}
		}

		for (int x = 0; x < w; x++)
		{
			for (int c = 0; c < 4; c++)
			{
				double[] line = Enumerable.Range(0, h).Select(y => v[(((y * w) + x) * 4) + c]).ToArray();
				line = Line(line, plan, edge);
				for (int y = 0; y < h; y++)
				{
					v[(((y * w) + x) * 4) + c] = line[y];
				}
			}
		}

		for (int y = 0; y < h; y++)
		{
			for (int c = 0; c < 4; c++)
			{
				double[] line = Enumerable.Range(0, w).Select(x => v[(((y * w) + x) * 4) + c]).ToArray();
				line = Line(line, plan, edge);
				for (int x = 0; x < w; x++)
				{
					v[(((y * w) + x) * 4) + c] = line[x];
				}
			}
		}

		return v;

		static double[] Line(double[] a, BlurPlan plan, BlurEdge edge)
		{
			int n = a.Length;
			double At(double[] l, int j) => j >= 0 && j < n ? l[j] : edge == BlurEdge.Duplicate ? l[Math.Clamp(j, 0, n - 1)] : 0;
			if (plan.Kernel is { } k)
			{
				int r = k.Length / 2;
				return Enumerable.Range(0, n).Select(i => Enumerable.Range(-r, k.Length).Sum(t => At(a, i + t) * k[t + r]) / BlurPlan.KernelOne).ToArray();
			}

			foreach ((int left, int right) in plan.Boxes)
			{
				double[] src = a;
				a = Enumerable.Range(0, n).Select(i => Enumerable.Range(i - left, left + right + 1).Sum(j => At(src, j)) / (left + right + 1)).ToArray();
			}

			return a;
		}
	}

	private static byte[] RandomPremultiplied(Random random, int w, int h, out int stride)
	{
		stride = (w * 4) + 8;
		byte[] pixels = new byte[stride * h];
		for (int y = 0; y < h; y++)
		{
			for (int x = 0; x < w; x++)
			{
				int o = (y * stride) + (x * 4);
				int a = (x + y) % 5 == 0 ? 0 : (x * 7 + y) % 4 == 0 ? 255 : random.Next(256);
				pixels[o + 3] = (byte)a;
				for (int c = 0; c < 3; c++)
				{
					pixels[o + c] = (byte)random.Next(a + 1);
				}
			}
		}

		return pixels;
	}
}
