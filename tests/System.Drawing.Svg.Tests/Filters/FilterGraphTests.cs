// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Styling;
using Xunit;

namespace System.Drawing.Svg.Tests.Filters;

/// <summary>Inputs, results, chaining, color spaces and invalid filters.</summary>
public class FilterGraphTests
{
	[Fact]
	public void DefaultInputIsThePreviousResultThenSourceGraphic()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(8, 1);
		h.Add(filter, "feOffset", ("dx", "1"));
		h.Add(filter, "feOffset", ("dx", "2"));
		var source = new SvgPixelBuffer(8, 1);
		FilterTestHelper.Set(source, 0, 0, 1f, 1f, 1f, 1f);
		SvgPixelBuffer result = FilterPrimitiveTests.Apply(h, filter, source);
		Assert.Equal(1f, FilterTestHelper.Get(result, 3, 0).A);
	}

	[Fact]
	public void NamedResultsAndClosestPrecedingName()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(8, 1);
		h.Add(filter, "feOffset", ("dx", "1"), ("result", "r"));
		h.Add(filter, "feOffset", ("in", "SourceGraphic"), ("dx", "2"), ("result", "r"));
		h.Add(filter, "feOffset", ("in", "SourceGraphic"), ("dx", "5"));
		h.Add(filter, "feOffset", ("in", "r"), ("dx", "1"));
		var source = new SvgPixelBuffer(8, 1);
		FilterTestHelper.Set(source, 0, 0, 1f, 1f, 1f, 1f);
		SvgPixelBuffer result = FilterPrimitiveTests.Apply(h, filter, source);

		// "r" is the second offset (dx 2), then + 1.
		Assert.Equal(1f, FilterTestHelper.Get(result, 3, 0).A);
		Assert.Equal(1f, FilterTestHelper.SumAlpha(result));
	}

	[Fact]
	public void ForwardAndMissingReferencesUseTheDefaultInput()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(8, 1);
		h.Add(filter, "feOffset", ("in", "later"), ("dx", "1"));
		h.Add(filter, "feOffset", ("in", "missing"), ("dx", "1"), ("result", "later"));
		var source = new SvgPixelBuffer(8, 1);
		FilterTestHelper.Set(source, 0, 0, 1f, 1f, 1f, 1f);
		SvgPixelBuffer result = FilterPrimitiveTests.Apply(h, filter, source);
		Assert.Equal(1f, FilterTestHelper.Get(result, 2, 0).A);
	}

	[Fact]
	public void SourceAlphaIsBlackWithSourceAlpha()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(1, 1);
		h.Add(filter, "feOffset", ("in", "SourceAlpha"));
		var source = new SvgPixelBuffer(1, 1);
		FilterTestHelper.Set(source, 0, 0, 0.3f, 0.2f, 0.1f, 0.6f);
		FilterPrimitiveTests.AssertPixel((0f, 0f, 0f, 0.6f), FilterTestHelper.Get(FilterPrimitiveTests.Apply(h, filter, source), 0, 0));
	}

	[Fact]
	public void OnlyThePrimaryTreeIsEvaluated()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(2, 2);

		// The first primitive is not connected to the last one, so its bad mode is never looked at.
		h.Add(filter, "feBlend", ("mode", "bogus"), ("result", "unused"));
		SvgElement flood = h.Add(filter, "feFlood");
		flood.Style = FilterTestHelper.Srgb with { FloodColor = Color.Lime };
		SvgPixelBuffer result = FilterPrimitiveTests.Apply(h, filter, new SvgPixelBuffer(2, 2));
		Assert.Equal(1f, FilterTestHelper.Get(result, 1, 1).G);
	}

	[Fact]
	public void LinearRgbChangesBlurResults()
	{
		SvgPixelBuffer Blur(SvgColorInterpolation space)
		{
			var h = new FilterTestHelper();
			SvgElement filter = h.FullFilter(9, 1);
			SvgElement blur = h.Add(filter, "feGaussianBlur", ("stdDeviation", "1 0"));
			blur.Style = ComputedStyle.Initial with { ColorInterpolationFilters = space };
			var source = new SvgPixelBuffer(9, 1);
			FilterTestHelper.FillRect(source, new Rectangle(0, 0, 9, 1), 0f, 0f, 0f, 1f);
			FilterTestHelper.FillRect(source, new Rectangle(0, 0, 4, 1), 1f, 1f, 1f, 1f);
			return FilterPrimitiveTests.Apply(h, filter, source);
		}

		SvgPixelBuffer srgb = Blur(SvgColorInterpolation.SRgb);
		SvgPixelBuffer linear = Blur(SvgColorInterpolation.LinearRgb);

		// Blurring white into black in linear light gives brighter mid-tones once converted back to sRGB.
		float s = FilterTestHelper.Get(srgb, 4, 0).R;
		float l = FilterTestHelper.Get(linear, 4, 0).R;
		Assert.True(l > s + 0.1f, $"linear {l} vs sRGB {s}");
		Assert.Equal(FilterColorSpace.LinearToSrgbExact(s), l, 3);

		// Black stays black.
		Assert.Equal(0f, FilterTestHelper.Get(linear, 8, 0).R, 3);
	}

	[Fact]
	public void LinearRgbPassThroughIsLossless()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(1, 1);
		SvgElement merge = h.Add(filter, "feMerge");
		merge.Style = ComputedStyle.Initial;
		h.Add(merge, "feMergeNode");
		var source = new SvgPixelBuffer(1, 1);
		FilterTestHelper.Set(source, 0, 0, 0.3f, 0.2f, 0.1f, 0.6f);
		FilterPrimitiveTests.AssertPixel((0.3f, 0.2f, 0.1f, 0.6f), FilterTestHelper.Get(FilterPrimitiveTests.Apply(h, filter, source), 0, 0));
	}

	[Fact]
	public void EmptyFilterGivesTransparentResult()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(3, 3);
		h.Add(filter, "desc");
		var source = new SvgPixelBuffer(3, 3);
		FilterTestHelper.FillRect(source, new Rectangle(0, 0, 3, 3), 1f, 1f, 1f, 1f);
		SvgPixelBuffer result = FilterPrimitiveTests.Apply(h, filter, source);
		Assert.Equal(0f, FilterTestHelper.SumAlpha(result));
	}

	[Fact]
	public void UnknownPrimitiveInvalidatesTheFilter()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(3, 3);
		h.Add(filter, "feFlood");
		h.Add(filter, "feBogus");
		Assert.Null(SvgFilterEngine.Apply(filter, h.Context(new SvgPixelBuffer(3, 3))));
		Assert.Contains(h.Warnings, w => w.Kind == SvgWarningKind.Unsupported);
	}

	[Fact]
	public void ForeignElementsAreIgnored()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(1, 1);
		filter.AppendChild(new SvgElement("thing", "urn:other", h.Model));
		h.Add(filter, "feFlood");
		Assert.NotNull(SvgFilterEngine.Apply(filter, h.Context(new SvgPixelBuffer(1, 1))));
	}

	[Theory]
	[InlineData("feBlend", "mode", "brighten")]
	[InlineData("feComposite", "operator", "plus")]
	[InlineData("feComposite", "operator", "arithmetic", "k1", "x")]
	[InlineData("feColorMatrix", "type", "sepia")]
	[InlineData("feColorMatrix", "values", "1 a")]
	[InlineData("feMorphology", "operator", "grow")]
	[InlineData("feGaussianBlur", "stdDeviation", "1 2 3")]
	[InlineData("feOffset", "dx", "1px")]
	[InlineData("feDisplacementMap", "xChannelSelector", "X")]
	[InlineData("feFlood", "x", "abc")]
	public void InvalidAttributesInvalidateTheFilter(string element, string name, string value, string? name2 = null, string? value2 = null)
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(2, 2);
		SvgElement primitive = h.Add(filter, element, (name, value));
		if (name2 is not null)
		{
			primitive.SetAttribute(name2, value2!);
		}

		Assert.Null(SvgFilterEngine.Apply(filter, h.Context(new SvgPixelBuffer(2, 2))));
		Assert.Contains(h.Warnings, w => w.Kind == SvgWarningKind.InvalidValue);
	}

	[Fact]
	public void TransferFunctionWithInvalidTypeInvalidatesTheFilter()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(1, 1);
		SvgElement ct = h.Add(filter, "feComponentTransfer");
		h.Add(ct, "feFuncA", ("type", "cubic"));
		Assert.Null(SvgFilterEngine.Apply(filter, h.Context(new SvgPixelBuffer(1, 1))));
	}

	[Fact]
	public void InputsAreClippedToTheFilterRegion()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.Filter(("filterUnits", "userSpaceOnUse"), ("x", "0"), ("y", "0"), ("width", "2"), ("height", "1"));
		h.Add(filter, "feOffset", ("dx", "-2"));

		// The source has content outside the region (x = 2, 3); it must not be shifted in.
		var source = new SvgPixelBuffer(4, 1);
		FilterTestHelper.FillRect(source, new Rectangle(0, 0, 4, 1), 1f, 1f, 1f, 1f);
		SvgPixelBuffer result = FilterPrimitiveTests.Apply(h, filter, source);
		Assert.Equal(0f, FilterTestHelper.SumAlpha(result));
	}
}
