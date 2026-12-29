// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using System.Numerics;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Engine.Tests.Pixels;

/// <summary>The pixel and PNG kernels give the same bytes on every path: native (x86), 128-bit (ARM64) and scalar.</summary>
[Collection(SimdPathCollection.Name)]
public class PixelSimdPathTests
{
	private static readonly int[] Lengths = { 1, 3, 4, 5, 7, 8, 9, 15, 16, 17, 31, 32, 33, 47, 48, 63, 64, 65, 100, 257 };

	[Fact]
	public void PngUnfilterIsTheSameOnEveryPath()
	{
		var random = new Random(21);
		for (int bpp = 1; bpp <= 8; bpp++)
		{
			foreach (int n in Lengths)
			{
				byte[] row = Random(random, n);
				byte[] previous = Random(random, n);
				for (int filter = 0; filter <= 4; filter++)
				{
					SimdPaths.AssertSame(
						() =>
						{
							byte[] r = (byte[])row.Clone();
							PngFilters.Unfilter(filter, r, previous, bpp);
							return r;
						},
						$"unfilter {filter} bpp {bpp} n {n}");
				}
			}
		}
	}

	[Fact]
	public void PngFilterIsTheSameOnEveryPath()
	{
		var random = new Random(22);
		for (int bpp = 1; bpp <= 8; bpp++)
		{
			foreach (int n in Lengths)
			{
				byte[] row = Random(random, n + PngFilters.Padding);
				byte[] previous = Random(random, n + PngFilters.Padding);
				row.AsSpan(0, PngFilters.Padding).Clear();
				previous.AsSpan(0, PngFilters.Padding).Clear();
				SimdPaths.AssertSame(
					() =>
					{
						byte[] outputs = new byte[4 * n];
						long[] sums = new long[5];
						PngFilters.FilterAll(row, previous, bpp, outputs, sums);
						return outputs.Select(b => (long)b).Concat(sums).ToArray();
					},
					$"filter all bpp {bpp} n {n}");
				for (int filter = 0; filter <= 4; filter++)
				{
					SimdPaths.AssertSame(
						() =>
						{
							byte[] output = new byte[n];
							PngFilters.Filter(filter, row.AsSpan(PngFilters.Padding), previous.AsSpan(PngFilters.Padding), bpp, output);
							return output;
						},
						$"filter {filter} bpp {bpp} n {n}");
				}
			}
		}
	}

	[Fact]
	public void ChannelSwapIsTheSameOnEveryPath()
	{
		var random = new Random(23);
		foreach (int count in Lengths)
		{
			byte[] source = Random(random, count * 4);
			SimdPaths.AssertSame(
				() =>
				{
					byte[] d = new byte[count * 3];
					ChannelSwap.Swap24(source, d, count);
					return d;
				},
				$"swap24 {count}");
			SimdPaths.AssertSame(
				() =>
				{
					byte[] d = new byte[count * 4];
					ChannelSwap.Swap32(source, d, count);
					return d;
				},
				$"swap32 {count}");
		}
	}

	[Fact]
	public void PremultiplyAndUnpremultiplyAreTheSameOnEveryPath()
	{
		var random = new Random(24);
		foreach (int n in Lengths.Append(1000))
		{
			uint[] colours = Colours(random, n);
			SimdPaths.AssertSame(
				() =>
				{
					uint[] d = new uint[n];
					PixelConverter.Premultiply(colours, d);
					return d;
				},
				$"premultiply {n}");
			uint[] premultiplied = colours.Select(c => PixelMath.Premultiply(c)).ToArray();
			SimdPaths.AssertSame(
				() =>
				{
					uint[] d = new uint[n];
					PixelConverter.Unpremultiply(premultiplied, d);
					return d;
				},
				$"unpremultiply {n}");
		}

		// Every alpha with every channel value.
		uint[] all = new uint[256 * 256];
		for (int a = 0; a < 256; a++)
		{
			for (int c = 0; c < 256; c++)
			{
				uint v = (uint)Math.Min(c, a);
				all[(a * 256) + c] = ((uint)a << 24) | (v << 16) | ((uint)(a - v) << 8) | (v / 2);
			}
		}

		SimdPaths.AssertSame(
			() =>
			{
				uint[] d = new uint[all.Length];
				PixelConverter.Unpremultiply(all, d);
				return d;
			},
			"unpremultiply all");
	}

	[Fact]
	public void LayoutConversionsAreTheSameOnEveryPath()
	{
		var random = new Random(25);
		foreach (int n in Lengths)
		{
			byte[] rgb = Random(random, (n * 4) + 4);
			uint[] colours = Colours(random, n);
			foreach (PixelLayout layout in new[] { PixelLayout.Format24bppRgb, PixelLayout.Format32bppRgb, PixelLayout.Format32bppArgb, PixelLayout.Format32bppPArgb })
			{
				SimdPaths.AssertSame(
					() =>
					{
						uint[] d = new uint[n];
						PixelConverter.ToArgb(layout, rgb, 0, default, d);
						return d;
					},
					$"to argb {layout} {n}");
				SimdPaths.AssertSame(
					() =>
					{
						byte[] d = new byte[(n * 4) + 4];
						PixelConverter.FromArgb(colours, layout, d, 0, null);
						return d;
					},
					$"from argb {layout} {n}");
			}
		}
	}

	[Fact]
	public void BlendingIsTheSameOnEveryPath()
	{
		var random = new Random(26);
		foreach (int n in Lengths)
		{
			uint[] destination = Colours(random, n).Select(c => PixelMath.Premultiply(c)).ToArray();
			uint[] source = Colours(random, n).Select(c => PixelMath.Premultiply(c)).ToArray();
			uint add = PixelMath.Premultiply(0x80406080u);
			SimdPaths.AssertSame(
				() =>
				{
					uint[] d = (uint[])destination.Clone();
					PixelMath.AddScaled(d, add, 255 - (add >> 24));
					return d;
				},
				$"add scaled {n}");
			SimdPaths.AssertSame(
				() =>
				{
					uint[] d = (uint[])destination.Clone();
					PixelMath.Over(d, source);
					return d;
				},
				$"over {n}");
		}
	}

	[Fact]
	public void SolidRunsOverStraightPixelsAreTheSameOnEveryPath()
	{
		var random = new Random(27);
		const int Width = 67;
		var canvas = new PixelBuffer(Width, 8, PixelLayout.Format32bppArgb);
		for (int y = 0; y < canvas.Height; y++)
		{
			Span<uint> row = MemoryMarshal.Cast<byte, uint>(canvas.Row(y));
			for (int x = 0; x < Width; x++)
			{
				// Mostly opaque rows, some with translucent pixels.
				row[x] = y % 3 == 2 && random.Next(4) == 0 ? (uint)random.NextInt64(0, 1L << 32) : 0xFF000000u | (uint)random.Next(1 << 24);
			}
		}

		byte[] initial = SimdPaths.Bytes(canvas);
		foreach (uint colour in new[] { 0x80FF4020u, 0xFF102030u, 0x01FFFFFFu })
		{
			foreach (IPaintSource? paint in new IPaintSource?[] { null, new SolidPaint(colour) })
			{
				SimdPaths.AssertSame(
					() =>
					{
						var target = new PixelBuffer(Width, 8, PixelLayout.Format32bppArgb);
						for (int y = 0; y < target.Height; y++)
						{
							initial.AsSpan(y * Width * 4, Width * 4).CopyTo(target.Row(y));
						}

						var compositor = new Compositor(target);
						if (paint is null)
						{
							compositor.SetSource(colour);
						}
						else
						{
							compositor.SetSource(paint);
						}

						for (int y = 0; y < target.Height; y++)
						{
							compositor.BlendRun(y, y, Width - (2 * y), (byte)(255 - (y * 20)));
						}

						return SimdPaths.Bytes(target);
					},
					$"solid run {colour:X8} {(paint is null ? "colour" : "paint")}");
			}
		}
	}

	[Fact]
	public void BilinearSamplingIsTheSameOnEveryPath()
	{
		var random = new Random(28);
		var texture = new PixelBuffer(53, 41, PixelLayout.Format32bppArgb);
		for (int y = 0; y < texture.Height; y++)
		{
			random.NextBytes(texture.Row(y));
		}

		// Rotations, and axis-aligned scales (the separable resampler: enlarging, reducing, reducing through boxes).
		var transforms = new List<(string Name, Matrix3x2 DeviceToSource)>();
		foreach (float angle in new[] { 0f, 0.3f, 1.1f })
		{
			transforms.Add(($"rotation {angle}", Matrix3x2.CreateRotation(angle, new Vector2(26, 20)) * Matrix3x2.CreateScale(0.77f, 0.81f)));
		}

		foreach (float scale in new[] { 0.37f, 1.9f, 3.3f })
		{
			transforms.Add(($"scale {scale}", Matrix3x2.CreateScale(scale, scale * 0.9f) * Matrix3x2.CreateTranslation(0.3f, 0.6f)));
		}

		foreach ((string angle, Matrix3x2 deviceToSource) in transforms)
		{
			foreach (InterpolationKind kind in new[] { InterpolationKind.Default, InterpolationKind.LowQuality, InterpolationKind.HighQuality, InterpolationKind.Bilinear, InterpolationKind.Bicubic, InterpolationKind.NearestNeighbor, InterpolationKind.HighQualityBilinear, InterpolationKind.HighQualityBicubic })
			{
				SimdPaths.AssertSame(
					() =>
					{
						using var sampler = new ImageSampler(texture, new RectangleF(0, 0, 53, 41), deviceToSource, kind);
						uint[] result = new uint[70 * 50];
						for (int y = 0; y < 50; y++)
						{
							sampler.GetSpan(0, y, result.AsSpan(y * 70, 70));
						}

						return result;
					},
					$"sample {kind} {angle}");
			}
		}
	}

	[Fact]
	public void RotatedBicubicSamplingIsTheSameOnEveryPath()
	{
		// Unreduced (scales around 1 after rounding included), so that most pixels have their 4 × 4 taps inside; with
		// whole texel positions, a source rectangle inside the image, and every wrap mode at the edges.
		var random = new Random(41);
		foreach (PixelLayout layout in new[] { PixelLayout.Format32bppPArgb, PixelLayout.Format24bppRgb })
		{
			var texture = new PixelBuffer(47, 38, layout);
			for (int y = 0; y < texture.Height; y++)
			{
				Span<byte> row = texture.Row(y);
				random.NextBytes(row);
				for (int x = 3; layout == PixelLayout.Format32bppPArgb && x < row.Length; x += 4)
				{
					row[x] = Math.Max(row[x], Math.Max(row[x - 1], Math.Max(row[x - 2], row[x - 3])));
				}
			}

			foreach (Matrix3x2 deviceToSource in new[]
			{
				Matrix3x2.CreateRotation(0.12f, new Vector2(23, 19)),
				Matrix3x2.CreateRotation(2.5f, new Vector2(23, 19)) * Matrix3x2.CreateScale(0.4f, 0.7f),
				Matrix3x2.CreateRotation(0.8f, new Vector2(23, 19)) * Matrix3x2.CreateScale(1.04f, 1.2f),
				new Matrix3x2(0, 1, 1, 0, 3, -2),
				new Matrix3x2(1, 0.25f, 0.5f, 1, 0, 0),
			})
			{
				foreach (InterpolationKind kind in new[] { InterpolationKind.Bicubic, InterpolationKind.HighQualityBicubic })
				{
					foreach (WrapModeKind wrap in new[] { WrapModeKind.Clamp, WrapModeKind.Tile, WrapModeKind.TileFlipXY })
					{
						SimdPaths.AssertSame(
							() =>
							{
								using var sampler = new ImageSampler(texture, new RectangleF(2, 1, 43, 36), deviceToSource, kind, halfPixelOffset: wrap == WrapModeKind.Tile, wrap: wrap, borderColor: 0x80204060);
								uint[] result = new uint[70 * 60];
								for (int y = 0; y < 60; y++)
								{
									sampler.GetSpan(-12, y - 10, result.AsSpan(y * 70, 70));
								}

								return result;
							},
							$"{layout} {kind} {wrap} {deviceToSource}");
					}
				}
			}
		}
	}

	[Fact]
	public void ColourMatrixIsTheSameOnEveryPath()
	{
		var random = new Random(29);
		float[] matrix =
		{
			0.9f, 0.1f, 0.2f, 0f, 0f,
			0.05f, 0.7f, 0.1f, 0f, 0f,
			0.3f, 0.2f, 1.2f, 0f, 0f,
			0f, 0f, 0f, 0.8f, 0f,
			0.02f, -0.1f, 0.05f, 0.1f, 1f,
		};
		float[] grey = { 0.5f, 0f, 0f, 0f, 0f, 0f, 0.5f, 0f, 0f, 0f, 0f, 0f, 0.5f, 0f, 0f, 0f, 0f, 0f, 1f, 0f, 0.1f, 0.1f, 0.1f, 0f, 1f };
		uint[] colours = Colours(random, 301);
		for (int i = 0; i < colours.Length; i += 3)
		{
			uint g = colours[i] & 0xFF;
			colours[i] = (colours[i] & 0xFF000000u) | (g * 0x010101u);
		}

		foreach (ColorMatrixFlagKind flag in new[] { ColorMatrixFlagKind.Default, ColorMatrixFlagKind.SkipGrays, ColorMatrixFlagKind.AltGrays })
		{
			var state = new ImageAttributesState();
			if (flag == ColorMatrixFlagKind.AltGrays)
			{
				state.SetColorMatrices(matrix, grey, flag, ColorAdjustKind.Bitmap);
			}
			else
			{
				state.SetColorMatrix(matrix, flag, ColorAdjustKind.Bitmap);
			}

			ColorTransform transform = state.CreateTransform(ColorAdjustKind.Bitmap)!;
			SimdPaths.AssertSame(
				() =>
				{
					uint[] d = (uint[])colours.Clone();
					transform.Apply(d);
					return d;
				},
				$"colour matrix {flag}");
		}
	}

	[Fact]
	public void OpacityAndDiagonalMatricesAreTheSameOnEveryPathAndMatchTheFloatEvaluation()
	{
		// The opacity matrix (alpha only) has its own vector kernel, of basic operations (Mono runs it); every diagonal
		// matrix uses tables in the scalar path. Both must give the bytes of the float evaluation of the matrix.
		var random = new Random(31);
		uint[] colours = Colours(random, 517);
		float[][] matrices =
		{
			Diagonal(1, 1, 1, 0.6f),
			Diagonal(1, 1, 1, 0.85f),
			Diagonal(1, 1, 1, 1.7f),
			Diagonal(1, 1, 1, -0.3f),
			Diagonal(1, 1, 1, 0f),
			Diagonal(1, 1, 1, 1e30f),
			Diagonal(1, 1, 1, 1e-30f),
			Diagonal(1, 1, 1, 1f / 3),
			Diagonal(0.5f, 1.2f, 0.9f, 0.8f, 0.1f, -0.2f, 0.05f, -0.05f),
			Diagonal(1, 1, 1, 0.5f, 0, 0, 0, 0.25f),
		};

		foreach (float[] matrix in matrices)
		{
			var state = new ImageAttributesState();
			state.SetColorMatrix(matrix, ColorMatrixFlagKind.Default, ColorAdjustKind.Bitmap);
			ColorTransform transform = state.CreateTransform(ColorAdjustKind.Bitmap)!;
			uint[] expected = colours.Select(c => FloatMatrix(c, matrix)).ToArray();
			string what = "matrix " + string.Join(",", matrix);
			foreach (int n in Lengths.Append(colours.Length))
			{
				SimdPaths.AssertSame(
					() =>
					{
						uint[] d = colours.AsSpan(0, n).ToArray();
						transform.Apply(d);
						Assert.Equal(expected.AsSpan(0, n).ToArray(), d);
						return d;
					},
					$"{what} n {n}");
			}

			// One colour at a time (the per-pixel form of palettes and colour keys) and premultiplied spans.
			Assert.Equal(expected, colours.Select(transform.Apply).ToArray());
			uint[] premultiplied = colours.Select(ColorMath.Premultiply).ToArray();
			uint[] expectedPremultiplied = premultiplied.Select(c => ColorMath.Premultiply(FloatMatrix(ColorMath.Unpremultiply(c), matrix))).ToArray();
			SimdPaths.AssertSame(
				() =>
				{
					uint[] d = (uint[])premultiplied.Clone();
					transform.ApplyPremultiplied(d);
					Assert.Equal(expectedPremultiplied, d);
					return d;
				},
				$"{what} premultiplied");
		}

		static float[] Diagonal(float r, float g, float b, float a, float tr = 0, float tg = 0, float tb = 0, float ta = 0) =>
			new[] { r, 0, 0, 0, 0, 0, g, 0, 0, 0, 0, 0, b, 0, 0, 0, 0, 0, a, 0, tr, tg, tb, ta, 1 };
	}

	[Fact]
	public void AdjustedRowConversionIsTheSameOnEveryPath()
	{
		// The texels of a colour-adjusted DrawImage at whole pixels: convert, adjust, premultiply.
		var random = new Random(37);
		var state = new ImageAttributesState();
		state.SetColorMatrix(new[] { 1f, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0.6f, 0, 0, 0, 0, 0, 1 }, ColorMatrixFlagKind.Default, ColorAdjustKind.Bitmap);
		ColorTransform transform = state.CreateTransform(ColorAdjustKind.Bitmap)!;
		foreach (PixelLayout layout in new[] { PixelLayout.Format32bppPArgb, PixelLayout.Format32bppArgb, PixelLayout.Format24bppRgb, PixelLayout.Format32bppRgb })
		{
			foreach (int n in Lengths)
			{
				var buffer = new PixelBuffer(n + 3, 1, layout);
				random.NextBytes(buffer.Row(0));
				if (layout == PixelLayout.Format32bppPArgb)
				{
					Span<uint> px = MemoryMarshal.Cast<byte, uint>(buffer.Row(0));
					for (int i = 0; i < px.Length; i++)
					{
						px[i] = ColorMath.Premultiply(px[i]);
					}
				}

				uint[] expected = new uint[n];
				PixelConverter.ToArgb(layout, buffer.Row(0), 3, default, expected);
				for (int i = 0; i < n; i++)
				{
					expected[i] = ColorMath.Premultiply(FloatMatrix(expected[i], new[] { 1f, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0.6f, 0, 0, 0, 0, 0, 1 }));
				}

				SimdPaths.AssertSame(
					() =>
					{
						uint[] d = new uint[n];
						transform.ToAdjustedPArgb(layout, buffer.Row(0), 3, default, d);
						Assert.Equal(expected, d);
						return d;
					},
					$"adjusted row {layout} n {n}");
			}
		}
	}

	[Fact]
	public void OpacityOfPremultipliedRowsIsTheSameAsStepByStep()
	{
		// A layer drawn with an opacity: opaque, transparent and other pixels in stretches of any length.
		var random = new Random(38);
		foreach (float opacity in new[] { 0f, 0.003f, 0.25f, 0.6f, 0.85f, 1f, 1.5f })
		{
			float[] matrix = { 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, opacity, 0, 0, 0, 0, 0, 1 };
			var state = new ImageAttributesState();
			state.SetColorMatrix(matrix, ColorMatrixFlagKind.Default, ColorAdjustKind.Bitmap);
			if (state.CreateTransform(ColorAdjustKind.Bitmap) is not { } transform)
			{
				continue;
			}

			var buffer = new PixelBuffer(1003, 1, PixelLayout.Format32bppPArgb);
			Span<uint> px = MemoryMarshal.Cast<byte, uint>(buffer.Row(0));
			for (int i = 0; i < px.Length;)
			{
				int kind = random.Next(3);
				for (int n = random.Next(1, 90); n > 0 && i < px.Length; n--, i++)
				{
					uint c = (uint)random.NextInt64(0, 1L << 32);
					px[i] = kind == 0 ? 0 : kind == 1 ? c | 0xFF000000u : ColorMath.Premultiply(c);
				}
			}

			uint[] expected = px.Slice(3).ToArray().Select(c => ColorMath.Premultiply(FloatMatrix(ColorMath.Unpremultiply(c), matrix))).ToArray();
			SimdPaths.AssertSame(
				() =>
				{
					uint[] d = new uint[expected.Length];
					transform.ToAdjustedPArgb(PixelLayout.Format32bppPArgb, buffer.Row(0), 3, default, d);
					Assert.Equal(expected, d);
					return d;
				},
				$"opacity {opacity}");

			// Blended in one pass: the same as scaling and then blending.
			uint[] background = expected.Select(_ => ColorMath.Premultiply((uint)random.NextInt64(0, 1L << 32))).ToArray();
			uint[] over = (uint[])background.Clone();
			for (int i = 0; i < over.Length; i++)
			{
				over[i] = System.Drawing.Engine.Raster.PixelMath.Over(over[i], expected[i]);
			}

			SimdPaths.AssertSame(
				() =>
				{
					uint[] d = (uint[])background.Clone();
					if (!transform.TryBlendPremultiplied(MemoryMarshal.Cast<byte, uint>(buffer.Row(0)).Slice(3), d))
					{
						System.Drawing.Engine.Raster.PixelMath.Over(d, expected);
					}

					Assert.Equal(over, d);
					return d;
				},
				$"blended with opacity {opacity}");
		}
	}

	/// <summary>The colour matrix on one straight colour in single precision, term by term (the reference).</summary>
	private static uint FloatMatrix(uint c, float[] m)
	{
		float vr = (c >> 16) & 0xFF, vg = (c >> 8) & 0xFF, vb = c & 0xFF, va = c >> 24;
		float r = (vr * m[0]) + (vg * m[5]) + (vb * m[10]) + (va * m[15]) + (m[20] * 255f);
		float g = (vr * m[1]) + (vg * m[6]) + (vb * m[11]) + (va * m[16]) + (m[21] * 255f);
		float b = (vr * m[2]) + (vg * m[7]) + (vb * m[12]) + (va * m[17]) + (m[22] * 255f);
		float a = (vr * m[3]) + (vg * m[8]) + (vb * m[13]) + (va * m[18]) + (m[23] * 255f);
		return (To8(a) << 24) | (To8(r) << 16) | (To8(g) << 8) | To8(b);

		static uint To8(float f) => !(f > 0) ? 0 : f >= 255 ? 255u : (uint)(int)(f + 0.5f);
	}

	private static byte[] Random(Random random, int n)
	{
		byte[] result = new byte[n];
		random.NextBytes(result);
		return result;
	}

	private static uint[] Colours(Random random, int n)
	{
		uint[] result = new uint[n];
		for (int i = 0; i < n; i++)
		{
			uint c = (uint)random.NextInt64(0, 1L << 32);
			result[i] = (i % 5) switch
			{
				0 => c | 0xFF000000u,
				1 => c & 0x00FFFFFFu,
				_ => c,
			};
		}

		return result;
	}
}
