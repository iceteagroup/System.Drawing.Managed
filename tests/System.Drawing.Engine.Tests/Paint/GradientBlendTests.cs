// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Paint;
using Xunit;

namespace System.Drawing.Engine.Tests.Paint;

public class GradientBlendTests
{
	[Fact]
	public void BlendValidationFollowsGdiPlus()
	{
		Assert.Throws<ArgumentException>(() => new GradientBlend([0f], [0f]));
		Assert.Throws<ArgumentException>(() => new GradientBlend([0f, 1f], [0f, 0.5f, 1f]));
		Assert.Throws<ArgumentException>(() => new GradientBlend([0f, 1f], [0.1f, 1f]));
		Assert.Throws<ArgumentException>(() => new GradientBlend([0f, 1f], [0f, 0.9f]));
		Assert.Throws<ArgumentException>(() => new GradientBlend([0f, float.NaN], [0f, 1f]));
		Assert.Throws<ArgumentException>(() => new GradientBlend([0f, 1f, 1f], [0f, 1.5f, 1f]));
		Assert.Throws<ArgumentException>(() => new GradientColorBlend([1u], [0f]));
		Assert.Throws<ArgumentException>(() => new GradientColorBlend([1u, 2u], [0f, 0.5f]));
		_ = new GradientBlend([0f, 1f], [0f, 1f]);
		_ = new GradientColorBlend([1u, 2u, 3u], [0f, 0.2f, 1f]);
	}

	[Fact]
	public void BlendEvaluatesPiecewiseLinearly()
	{
		GradientBlend blend = new([0f, 1f, 0.25f], [0f, 0.5f, 1f]);
		Assert.Equal(0f, blend.Evaluate(0));
		Assert.Equal(0.5f, blend.Evaluate(0.25f), 5);
		Assert.Equal(1f, blend.Evaluate(0.5f), 5);
		Assert.Equal(0.625f, blend.Evaluate(0.75f), 5);
		Assert.Equal(0.25f, blend.Evaluate(1));
		Assert.Equal(0f, blend.Evaluate(-3));
		Assert.Equal(0.25f, blend.Evaluate(7));
	}

	[Theory]
	[InlineData(0.3f, 0.8f)]
	[InlineData(0.5f, 1f)]
	[InlineData(0f, 1f)]
	[InlineData(1f, 0.6f)]
	public void TriangularShapePeaksAtTheFocus(float focus, float scale)
	{
		GradientBlend blend = GradientBlend.Triangular(focus, scale);
		Assert.Equal(focus is 0 or 1 ? 2 : 3, blend.Factors.Length);
		Assert.Equal(scale, blend.Evaluate(focus), 5);
		for (float t = 0; t <= 1; t += 0.05f)
		{
			float expected = t <= focus
				? (focus == 0 ? scale : scale * t / focus)
				: scale * (1 - t) / (1 - focus);
			Assert.Equal(expected, blend.Evaluate(t), 4);
		}
	}

	[Theory]
	[InlineData(0.5f, 1f)]
	[InlineData(0.3f, 0.7f)]
	[InlineData(0f, 1f)]
	[InlineData(1f, 0.5f)]
	public void SigmaBellShapeIsASmoothBellPeakingAtTheFocus(float focus, float scale)
	{
		GradientBlend blend = GradientBlend.SigmaBell(focus, scale);
		Assert.Equal(focus is 0 or 1 ? 256 : 511, blend.Factors.Length);
		Assert.Equal(0f, blend.Positions[0]);
		Assert.Equal(1f, blend.Positions[^1]);
		Assert.Equal(scale, blend.Evaluate(focus), 5);
		if (focus > 0)
		{
			Assert.Equal(0f, blend.Evaluate(0), 5);

			// The S-curve is point-symmetric about the middle of each side.
			Assert.Equal(scale / 2, blend.Evaluate(focus / 2), 3);
			float quarter = blend.Evaluate(focus / 4);
			float threeQuarters = blend.Evaluate(focus * 3 / 4);
			Assert.Equal(scale, quarter + threeQuarters, 3);
			Assert.True(quarter < scale / 4, "sigma bell starts flatter than a triangle");
		}

		if (focus < 1)
		{
			Assert.Equal(0f, blend.Evaluate(1), 5);
			Assert.Equal(scale / 2, blend.Evaluate(focus + ((1 - focus) / 2)), 3);
		}

		for (int i = 1; i < blend.Positions.Length; i++)
		{
			Assert.True(blend.Positions[i] >= blend.Positions[i - 1]);
		}
	}

	[Theory]
	[InlineData(-0.1f, 1f)]
	[InlineData(1.1f, 1f)]
	[InlineData(0.5f, -0.1f)]
	[InlineData(0.5f, 1.1f)]
	[InlineData(float.NaN, 1f)]
	public void ShapesRejectOutOfRangeArguments(float focus, float scale)
	{
		Assert.Throws<ArgumentException>(() => GradientBlend.Triangular(focus, scale));
		Assert.Throws<ArgumentException>(() => GradientBlend.SigmaBell(focus, scale));
	}

	[Fact]
	public void GammaRoundTripsAndMidpointIsLinearLight()
	{
		for (uint c = 0; c < 256; c++)
		{
			Assert.Equal(c, PaintColor.ToByte(PaintColor.FromLinear(PaintColor.ToLinear(c))));
		}

		GradientRamp ramp = GradientRamp.FromColors(0xFF000000, 0xFFFFFFFF, null, gamma: true);
		uint mid = ramp.Evaluate(0.5f);
		uint expected = (uint)Math.Round(255 * Math.Pow(0.5, 1 / 2.2));
		Assert.Equal(expected, mid & 0xFF);
		Assert.Equal(0xFFu, mid >> 24);
	}

	[Fact]
	public void PremultiplyRoundsExactly()
	{
		for (uint a = 0; a < 256; a += 5)
		{
			for (uint c = 0; c < 256; c += 3)
			{
				Assert.Equal((uint)Math.Round(c * a / 255.0, MidpointRounding.AwayFromZero), PaintColor.Mul255(c, a));
			}
		}

		Assert.Equal(0u, PaintColor.Premultiply(0x00FFFFFF));
		Assert.Equal(0xFF102030u, PaintColor.Premultiply(0xFF102030));
		Assert.Equal(0x80408000u, PaintColor.Unpremultiply(PaintColor.Premultiply(0x80408000)));
	}
}
