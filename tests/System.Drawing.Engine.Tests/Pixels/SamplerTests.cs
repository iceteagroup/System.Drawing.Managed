// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Numerics;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Engine.Tests.Pixels;

public class SamplerTests
{
	public static IEnumerable<object[]> AllModes() =>
		from m in new[] { 0, 1, 2, 3, 4, 5, 6, 7 } from h in new[] { false, true } select new object[] { m, h };

	[Theory]
	[MemberData(nameof(AllModes))]
	public void UnscaledDrawIsExactCopy(int mode, bool half)
	{
		PixelBuffer src = OperationsTests.Pattern(9, 7, PixelLayout.Format32bppArgb);
		ImageSampler s = new ImageSampler(src, new RectangleF(0, 0, 9, 7), Matrix3x2.CreateTranslation(-3, -2), (InterpolationKind)mode, half);
		uint[] row = new uint[9];
		for (int y = 0; y < 7; y++)
		{
			s.Sample(y + 2, 3, row);
			for (int x = 0; x < 9; x++)
			{
				Assert.Equal(ColorMath.Premultiply(PixelOperations.GetPixel(src, x, y)), row[x]);
			}
		}
	}

	[Fact]
	public void BilinearUpscaleHalfOffsetWithTileFlipXY()
	{
		// u = (x + 0.5) / 2 - 0.5 = -0.25, 0.25, 0.75, 1.25 over texels [0, 255]; mirrored edges.
		PixelBuffer src = Gray(0, 255);
		uint[] row = SampleRow(src, Matrix3x2.CreateScale(0.5f, 1), InterpolationKind.Bilinear, true, WrapModeKind.TileFlipXY, 4);
		Assert.Equal(new[] { Grey(0), Grey(64), Grey(191), Grey(255) }, row);
	}

	[Fact]
	public void BilinearUpscaleClampFadesEdgesToTransparent()
	{
		PixelBuffer src = Gray(0, 255);
		uint[] row = SampleRow(src, Matrix3x2.CreateScale(0.5f, 1), InterpolationKind.Bilinear, true, WrapModeKind.Clamp, 4);

		// Left: 0.25 of transparent + 0.75 of opaque black → alpha 191; right: 0.75 white + 0.25 transparent.
		Assert.Equal(new[] { 0xBF000000u, Grey(64), Grey(191), 0xBFBFBFBFu }, row);
	}

	[Fact]
	public void PixelOffsetNoneShiftsSamplesByAQuarterTexelAtTwoX()
	{
		// u = x / 2 = 0, 0.5, 1, 1.5.
		PixelBuffer src = Gray(0, 255);
		uint[] row = SampleRow(src, Matrix3x2.CreateScale(0.5f, 1), InterpolationKind.Bilinear, false, WrapModeKind.TileFlipXY, 4);
		Assert.Equal(new[] { Grey(0), Grey(128), Grey(255), Grey(255) }, row);
	}

	[Fact]
	public void NearestNeighbourReplicatesTexels()
	{
		PixelBuffer src = Gray(10, 20, 30);
		uint[] row = SampleRow(src, Matrix3x2.CreateScale(1 / 3f, 1), InterpolationKind.NearestNeighbor, true, WrapModeKind.Clamp, 9);
		Assert.Equal(new[] { 10, 10, 10, 20, 20, 20, 30, 30, 30 }.Select(v => Grey((uint)v)).ToArray(), row);
	}

	[Fact]
	public void BilinearDownscaleAveragesPairs()
	{
		// u = 2x + 0.5: midway between texels 2x and 2x + 1.
		PixelBuffer src = Gray(0, 255, 0, 255, 100, 200);
		uint[] row = SampleRow(src, Matrix3x2.CreateScale(2, 1), InterpolationKind.Bilinear, true, WrapModeKind.Clamp, 3);
		Assert.Equal(new[] { Grey(128), Grey(128), Grey(150) }, row);
	}

	[Fact]
	public void HighQualityBilinearPrefiltersWhenShrinking()
	{
		// Stripes 0, 0, 0, 255 shrunk 4x: plain bilinear hits only the 0 texels; the prefilter averages to 63.75.
		uint[] stripes = Enumerable.Range(0, 32).Select(i => i % 4 == 3 ? 255u : 0u).ToArray();
		PixelBuffer src = Gray(stripes);
		uint[] plain = SampleRow(src, Matrix3x2.CreateScale(4, 1), InterpolationKind.Bilinear, true, WrapModeKind.TileFlipXY, 8);
		uint[] hq = SampleRow(src, Matrix3x2.CreateScale(4, 1), InterpolationKind.HighQualityBilinear, true, WrapModeKind.TileFlipXY, 8);
		Assert.Equal(Grey(0), plain[3]);
		Assert.Equal(Grey(64), hq[3]);

		uint[] hqc = SampleRow(src, Matrix3x2.CreateScale(4, 1), InterpolationKind.HighQualityBicubic, true, WrapModeKind.TileFlipXY, 8);
		Assert.InRange((int)(hqc[3] & 0xFF), 58, 70);
	}

	[Fact]
	public void BicubicReproducesLinearRamps()
	{
		PixelBuffer src = Gray(Enumerable.Range(0, 12).Select(i => (uint)(i * 20)).ToArray());

		// u = (x + 0.5)/2 - 0.5 → at odd x, u = k + 0.25 / k + 0.75 … use 2x with offset none: u = x/2.
		uint[] row = SampleRow(src, Matrix3x2.CreateScale(0.5f, 1), InterpolationKind.Bicubic, false, WrapModeKind.TileFlipXY, 20);
		for (int x = 4; x < 18; x++)
		{
			Assert.Equal(Grey((uint)(x * 10)), row[x]);
		}
	}

	[Fact]
	public void FractionalSourceRectangleLimitsTheTexels()
	{
		PixelBuffer src = Gray(10, 20, 30, 40);

		// Source rect x 1.25..2.75 widens to texels 1 and 2; device x maps to source x + 1.
		ImageSampler s = new ImageSampler(src, new RectangleF(1.25f, 0, 1.5f, 1), Matrix3x2.CreateTranslation(1, 0), InterpolationKind.NearestNeighbor, true);
		uint[] row = new uint[4];
		s.Sample(0, -1, row);
		Assert.Equal(new[] { 0u, Grey(20), Grey(30), 0u }, row);

		ImageSampler t = new ImageSampler(src, new RectangleF(1.25f, 0, 1.5f, 1), Matrix3x2.CreateTranslation(1, 0), InterpolationKind.NearestNeighbor, true, WrapModeKind.Tile);
		t.Sample(0, -1, row);
		Assert.Equal(new[] { Grey(30), Grey(20), Grey(30), Grey(20) }, row);
	}

	[Fact]
	public void BorderColourIsUsedOutsideInClampMode()
	{
		PixelBuffer src = Gray(10);
		ImageSampler s = new ImageSampler(src, new RectangleF(0, 0, 1, 1), Matrix3x2.Identity, InterpolationKind.NearestNeighbor, true, WrapModeKind.Clamp, 0x80FF0000);
		uint[] row = new uint[2];
		s.Sample(0, 0, row);
		Assert.Equal(new[] { Grey(10), 0x80800000u }, row);
	}

	[Theory]
	[InlineData(1)]
	[InlineData(3)]
	[InlineData(5)]
	[InlineData(4)]
	public void RotatedSamplingMatchesRotateFlip(int interpolation)
	{
		PixelBuffer src = OperationsTests.Pattern(5, 3, PixelLayout.Format32bppPArgb);
		PixelOperations.Clear(src, 0); // keep the premultiplied data valid
		for (int i = 0; i < 15; i++)
		{
			PixelOperations.SetPixel(src, i % 5, i / 5, 0xFF000000u | (uint)(i * 0x0A0B0C));
		}

		PixelBuffer rotated = PixelOperations.RotateFlip(src, RotateFlipKind.Rotate90FlipNone);

		// Device (x, y) of the 3 x 5 result reads source (y, 2 - x) in texel centres: s = (y + o, 3 - (x + o)).
		Matrix3x2 m = new Matrix3x2(0, -1, 1, 0, 0, 3);
		ImageSampler s = new ImageSampler(src, new RectangleF(0, 0, 5, 3), m, (InterpolationKind)interpolation, true);
		uint[] row = new uint[3];
		for (int y = 0; y < 5; y++)
		{
			s.Sample(y, 0, row);
			for (int x = 0; x < 3; x++)
			{
				Assert.Equal(ColorMath.Premultiply(PixelOperations.GetPixel(rotated, x, y)), row[x]);
			}
		}
	}

	[Fact]
	public void PremultipliedSourceIsSampledWithoutCopyAndMatchesConvertedSource()
	{
		PixelBuffer argb = OperationsTests.Pattern(16, 16, PixelLayout.Format32bppArgb);
		PixelBuffer pargb = PixelOperations.ConvertTo(argb, PixelLayout.Format32bppPArgb);
		Matrix3x2 m = Matrix3x2.CreateScale(0.37f, 0.61f) * Matrix3x2.CreateTranslation(1.3f, 0.7f);
		foreach (InterpolationKind k in Enum.GetValues<InterpolationKind>())
		{
			ImageSampler a = new ImageSampler(argb, new RectangleF(0, 0, 16, 16), m, k, true);
			ImageSampler b = new ImageSampler(pargb, new RectangleF(0, 0, 16, 16), m, k, true);
			uint[] ra = new uint[40];
			uint[] rb = new uint[40];
			for (int y = 0; y < 30; y++)
			{
				a.Sample(y, -2, ra);
				b.Sample(y, -2, rb);
				Assert.Equal(ra, rb);
				AssertPremultiplied(ra);
			}
		}
	}

	[Fact]
	public void AxisAlignedAndGeneralKernelPathsAgree()
	{
		PixelBuffer src = OperationsTests.Pattern(20, 20, PixelLayout.Format32bppArgb);
		Matrix3x2 m = Matrix3x2.CreateScale(2.5f, 1.7f);
		Matrix3x2 tilted = m;
		tilted.M12 = 1e-7f; // forces the general path with a negligible shear

		foreach (InterpolationKind k in new[] { InterpolationKind.Bilinear, InterpolationKind.Bicubic, InterpolationKind.HighQualityBicubic, InterpolationKind.HighQualityBilinear })
		{
			ImageSampler a = new ImageSampler(src, new RectangleF(0, 0, 20, 20), m, k, true, WrapModeKind.TileFlipXY);
			ImageSampler b = new ImageSampler(src, new RectangleF(0, 0, 20, 20), tilted, k, true, WrapModeKind.TileFlipXY);
			uint[] ra = new uint[8];
			uint[] rb = new uint[8];
			for (int y = 0; y < 12; y++)
			{
				a.Sample(y, 0, ra);
				b.Sample(y, 0, rb);
				for (int i = 0; i < 8; i++)
				{
					Assert.True(ConversionTests.Near(ra[i], rb[i], 1), $"{k} ({i},{y}): {ra[i]:X8} vs {rb[i]:X8}");
				}
			}
		}
	}

	[Fact]
	public void ColourTransformIsAppliedToTexels()
	{
		PixelBuffer src = Gray(100, 200);
		ImageAttributesState attrs = new ImageAttributesState();
		attrs.SetThreshold(0.5f, ColorAdjustKind.Bitmap);
		ImageSampler s = new ImageSampler(src, new RectangleF(0, 0, 2, 1), Matrix3x2.Identity, InterpolationKind.NearestNeighbor, true, adjust: attrs.CreateTransform(ColorAdjustKind.Bitmap));
		uint[] row = new uint[2];
		s.Sample(0, 0, row);
		Assert.Equal(new[] { Grey(0), Grey(255) }, row);
	}

	[Fact]
	public void InvalidArgumentsThrow()
	{
		PixelBuffer src = Gray(1);
		Assert.Throws<ArgumentException>(() => new ImageSampler(src, new RectangleF(0, 0, 1, 1), new Matrix3x2(float.NaN, 0, 0, 1, 0, 0), InterpolationKind.Bilinear));
		Assert.Throws<ArgumentException>(() => new ImageSampler(src, new RectangleF(0, float.PositiveInfinity, 1, 1), Matrix3x2.Identity, InterpolationKind.Bilinear));
		Assert.Throws<ArgumentOutOfRangeException>(() => new ImageSampler(src, new RectangleF(0, 0, 1, 1), Matrix3x2.Identity, (InterpolationKind)(-1)));
		Assert.Throws<ArgumentOutOfRangeException>(() => new ImageSampler(src, new RectangleF(0, 0, 1, 1), Matrix3x2.Identity, InterpolationKind.Bilinear, wrap: (WrapModeKind)5));
	}

	[Fact]
	public void SourceRectangleOutsideImageSamplesBorder()
	{
		PixelBuffer src = Gray(1, 2);
		uint[] row = new uint[3];
		new ImageSampler(src, new RectangleF(5, 5, 2, 2), Matrix3x2.Identity, InterpolationKind.Bilinear).Sample(0, 0, row);
		Assert.Equal(new uint[3], row);
	}

	internal static void AssertPremultiplied(uint[] row)
	{
		foreach (uint c in row)
		{
			uint a = c >> 24;
			Assert.True(((c >> 16) & 0xFF) <= a && ((c >> 8) & 0xFF) <= a && (c & 0xFF) <= a, $"{c:X8} is not premultiplied");
		}
	}

	private static uint[] SampleRow(PixelBuffer src, Matrix3x2 m, InterpolationKind k, bool half, WrapModeKind wrap, int n)
	{
		ImageSampler s = new ImageSampler(src, new RectangleF(0, 0, src.Width, src.Height), m, k, half, wrap);
		uint[] row = new uint[n];
		s.Sample(0, 0, row);
		return row;
	}

	private static uint Grey(uint v) => 0xFF000000u | (v * 0x010101u);

	private static PixelBuffer Gray(params uint[] values)
	{
		PixelBuffer b = new PixelBuffer(values.Length, 1, PixelLayout.Format32bppArgb);
		Span<uint> row = MemoryMarshal.Cast<byte, uint>(b.Row(0));
		for (int i = 0; i < values.Length; i++)
		{
			row[i] = Grey(values[i]);
		}

		return b;
	}
}

public class ColorAdjustTests
{
	[Fact]
	public void ColorMatrixScalesAndTranslates()
	{
		ImageAttributesState s = new ImageAttributesState();
		float[] m = Identity();
		m[0] = 0.5f; // R × 0.5
		m[21] = 0.2f; // G + 0.2
		s.SetColorMatrix(m, ColorMatrixFlagKind.Default, ColorAdjustKind.Default);
		ColorTransform t = s.CreateTransform(ColorAdjustKind.Bitmap)!;

		// (200, 100, 50): R = 100, G = 100 + 51 = 151, B = 50.
		Assert.Equal(0xFF649732u, t.Apply(0xFFC86432));
	}

	[Fact]
	public void ColorMatrixMovesChannelsAndAlpha()
	{
		ImageAttributesState s = new ImageAttributesState();
		float[] m = new float[25];
		m[2] = 1; // R → B
		m[5] = 1; // G → R
		m[11] = 1; // B → G
		m[18] = 0.5f; // A × 0.5
		s.SetColorMatrix(m, ColorMatrixFlagKind.Default, ColorAdjustKind.Bitmap);
		Assert.Equal(0x80203010u, s.CreateTransform(ColorAdjustKind.Bitmap)!.Apply(0xFF102030));
	}

	[Fact]
	public void SkipGraysAndAltGrays()
	{
		float[] m = Identity();
		m[20] = 1; // R + 1
		float[] g = Identity();
		m[24] = 1;
		g[22] = -1; // B - 1
		ImageAttributesState s = new ImageAttributesState();
		s.SetColorMatrix(m, ColorMatrixFlagKind.SkipGrays, ColorAdjustKind.Bitmap);
		ColorTransform t = s.CreateTransform(ColorAdjustKind.Bitmap)!;
		Assert.Equal(0xFF808080u, t.Apply(0xFF808080));
		Assert.Equal(0xFFFF8081u, t.Apply(0xFF808081));

		s.SetColorMatrices(m, g, ColorMatrixFlagKind.AltGrays, ColorAdjustKind.Bitmap);
		t = s.CreateTransform(ColorAdjustKind.Bitmap)!;
		Assert.Equal(0xFF808000u, t.Apply(0xFF808080));
		Assert.Equal(0xFFFF8081u, t.Apply(0xFF808081));

		Assert.Throws<ArgumentException>(() => s.SetColorMatrix(m, ColorMatrixFlagKind.AltGrays, ColorAdjustKind.Bitmap));
		Assert.Throws<ArgumentException>(() => s.SetColorMatrix(new float[24], ColorMatrixFlagKind.Default, ColorAdjustKind.Bitmap));
		Assert.Throws<ArgumentException>(() => s.SetColorMatrix(m, (ColorMatrixFlagKind)3, ColorAdjustKind.Bitmap));
	}

	[Fact]
	public void GammaThresholdAndKey()
	{
		ImageAttributesState s = new ImageAttributesState();
		s.SetGamma(2, ColorAdjustKind.Bitmap);
		Assert.Equal(0x80404040u, s.CreateTransform(ColorAdjustKind.Bitmap)!.Apply(0x80808080)); // (128/255)² · 255 = 64.25

		// The documented example: threshold 0.7 on (230, 50, 220) → (255, 0, 255).
		s = new ImageAttributesState();
		s.SetThreshold(0.7f, ColorAdjustKind.Bitmap);
		Assert.Equal(0xFFFF00FFu, s.CreateTransform(ColorAdjustKind.Bitmap)!.Apply(0xFFE632DC));

		s = new ImageAttributesState();
		s.SetColorKey(0xFF000000, 0xFF646464, ColorAdjustKind.Bitmap);
		ColorTransform t = s.CreateTransform(ColorAdjustKind.Bitmap)!;
		Assert.Equal(0u, t.Apply(0xFF323232));
		Assert.Equal(0u, t.Apply(0x10646400)); // alpha is not compared
		Assert.Equal(0xFF656565u, t.Apply(0xFF656565));
		Assert.Throws<ArgumentException>(() => s.SetGamma(0, ColorAdjustKind.Bitmap));
	}

	[Fact]
	public void RemapAndOutputChannel()
	{
		ImageAttributesState s = new ImageAttributesState();
		s.SetRemapTable(new[] { (0xFFFF0000u, 0xFF0000FFu), (0xFFFF0000u, 0xFF00FF00u) }, ColorAdjustKind.Bitmap);
		ColorTransform t = s.CreateTransform(ColorAdjustKind.Bitmap)!;
		Assert.Equal(0xFF0000FFu, t.Apply(0xFFFF0000));
		Assert.Equal(0xFEFF0000u, t.Apply(0xFEFF0000));

		s = new ImageAttributesState();
		s.SetOutputChannel(ColorChannelKind.C, ColorAdjustKind.Bitmap);
		t = s.CreateTransform(ColorAdjustKind.Bitmap)!;
		Assert.Equal(0xFF000000u, t.Apply(0xFF00FFFF)); // full cyan → black
		Assert.Equal(0xFFFFFFFFu, t.Apply(0xFFFFFFFF));
		s.SetOutputChannel(ColorChannelKind.K, ColorAdjustKind.Bitmap);
		Assert.Equal(0x80404040u, s.CreateTransform(ColorAdjustKind.Bitmap)!.Apply(0x80404040)); // grey: K = 255 - 0x40
	}

	[Fact]
	public void CategoriesFallBackToDefault()
	{
		ImageAttributesState s = new ImageAttributesState();
		Assert.Null(s.CreateTransform(ColorAdjustKind.Bitmap));
		s.SetThreshold(0.5f, ColorAdjustKind.Default);
		Assert.Equal(0xFFFFFFFFu, s.CreateTransform(ColorAdjustKind.Bitmap)!.Apply(0xFFC0C0C0));
		Assert.NotNull(s.CreateTransform(ColorAdjustKind.Pen));

		// Once Bitmap has a setting of its own, none of the Default settings apply to it.
		s.SetGamma(1, ColorAdjustKind.Bitmap);
		Assert.Equal(0xFFC0C0C0u, s.CreateTransform(ColorAdjustKind.Bitmap)!.Apply(0xFFC0C0C0));

		s.SetNoOp(ColorAdjustKind.Brush);
		Assert.Null(s.CreateTransform(ColorAdjustKind.Brush));
		s.ClearNoOp(ColorAdjustKind.Brush);
		Assert.NotNull(s.CreateTransform(ColorAdjustKind.Brush));

		s.SetNoOp(ColorAdjustKind.Default);
		Assert.Null(s.CreateTransform(ColorAdjustKind.Text));
		Assert.Throws<ArgumentException>(() => s.SetGamma(1, (ColorAdjustKind)5));

		ImageAttributesState c = s.Clone();
		c.ClearNoOp(ColorAdjustKind.Default);
		Assert.NotNull(c.CreateTransform(ColorAdjustKind.Text));
		Assert.Null(s.CreateTransform(ColorAdjustKind.Text));
	}

	[Fact]
	public void PremultipliedSpansRoundTrip()
	{
		ImageAttributesState s = new ImageAttributesState();
		float[] m = Identity();
		m[0] = 0;
		s.SetColorMatrix(m, ColorMatrixFlagKind.Default, ColorAdjustKind.Bitmap);
		uint[] px = { 0x80808080, 0 };
		s.CreateTransform(ColorAdjustKind.Bitmap)!.ApplyPremultiplied(px);
		Assert.Equal(new[] { 0x80008080u, 0u }, px);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void VectorMatrixMatchesPerPixel(int flag)
	{
		Random r = new Random(flag);
		float[] m = Enumerable.Range(0, 25).Select(_ => (float)((r.NextDouble() * 2.4) - 1.2)).ToArray();
		float[] g = Enumerable.Range(0, 25).Select(_ => (float)((r.NextDouble() * 2.4) - 1.2)).ToArray();
		ImageAttributesState s = new ImageAttributesState();
		s.SetColorMatrices(m, g, (ColorMatrixFlagKind)flag, ColorAdjustKind.Bitmap);
		s.SetGamma(1.7f, ColorAdjustKind.Bitmap);
		ColorTransform t = s.CreateTransform(ColorAdjustKind.Bitmap)!;
		uint[] px = ConversionTests.RandomColors(1003, 9);
		for (int i = 0; i < px.Length; i += 5)
		{
			px[i] = (px[i] & 0xFF0000FF) | ((px[i] & 0xFF) * 0x010100); // greys
		}

		uint[] expected = px.Select(t.Apply).ToArray();
		t.Apply(px.AsSpan());
		Assert.Equal(expected, px);
	}

	[Fact]
	public void NonFiniteMatrixEntriesClamp()
	{
		ImageAttributesState s = new ImageAttributesState();
		float[] m = Identity();
		m[0] = float.NaN;
		m[6] = float.PositiveInfinity;
		m[12] = float.NegativeInfinity;
		s.SetColorMatrix(m, ColorMatrixFlagKind.Default, ColorAdjustKind.Bitmap);
		Assert.Equal(0xFF00FF00u, s.CreateTransform(ColorAdjustKind.Bitmap)!.Apply(0xFF808080));
	}

	[Fact]
	public void WrapModeIsValidated()
	{
		ImageAttributesState s = new ImageAttributesState();
		Assert.Equal(WrapModeKind.Clamp, s.WrapMode);
		s.SetWrapMode(WrapModeKind.TileFlipXY, 0xFF00FF00);
		Assert.Equal((WrapModeKind.TileFlipXY, 0xFF00FF00u), (s.WrapMode, s.BorderColor));
		Assert.Throws<ArgumentException>(() => s.SetWrapMode((WrapModeKind)9));
	}

	internal static float[] Identity()
	{
		float[] m = new float[25];
		for (int i = 0; i < 25; i += 6)
		{
			m[i] = 1;
		}

		return m;
	}
}
