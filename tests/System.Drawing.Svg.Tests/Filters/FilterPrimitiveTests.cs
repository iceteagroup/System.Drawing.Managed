// Copyright (c) Ice Tea Group LLC.

using System.Numerics;
using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Styling;
using Xunit;

namespace System.Drawing.Svg.Tests.Filters;

public class FilterPrimitiveTests
{
	private const float Tolerance = 1e-4f;

	[Fact]
	public void FloodUsesFloodColorAndOpacity()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(2, 2);
		SvgElement flood = h.Add(filter, "feFlood");
		flood.Style = FilterTestHelper.Srgb with { FloodColor = Color.FromArgb(255, 255, 0, 0), FloodOpacity = 0.5f };
		SvgPixelBuffer result = Apply(h, filter, new SvgPixelBuffer(2, 2));
		AssertPixel((0.5f, 0f, 0f, 0.5f), FilterTestHelper.Get(result, 1, 1));
	}

	[Fact]
	public void FloodInLinearRgbRoundTripsToTheSameColor()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(1, 1);
		SvgElement flood = h.Add(filter, "feFlood", ("result", "f"));
		flood.Style = ComputedStyle.Initial with { FloodColor = Color.FromArgb(255, 128, 64, 200) };

		// A linearRGB merge converts the flood to linear and the result back to sRGB.
		SvgElement merge = h.Add(filter, "feMerge");
		merge.Style = ComputedStyle.Initial;
		h.Add(merge, "feMergeNode", ("in", "f"));
		SvgPixelBuffer result = Apply(h, filter, new SvgPixelBuffer(1, 1));
		AssertPixel((128 / 255f, 64 / 255f, 200 / 255f, 1f), FilterTestHelper.Get(result, 0, 0));
	}

	[Fact]
	public void OffsetShiftsByWholePixels()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(8, 8);
		h.Add(filter, "feOffset", ("dx", "3"), ("dy", "-2"));
		SvgPixelBuffer source = new(8, 8);
		FilterTestHelper.Set(source, 2, 4, 0.2f, 0.4f, 0.6f, 0.8f);
		SvgPixelBuffer result = Apply(h, filter, source);
		AssertPixel((0.2f, 0.4f, 0.6f, 0.8f), FilterTestHelper.Get(result, 5, 2));
		Assert.Equal(0.8f, FilterTestHelper.SumAlpha(result), 4);
	}

	[Fact]
	public void OffsetIsScaledToDevicePixels()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(4, 4);
		h.Add(filter, "feOffset", ("dx", "1"), ("dy", "1"));
		SvgPixelBuffer source = new(8, 8);
		FilterTestHelper.Set(source, 1, 1, 1f, 1f, 1f, 1f);
		SvgPixelBuffer result = Apply(h, filter, source, Matrix3x2.CreateScale(2f));
		Assert.Equal(1f, FilterTestHelper.Get(result, 3, 3).A);
	}

	[Fact]
	public void FractionalOffsetInterpolates()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(4, 1);
		h.Add(filter, "feOffset", ("dx", "0.5"));
		SvgPixelBuffer source = new(4, 1);
		FilterTestHelper.Set(source, 1, 0, 1f, 1f, 1f, 1f);
		SvgPixelBuffer result = Apply(h, filter, source);
		Assert.Equal(0.5f, FilterTestHelper.Get(result, 1, 0).A, 4);
		Assert.Equal(0.5f, FilterTestHelper.Get(result, 2, 0).A, 4);
		Assert.Equal(1f, FilterTestHelper.SumAlpha(result), 4);
	}

	[Theory]
	[InlineData("1")]
	[InlineData("3")]
	[InlineData("1.5 4")]
	public void BlurPreservesTotalAlphaAndIsSymmetric(string deviation)
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(64, 64);
		h.Add(filter, "feGaussianBlur", ("stdDeviation", deviation));
		SvgPixelBuffer source = new(64, 64);
		FilterTestHelper.FillRect(source, new Rectangle(30, 30, 4, 4), 1f, 0.5f, 0f, 1f);
		SvgPixelBuffer result = Apply(h, filter, source);
		Assert.Equal(16f, FilterTestHelper.SumAlpha(result), 2);
		Assert.Equal(FilterTestHelper.Get(result, 25, 31).A, FilterTestHelper.Get(result, 38, 31).A, 4);
		Assert.Equal(FilterTestHelper.Get(result, 31, 25).A, FilterTestHelper.Get(result, 31, 38).A, 4);
		Assert.True(FilterTestHelper.Get(result, 31, 31).A < 1f);
		Assert.True(FilterTestHelper.Get(result, 27, 31).A > 0f);

		// Colors stay proportional to alpha (premultiplied, same straight color).
		var p = FilterTestHelper.Get(result, 28, 31);
		Assert.Equal(p.A * 0.5f, p.G, 4);
	}

	[Fact]
	public void SmallBlurMatchesGaussianKernel()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(21, 1);
		h.Add(filter, "feGaussianBlur", ("stdDeviation", "1 0"));
		SvgPixelBuffer source = new(21, 1);
		FilterTestHelper.Set(source, 10, 0, 0f, 0f, 0f, 1f);
		SvgPixelBuffer result = Apply(h, filter, source);
		double norm = 0;
		for (int i = -3; i <= 3; i++)
		{
			norm += Math.Exp(-(i * i) / 2.0);
		}

		Assert.Equal(1.0 / norm, FilterTestHelper.Get(result, 10, 0).A, 4);
		Assert.Equal(Math.Exp(-0.5) / norm, FilterTestHelper.Get(result, 11, 0).A, 4);
		Assert.Equal(0f, FilterTestHelper.Get(result, 14, 0).A);
	}

	[Fact]
	public void LargeBlurUsesThreeBoxes()
	{
		// s = 2 → d = floor(2 · 3 · sqrt(2π) / 4 + 0.5) = 4 (even): boxes of 4, 4 and 5 → support of 11 pixels.
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(41, 1);
		h.Add(filter, "feGaussianBlur", ("stdDeviation", "2 0"));
		SvgPixelBuffer source = new(41, 1);
		FilterTestHelper.Set(source, 20, 0, 0f, 0f, 0f, 1f);
		SvgPixelBuffer result = Apply(h, filter, source);
		Assert.True(FilterTestHelper.Get(result, 15, 0).A > 0f);
		Assert.True(FilterTestHelper.Get(result, 25, 0).A > 0f);
		Assert.Equal(0f, FilterTestHelper.Get(result, 14, 0).A, 6);
		Assert.Equal(0f, FilterTestHelper.Get(result, 26, 0).A, 6);
		Assert.Equal(1f, FilterTestHelper.SumAlpha(result), 4);

		// Convolution of boxes [-2..1] * [-1..2] * [-2..2]: the centre weight is (2+3+4+3+2) / (4·4·5) = 14/80.
		Assert.Equal(14f / 80f, FilterTestHelper.Get(result, 20, 0).A, 4);
	}

	[Fact]
	public void BlurInOneDirectionOnly()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(9, 9);
		h.Add(filter, "feGaussianBlur", ("stdDeviation", "0 1"));
		SvgPixelBuffer source = new(9, 9);
		FilterTestHelper.Set(source, 4, 4, 0f, 0f, 0f, 1f);
		SvgPixelBuffer result = Apply(h, filter, source);
		Assert.Equal(0f, FilterTestHelper.Get(result, 3, 4).A);
		Assert.True(FilterTestHelper.Get(result, 4, 3).A > 0f);
	}

	[Fact]
	public void ZeroOrNegativeDeviationPassesTheInputThrough()
	{
		foreach (string deviation in new[] { "0", "-1", "0 0" })
		{
			var h = new FilterTestHelper();
			SvgElement filter = h.FullFilter(3, 3);
			h.Add(filter, "feGaussianBlur", ("stdDeviation", deviation));
			SvgPixelBuffer source = new(3, 3);
			FilterTestHelper.Set(source, 1, 1, 0.5f, 0f, 0f, 0.5f);
			SvgPixelBuffer result = Apply(h, filter, source);
			Assert.Equal(source.Data, result.Data);
		}
	}

	[Fact]
	public void BlurDeviationIsLimited()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(16, 16);
		h.Add(filter, "feGaussianBlur", ("stdDeviation", "100"));
		var source = new SvgPixelBuffer(16, 16);
		SvgPixelBuffer? result = SvgFilterEngine.Apply(filter, h.Context(source, maxBlur: 2f));
		Assert.NotNull(result);
		Assert.Contains(h.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
	}

	[Fact]
	public void BlurEdgeModeDuplicateKeepsAFlatImageFlat()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(10, 10);
		h.Add(filter, "feGaussianBlur", ("stdDeviation", "3"), ("edgeMode", "duplicate"));
		var source = new SvgPixelBuffer(10, 10);
		FilterTestHelper.FillRect(source, new Rectangle(0, 0, 10, 10), 0.5f, 0.5f, 0.5f, 1f);
		SvgPixelBuffer result = Apply(h, filter, source);
		AssertPixel((0.5f, 0.5f, 0.5f, 1f), FilterTestHelper.Get(result, 0, 0));
		AssertPixel((0.5f, 0.5f, 0.5f, 1f), FilterTestHelper.Get(result, 9, 5));
	}

	[Fact]
	public void ArithmeticCompositeComputesAndClamps()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(1, 1);
		SvgElement flood = h.Add(filter, "feFlood", ("result", "flood"));
		flood.Style = FilterTestHelper.Srgb with { FloodColor = Color.FromArgb(255, 255, 255, 255), FloodOpacity = 0.5f };
		h.Add(filter, "feComposite", ("in", "SourceGraphic"), ("in2", "flood"), ("operator", "arithmetic"), ("k1", "0.5"), ("k2", "0.25"), ("k3", "1"), ("k4", "0.1"));
		var source = new SvgPixelBuffer(1, 1);
		FilterTestHelper.Set(source, 0, 0, 0.2f, 0f, 0.8f, 0.8f);
		SvgPixelBuffer result = Apply(h, filter, source);

		// i1 = (0.2, 0, 0.8, 0.8), i2 = (0.5, 0.5, 0.5, 0.5).
		float a = (0.5f * 0.8f * 0.5f) + (0.25f * 0.8f) + 0.5f + 0.1f; // 1.0
		float r = (0.5f * 0.2f * 0.5f) + (0.25f * 0.2f) + 0.5f + 0.1f; // 0.7
		float g = 0.5f + 0.1f;
		float b = (0.5f * 0.8f * 0.5f) + (0.25f * 0.8f) + 0.5f + 0.1f; // 1.0
		AssertPixel((r, g, Math.Min(b, a), Math.Min(1f, a)), FilterTestHelper.Get(result, 0, 0));
	}

	[Fact]
	public void ArithmeticCompositeClampsNegativesAndColorsToAlpha()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(1, 1);
		h.Add(filter, "feComposite", ("in", "SourceGraphic"), ("in2", "SourceGraphic"), ("operator", "arithmetic"), ("k2", "2"), ("k3", "-1"), ("k4", "-0.1"));
		var source = new SvgPixelBuffer(1, 1);
		FilterTestHelper.Set(source, 0, 0, 0.05f, 0.3f, 0.2f, 0.4f);
		SvgPixelBuffer result = Apply(h, filter, source);

		// k2·x − x − 0.1 = x − 0.1 → (−0.05 → 0, 0.2, 0.1, 0.3).
		AssertPixel((0f, 0.2f, 0.1f, 0.3f), FilterTestHelper.Get(result, 0, 0));
	}

	[Theory]
	[InlineData("over", 0.6f, 0.16f, 0.8f)]
	[InlineData("in", 0.3f, 0f, 0.3f)]
	[InlineData("out", 0.3f, 0f, 0.3f)]
	[InlineData("atop", 0.3f, 0.16f, 0.5f)]
	[InlineData("xor", 0.3f, 0.16f, 0.5f)]
	[InlineData("lighter", 0.6f, 0.4f, 1f)]
	public void PorterDuffComposites(string op, float red, float green, float alpha)
	{
		// in = red 0.6 at alpha 0.6 (premultiplied), in2 = green 0.4 at alpha 0.5 (premultiplied green 0.4 at alpha 0.5).
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(1, 1);
		SvgElement flood = h.Add(filter, "feFlood", ("result", "b"));
		flood.Style = FilterTestHelper.Srgb with { FloodColor = Color.FromArgb(255, 0, 204, 0), FloodOpacity = 0.5f };
		h.Add(filter, "feComposite", ("in", "SourceGraphic"), ("in2", "b"), ("operator", op));
		var source = new SvgPixelBuffer(1, 1);
		FilterTestHelper.Set(source, 0, 0, 0.6f, 0f, 0f, 0.6f);
		SvgPixelBuffer result = Apply(h, filter, source);
		var p = FilterTestHelper.Get(result, 0, 0);
		Assert.Equal(red, p.R, 3);
		Assert.Equal(green, p.G, 3);
		Assert.Equal(alpha, p.A, 3);
	}

	[Theory]
	[InlineData("normal", 0.5f)]
	[InlineData("multiply", 0.15f)]
	[InlineData("screen", 0.65f)]
	[InlineData("darken", 0.3f)]
	[InlineData("lighten", 0.5f)]
	[InlineData("difference", 0.2f)]
	[InlineData("exclusion", 0.5f)]
	public void BlendModesOnOpaqueGray(string mode, float expected)
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(1, 1);
		SvgElement flood = h.Add(filter, "feFlood", ("result", "b"));
		flood.Style = FilterTestHelper.Srgb with { FloodColor = Color.FromArgb(255, 77, 77, 77) };
		h.Add(filter, "feBlend", ("in", "SourceGraphic"), ("in2", "b"), ("mode", mode));
		var source = new SvgPixelBuffer(1, 1);
		FilterTestHelper.Set(source, 0, 0, 0.5f, 0.5f, 0.5f, 1f);
		SvgPixelBuffer result = Apply(h, filter, source);

		// Backdrop 77/255 ≈ 0.302, source 0.5.
		float cb = 77 / 255f;
		float value = mode switch
		{
			"normal" => 0.5f,
			"multiply" => cb * 0.5f,
			"screen" => cb + 0.5f - (cb * 0.5f),
			"darken" => cb,
			"lighten" => 0.5f,
			"difference" => 0.5f - cb,
			_ => cb + 0.5f - (2 * cb * 0.5f),
		};
		Assert.InRange(value, expected - 0.01f, expected + 0.01f);
		AssertPixel((value, value, value, 1f), FilterTestHelper.Get(result, 0, 0));
	}

	[Fact]
	public void BlendWithTransparentBackdropIsTheSource()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(1, 1);
		h.Add(filter, "feBlend", ("in", "SourceGraphic"), ("in2", "BackgroundImage"), ("mode", "multiply"));
		var source = new SvgPixelBuffer(1, 1);
		FilterTestHelper.Set(source, 0, 0, 0.2f, 0.3f, 0.1f, 0.5f);
		SvgPixelBuffer result = Apply(h, filter, source);
		AssertPixel((0.2f, 0.3f, 0.1f, 0.5f), FilterTestHelper.Get(result, 0, 0));
	}

	[Fact]
	public void ColorMatrixIdentityLeavesPixelsUnchanged()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(2, 1);
		h.Add(filter, "feColorMatrix", ("type", "matrix"), ("values", "1 0 0 0 0  0 1 0 0 0  0 0 1 0 0  0 0 0 1 0"));
		var source = new SvgPixelBuffer(2, 1);
		FilterTestHelper.Set(source, 0, 0, 0.1f, 0.2f, 0.3f, 0.5f);
		FilterTestHelper.Set(source, 1, 0, 1f, 0f, 0.25f, 1f);
		SvgPixelBuffer result = Apply(h, filter, source);
		for (int i = 0; i < source.Data.Length; i++)
		{
			Assert.Equal(source.Data[i], result.Data[i], 5);
		}
	}

	[Fact]
	public void SaturateZeroGivesLuminance()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(1, 1);
		h.Add(filter, "feColorMatrix", ("type", "saturate"), ("values", "0"));
		var source = new SvgPixelBuffer(1, 1);
		FilterTestHelper.Set(source, 0, 0, 0.5f, 0f, 0f, 0.5f);
		SvgPixelBuffer result = Apply(h, filter, source);

		// Straight red 1 → gray 0.213, premultiplied by 0.5.
		AssertPixel((0.1065f, 0.1065f, 0.1065f, 0.5f), FilterTestHelper.Get(result, 0, 0));
	}

	[Fact]
	public void HueRotateZeroAndThreeSixtyAreIdentity()
	{
		foreach (string angle in new[] { "0", "360" })
		{
			var h = new FilterTestHelper();
			SvgElement filter = h.FullFilter(1, 1);
			h.Add(filter, "feColorMatrix", ("type", "hueRotate"), ("values", angle));
			var source = new SvgPixelBuffer(1, 1);
			FilterTestHelper.Set(source, 0, 0, 0.3f, 0.6f, 0.9f, 1f);
			SvgPixelBuffer result = Apply(h, filter, source);
			AssertPixel((0.3f, 0.6f, 0.9f, 1f), FilterTestHelper.Get(result, 0, 0), 1e-3f);
		}
	}

	[Fact]
	public void LuminanceToAlpha()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(1, 1);
		h.Add(filter, "feColorMatrix", ("type", "luminanceToAlpha"));
		var source = new SvgPixelBuffer(1, 1);
		FilterTestHelper.Set(source, 0, 0, 0f, 0.5f, 0f, 0.5f);
		SvgPixelBuffer result = Apply(h, filter, source);
		AssertPixel((0f, 0f, 0f, 0.7152f), FilterTestHelper.Get(result, 0, 0));
	}

	[Fact]
	public void ColorMatrixWithWrongValueCountPassesThrough()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(1, 1);
		h.Add(filter, "feColorMatrix", ("values", "1 2 3"));
		var source = new SvgPixelBuffer(1, 1);
		FilterTestHelper.Set(source, 0, 0, 0.1f, 0.2f, 0.3f, 0.4f);
		SvgPixelBuffer result = Apply(h, filter, source);
		Assert.Equal(source.Data, result.Data);
		Assert.Single(h.Warnings);
	}

	[Fact]
	public void ComponentTransferTypes()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(1, 1);
		SvgElement ct = h.Add(filter, "feComponentTransfer");
		h.Add(ct, "feFuncR", ("type", "table"), ("tableValues", "1 0"));
		h.Add(ct, "feFuncG", ("type", "discrete"), ("tableValues", "0.2 0.4 0.6 0.8"));
		h.Add(ct, "feFuncB", ("type", "linear"), ("slope", "0.5"), ("intercept", "0.25"));
		h.Add(ct, "feFuncA", ("type", "gamma"), ("amplitude", "2"), ("exponent", "2"), ("offset", "0.1"));
		var source = new SvgPixelBuffer(1, 1);

		// Straight color (0.25, 0.6, 1.0), alpha 0.5.
		FilterTestHelper.Set(source, 0, 0, 0.125f, 0.3f, 0.5f, 0.5f);
		SvgPixelBuffer result = Apply(h, filter, source);
		float a = (2f * 0.25f) + 0.1f; // 0.6
		AssertPixel((0.75f * a, 0.6f * a, 0.75f * a, a), FilterTestHelper.Get(result, 0, 0));
	}

	[Fact]
	public void ComponentTransferTableEdgeCasesAndLastFunctionWins()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(1, 1);
		SvgElement ct = h.Add(filter, "feComponentTransfer");
		h.Add(ct, "feFuncR", ("type", "linear"), ("slope", "0"), ("intercept", "1"));
		h.Add(ct, "feFuncR", ("type", "table"), ("tableValues", "0 0.5 1"));
		h.Add(ct, "feFuncG", ("type", "table"));
		var source = new SvgPixelBuffer(1, 1);
		FilterTestHelper.Set(source, 0, 0, 0.75f, 0.3f, 0f, 1f);
		SvgPixelBuffer result = Apply(h, filter, source);

		// table 0, .5, 1 is the identity; an empty table is the identity.
		AssertPixel((0.75f, 0.3f, 0f, 1f), FilterTestHelper.Get(result, 0, 0));
	}

	[Fact]
	public void TransferFunctionEvaluation()
	{
		var table = new FilterTransferFunction(FilterTransferType.Table, new[] { 0f, 1f, 0f });
		Assert.Equal(0.5f, table.Evaluate(0.25f), 5);
		Assert.Equal(1f, table.Evaluate(0.5f), 5);
		Assert.Equal(0f, table.Evaluate(1f), 5);
		var discrete = new FilterTransferFunction(FilterTransferType.Discrete, new[] { 0.1f, 0.9f });
		Assert.Equal(0.1f, discrete.Evaluate(0.49f));
		Assert.Equal(0.9f, discrete.Evaluate(0.5f));
		Assert.Equal(0.9f, discrete.Evaluate(1f));
		var single = new FilterTransferFunction(FilterTransferType.Table, new[] { 0.3f });
		Assert.Equal(0.3f, single.Evaluate(0.9f));
	}

	[Fact]
	public void MorphologyDilateAndErode()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(9, 9);
		h.Add(filter, "feMorphology", ("operator", "dilate"), ("radius", "1"));
		var source = new SvgPixelBuffer(9, 9);
		FilterTestHelper.Set(source, 4, 4, 0.5f, 0f, 0f, 0.5f);
		SvgPixelBuffer dilated = Apply(h, filter, source);
		Assert.Equal(9 * 0.5f, FilterTestHelper.SumAlpha(dilated), 4);
		Assert.Equal(0.5f, FilterTestHelper.Get(dilated, 3, 5).A);
		Assert.Equal(0f, FilterTestHelper.Get(dilated, 2, 4).A);

		var h2 = new FilterTestHelper();
		SvgElement erode = h2.FullFilter(9, 9);
		h2.Add(erode, "feMorphology", ("radius", "1 2"));
		var block = new SvgPixelBuffer(9, 9);
		FilterTestHelper.FillRect(block, new Rectangle(2, 2, 5, 5), 1f, 1f, 1f, 1f);
		SvgPixelBuffer eroded = Apply(h2, erode, block);

		// 5×5 eroded by radius (1, 2) leaves 3×1.
		Assert.Equal(3f, FilterTestHelper.SumAlpha(eroded), 4);
		Assert.Equal(1f, FilterTestHelper.Get(eroded, 3, 4).A);
		Assert.Equal(0f, FilterTestHelper.Get(eroded, 4, 3).A);
	}

	[Fact]
	public void MorphologyLargeRadiusAndZeroRadius()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(6, 6);
		h.Add(filter, "feMorphology", ("operator", "dilate"), ("radius", "1000"));
		var source = new SvgPixelBuffer(6, 6);
		FilterTestHelper.Set(source, 0, 0, 0f, 0f, 0f, 0.25f);
		SvgPixelBuffer result = Apply(h, filter, source);
		Assert.Equal(36 * 0.25f, FilterTestHelper.SumAlpha(result), 4);

		var h2 = new FilterTestHelper();
		SvgElement zero = h2.FullFilter(6, 6);
		h2.Add(zero, "feMorphology", ("radius", "0"));
		Assert.Equal(source.Data, Apply(h2, zero, source).Data);
	}

	[Fact]
	public void ConvolveIdentityKernel()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(4, 4);
		h.Add(filter, "feConvolveMatrix", ("kernelMatrix", "0 0 0 0 1 0 0 0 0"));
		var source = new SvgPixelBuffer(4, 4);
		FilterTestHelper.Set(source, 1, 2, 0.1f, 0.2f, 0.3f, 0.4f);
		FilterTestHelper.Set(source, 3, 3, 1f, 1f, 1f, 1f);
		SvgPixelBuffer result = Apply(h, filter, source);
		for (int i = 0; i < source.Data.Length; i++)
		{
			Assert.Equal(source.Data[i], result.Data[i], 5);
		}
	}

	[Fact]
	public void ConvolveKernelIsRotated()
	{
		// A kernel with a single 1 in the top-left corner reads the pixel at (+1, +1) after the 180° rotation.
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(5, 5);
		h.Add(filter, "feConvolveMatrix", ("kernelMatrix", "1 0 0 0 0 0 0 0 0"), ("edgeMode", "none"));
		var source = new SvgPixelBuffer(5, 5);
		FilterTestHelper.Set(source, 3, 3, 0.5f, 0.5f, 0.5f, 0.5f);
		SvgPixelBuffer result = Apply(h, filter, source);
		Assert.Equal(0.5f, FilterTestHelper.Get(result, 2, 2).A, 5);
		Assert.Equal(0.5f, FilterTestHelper.SumAlpha(result), 5);
	}

	[Fact]
	public void ConvolveEdgeModesAndPreserveAlpha()
	{
		var source = new SvgPixelBuffer(3, 1);
		FilterTestHelper.Set(source, 0, 0, 0.5f, 0f, 0f, 0.5f);
		FilterTestHelper.Set(source, 1, 0, 0f, 0f, 0f, 1f);
		FilterTestHelper.Set(source, 2, 0, 1f, 0f, 0f, 1f);

		// Horizontal 3×1 box (divisor = 3).
		float AlphaAt(string edgeMode, int x)
		{
			var h = new FilterTestHelper();
			SvgElement filter = h.FullFilter(3, 1);
			h.Add(filter, "feConvolveMatrix", ("order", "3 1"), ("kernelMatrix", "1 1 1"), ("edgeMode", edgeMode));
			return FilterTestHelper.Get(Apply(h, filter, source), x, 0).A;
		}

		Assert.Equal(1.5f / 3f, AlphaAt("none", 0), 4);
		Assert.Equal(2f / 3f, AlphaAt("duplicate", 0), 4);
		Assert.Equal(2.5f / 3f, AlphaAt("wrap", 0), 4);

		var h2 = new FilterTestHelper();
		SvgElement preserve = h2.FullFilter(3, 1);
		h2.Add(preserve, "feConvolveMatrix", ("order", "3 1"), ("kernelMatrix", "1 1 1"), ("preserveAlpha", "true"));
		var p = FilterTestHelper.Get(Apply(h2, preserve, source), 1, 0);

		// Straight reds 1, 0, 1 → 2/3, alpha kept at 1.
		AssertPixel((2f / 3f, 0f, 0f, 1f), p);
	}

	[Fact]
	public void ConvolveDivisorAndBias()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(1, 1);
		h.Add(filter, "feConvolveMatrix", ("order", "1"), ("kernelMatrix", "1"), ("divisor", "2"), ("bias", "0.25"));
		var source = new SvgPixelBuffer(1, 1);
		FilterTestHelper.Set(source, 0, 0, 0.4f, 0.4f, 0.4f, 0.8f);
		var p = FilterTestHelper.Get(Apply(h, filter, source), 0, 0);

		// alpha = 0.8/2 + 0.25 = 0.65; color = 0.4/2 + 0.25 · 0.65.
		AssertPixel((0.3625f, 0.3625f, 0.3625f, 0.65f), p);
	}

	[Fact]
	public void ConvolveWithWrongKernelLengthPassesThrough()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(2, 2);
		h.Add(filter, "feConvolveMatrix", ("kernelMatrix", "1 1 1"));
		var source = new SvgPixelBuffer(2, 2);
		FilterTestHelper.Set(source, 1, 0, 0.2f, 0.2f, 0.2f, 0.2f);
		Assert.Equal(source.Data, Apply(h, filter, source).Data);
	}

	[Theory]
	[InlineData("order", "0")]
	[InlineData("order", "-3")]
	[InlineData("targetX", "3")]
	[InlineData("edgeMode", "mirror")]
	[InlineData("preserveAlpha", "yes")]
	public void ConvolveInvalidAttributesInvalidateTheFilter(string name, string value)
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(2, 2);
		h.Add(filter, "feConvolveMatrix", ("kernelMatrix", "0 0 0 0 1 0 0 0 0"), (name, value));
		Assert.Null(SvgFilterEngine.Apply(filter, h.Context(new SvgPixelBuffer(2, 2))));
	}

	[Fact]
	public void TileRepeatsTheInputSubregion()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(6, 6);
		h.Add(filter, "feOffset", ("x", "1"), ("y", "1"), ("width", "2"), ("height", "2"), ("result", "tile"));
		h.Add(filter, "feTile", ("in", "tile"));
		var source = new SvgPixelBuffer(6, 6);
		FilterTestHelper.Set(source, 1, 1, 1f, 0f, 0f, 1f);
		FilterTestHelper.Set(source, 2, 2, 0f, 0f, 1f, 1f);
		SvgPixelBuffer result = Apply(h, filter, source);
		for (int y = 0; y < 6; y++)
		{
			for (int x = 0; x < 6; x++)
			{
				int tx = ((x - 1) % 2 + 2) % 2;
				int ty = ((y - 1) % 2 + 2) % 2;
				var p = FilterTestHelper.Get(result, x, y);
				Assert.Equal(tx == 0 && ty == 0 ? 1f : 0f, p.R);
				Assert.Equal(tx == 1 && ty == 1 ? 1f : 0f, p.B);
			}
		}
	}

	[Fact]
	public void MergeStacksInputsBottomToTop()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(4, 1);
		SvgElement red = h.Add(filter, "feFlood", ("x", "0"), ("width", "3"), ("result", "red"));
		red.Style = FilterTestHelper.Srgb with { FloodColor = Color.Red };
		SvgElement blue = h.Add(filter, "feFlood", ("x", "1"), ("width", "3"), ("result", "blue"));
		blue.Style = FilterTestHelper.Srgb with { FloodColor = Color.Blue, FloodOpacity = 0.5f };
		SvgElement merge = h.Add(filter, "feMerge");
		h.Add(merge, "feMergeNode", ("in", "red"));
		h.Add(merge, "feMergeNode", ("in", "blue"));
		SvgPixelBuffer result = Apply(h, filter, new SvgPixelBuffer(4, 1));
		AssertPixel((1f, 0f, 0f, 1f), FilterTestHelper.Get(result, 0, 0));
		AssertPixel((0.5f, 0f, 0.5f, 1f), FilterTestHelper.Get(result, 1, 0));
		AssertPixel((0f, 0f, 0.5f, 0.5f), FilterTestHelper.Get(result, 3, 0));
	}

	[Fact]
	public void DisplacementMap()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(6, 1);
		SvgElement map = h.Add(filter, "feFlood", ("result", "map"));
		map.Style = FilterTestHelper.Srgb with { FloodColor = Color.FromArgb(255, 255, 128, 0) };

		// XC = 1 → x + 4 · 0.5 = x + 2.
		h.Add(filter, "feDisplacementMap", ("in", "SourceGraphic"), ("in2", "map"), ("scale", "4"), ("xChannelSelector", "R"), ("yChannelSelector", "G"));
		var source = new SvgPixelBuffer(6, 1);
		FilterTestHelper.Set(source, 4, 0, 0.3f, 0.3f, 0.3f, 0.3f);
		SvgPixelBuffer result = Apply(h, filter, source);
		Assert.Equal(0.3f, FilterTestHelper.Get(result, 2, 0).A);
		Assert.Equal(0.3f, FilterTestHelper.SumAlpha(result), 5);
	}

	[Fact]
	public void DisplacementMapWithZeroScaleIsIdentity()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(3, 3);
		h.Add(filter, "feDisplacementMap", ("in2", "SourceGraphic"));
		var source = new SvgPixelBuffer(3, 3);
		FilterTestHelper.Set(source, 1, 2, 0.3f, 0.2f, 0.1f, 0.5f);
		Assert.Equal(source.Data, Apply(h, filter, source).Data);
	}

	[Fact]
	public void DiffuseLightingOnFlatSurface()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(4, 4);
		SvgElement light = h.Add(filter, "feDiffuseLighting", ("diffuseConstant", "0.5"));
		light.Style = FilterTestHelper.Srgb with { LightingColor = Color.FromArgb(255, 255, 128, 0) };
		h.Add(light, "feDistantLight", ("elevation", "90"));
		SvgPixelBuffer result = Apply(h, filter, new SvgPixelBuffer(4, 4));
		AssertPixel((0.5f, 0.5f * 128 / 255f, 0f, 1f), FilterTestHelper.Get(result, 2, 2));
	}

	[Fact]
	public void DiffuseLightingFollowsTheSlope()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(8, 3);
		SvgElement light = h.Add(filter, "feDiffuseLighting", ("surfaceScale", "2"));
		h.Add(light, "feDistantLight", ("azimuth", "0"), ("elevation", "45"));

		// Alpha rises to the right: the normal tilts toward −x, away from a light at +x.
		var source = new SvgPixelBuffer(8, 3);
		for (int x = 0; x < 8; x++)
		{
			for (int y = 0; y < 3; y++)
			{
				FilterTestHelper.Set(source, x, y, 0f, 0f, 0f, x / 7f);
			}
		}

		SvgPixelBuffer result = Apply(h, filter, source);
		float lit = FilterTestHelper.Get(result, 4, 1).R;
		float flat = (float)Math.Sin(Math.PI / 4);
		Assert.True(lit < flat);

		// Interior normal: Nx = −2 · (1/4) · (1+2+1) · (2/7) = −4/7, Nz = 1.
		float nx = -4f / 7f;
		float expected = ((nx * flat) + flat) / (float)Math.Sqrt((nx * nx) + 1f);
		Assert.Equal(expected, lit, 3);
	}

	[Fact]
	public void SpecularLightingOnFlatSurface()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(3, 3);
		SvgElement light = h.Add(filter, "feSpecularLighting", ("specularConstant", "0.75"), ("specularExponent", "10"));
		h.Add(light, "feDistantLight", ("elevation", "90"));
		SvgPixelBuffer result = Apply(h, filter, new SvgPixelBuffer(3, 3));
		AssertPixel((0.75f, 0.75f, 0.75f, 0.75f), FilterTestHelper.Get(result, 1, 1));
	}

	[Fact]
	public void PointAndSpotLights()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(21, 21);
		SvgElement light = h.Add(filter, "feDiffuseLighting");
		h.Add(light, "fePointLight", ("x", "10.5"), ("y", "10.5"), ("z", "10"));
		SvgPixelBuffer result = Apply(h, filter, new SvgPixelBuffer(21, 21));

		// Straight below the light N·L = 1; farther away it decreases.
		Assert.Equal(1f, FilterTestHelper.Get(result, 10, 10).R, 4);
		Assert.Equal((float)Math.Sqrt(0.5), FilterTestHelper.Get(result, 0, 10).R, 3);

		var h2 = new FilterTestHelper();
		SvgElement filter2 = h2.FullFilter(21, 21);
		SvgElement light2 = h2.Add(filter2, "feDiffuseLighting");
		h2.Add(light2, "feSpotLight", ("x", "10.5"), ("y", "10.5"), ("z", "10"), ("pointsAtX", "10.5"), ("pointsAtY", "10.5"), ("limitingConeAngle", "20"));
		SvgPixelBuffer spot = Apply(h2, filter2, new SvgPixelBuffer(21, 21));
		Assert.Equal(1f, FilterTestHelper.Get(spot, 10, 10).R, 4);

		// tan(20°) · 10 ≈ 3.6 pixels: outside the cone there is no light.
		Assert.Equal(0f, FilterTestHelper.Get(spot, 10, 15).R);
		Assert.True(FilterTestHelper.Get(spot, 10, 12).R > 0.5f);
	}

	[Fact]
	public void LightingWithoutLightSourceIsTransparent()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(2, 2);
		h.Add(filter, "feDiffuseLighting");
		Assert.Equal(0f, FilterTestHelper.SumAlpha(Apply(h, filter, new SvgPixelBuffer(2, 2))));
	}

	[Fact]
	public void ImageUsesRenderImageWithTheSubregion()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(4, 4);
		h.Add(filter, "feImage", ("href", "#img"), ("x", "1"), ("y", "1"), ("width", "2"), ("height", "2"));
		RectangleF? requested = null;
		var image = new SvgPixelBuffer(4, 4);
		FilterTestHelper.FillRect(image, new Rectangle(0, 0, 4, 4), 0f, 1f, 0f, 1f);
		SvgPixelBuffer result = SvgFilterEngine.Apply(filter, h.Context(new SvgPixelBuffer(4, 4), renderImage: (href, rect) =>
		{
			Assert.Equal("#img", href);
			requested = rect;
			return image;
		}))!;
		Assert.Equal(new RectangleF(1, 1, 2, 2), requested);

		// The image is clipped to the subregion.
		Assert.Equal(4f, FilterTestHelper.SumAlpha(result));
		Assert.Equal(1f, FilterTestHelper.Get(result, 2, 2).G);
	}

	[Fact]
	public void ImagePassesPreserveAspectRatioWhenSupported()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(2, 2);
		h.Add(filter, "feImage", ("xlink:href", "pic.png"), ("preserveAspectRatio", "xMinYMin slice"));
		string? aspect = null;
		SvgFilterContext context = h.Context(new SvgPixelBuffer(2, 2)) with
		{
			RenderImageWithAspectRatio = (_, _, par) =>
			{
				aspect = par;
				return new SvgPixelBuffer(2, 2);
			},
		};
		Assert.NotNull(SvgFilterEngine.Apply(filter, context));
		Assert.Equal("xMinYMin slice", aspect);
	}

	[Fact]
	public void BrokenImageIsTransparentWithWarning()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(2, 2);
		h.Add(filter, "feImage", ("href", "missing.png"));
		SvgPixelBuffer result = Apply(h, filter, new SvgPixelBuffer(2, 2));
		Assert.Equal(0f, FilterTestHelper.SumAlpha(result));
		Assert.Contains(h.Warnings, w => w.Kind == SvgWarningKind.BrokenReference);
	}

	[Fact]
	public void DropShadow()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(10, 10);
		SvgElement shadow = h.Add(filter, "feDropShadow", ("dx", "3"), ("dy", "0"), ("stdDeviation", "0"));
		shadow.Style = FilterTestHelper.Srgb with { FloodColor = Color.Blue, FloodOpacity = 0.5f };
		var source = new SvgPixelBuffer(10, 10);
		FilterTestHelper.Set(source, 2, 2, 1f, 0f, 0f, 1f);
		SvgPixelBuffer result = Apply(h, filter, source);
		AssertPixel((1f, 0f, 0f, 1f), FilterTestHelper.Get(result, 2, 2));
		AssertPixel((0f, 0f, 0.5f, 0.5f), FilterTestHelper.Get(result, 5, 2));
	}

	internal static SvgPixelBuffer Apply(FilterTestHelper h, SvgElement filter, SvgPixelBuffer source, Matrix3x2? userToDevice = null)
	{
		SvgPixelBuffer? result = SvgFilterEngine.Apply(filter, h.Context(source, userToDevice));
		Assert.NotNull(result);
		Assert.Equal(source.Width, result!.Width);
		Assert.Equal(source.Height, result.Height);
		return result;
	}

	internal static void AssertPixel((float R, float G, float B, float A) expected, (float R, float G, float B, float A) actual, float tolerance = Tolerance)
	{
		Assert.True(
			Math.Abs(expected.R - actual.R) <= tolerance && Math.Abs(expected.G - actual.G) <= tolerance && Math.Abs(expected.B - actual.B) <= tolerance && Math.Abs(expected.A - actual.A) <= tolerance,
			$"Expected {expected}, got {actual}.");
	}
}
