// Copyright (c) Ice Tea Group LLC.

using System.Numerics;
using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using Xunit;

namespace System.Drawing.Svg.Tests.Filters;

public class FilterRegionTests
{
	[Fact]
	public void DefaultRegionIsTenPercentAroundTheBoundingBox()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.Filter(("id", "f"));
		RectangleF? region = SvgFilterEngine.GetFilterRegion(filter, h.Context(new SvgPixelBuffer(1, 1), bbox: new RectangleF(10, 20, 100, 50)));
		AssertRect(new RectangleF(0, 15, 120, 60), region);
	}

	[Fact]
	public void ObjectBoundingBoxUnitsAcceptNumbersAndPercentages()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.Filter(("x", "0.25"), ("y", "50%"), ("width", "0.5"), ("height", "25%"));
		RectangleF? region = SvgFilterEngine.GetFilterRegion(filter, h.Context(new SvgPixelBuffer(1, 1), bbox: new RectangleF(0, 0, 100, 40)));
		AssertRect(new RectangleF(25, 20, 50, 10), region);
	}

	[Fact]
	public void UserSpaceUnitsResolvePercentagesAgainstTheViewport()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.Filter(("filterUnits", "userSpaceOnUse"), ("x", "10%"), ("y", "10"), ("width", "50%"), ("height", "50%"));
		RectangleF? region = SvgFilterEngine.GetFilterRegion(filter, h.Context(new SvgPixelBuffer(1, 1)));

		// The test viewport is 200 × 100.
		AssertRect(new RectangleF(20, 10, 100, 50), region);
	}

	[Fact]
	public void EmptyBoundingBoxOrRegionGivesNull()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.Filter();
		Assert.Null(SvgFilterEngine.GetFilterRegion(filter, h.Context(new SvgPixelBuffer(1, 1), bbox: new RectangleF(0, 0, 0, 10))));

		SvgElement zero = h.Filter(("width", "0"));
		Assert.Null(SvgFilterEngine.GetFilterRegion(zero, h.Context(new SvgPixelBuffer(1, 1))));

		SvgElement negative = h.Filter(("filterUnits", "userSpaceOnUse"), ("height", "-5"));
		Assert.Null(SvgFilterEngine.GetFilterRegion(negative, h.Context(new SvgPixelBuffer(1, 1))));

		// A null region means no rendering at all.
		Assert.Null(SvgFilterEngine.Apply(zero, h.Context(new SvgPixelBuffer(4, 4))));
	}

	[Fact]
	public void InvalidRegionAttributesFallBackToDefaultsWithWarning()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.Filter(("x", "oops"), ("filterUnits", "bogus"));
		RectangleF? region = SvgFilterEngine.GetFilterRegion(filter, h.Context(new SvgPixelBuffer(1, 1), bbox: new RectangleF(0, 0, 100, 100)));
		AssertRect(new RectangleF(-10, -10, 120, 120), region);
		Assert.Equal(2, h.Warnings.Count);
	}

	[Fact]
	public void HrefInheritsAttributesAndPrimitives()
	{
		var h = new FilterTestHelper();
		SvgElement a = h.Filter(("id", "a"), ("filterUnits", "userSpaceOnUse"), ("x", "1"), ("y", "2"), ("width", "6"), ("height", "4"));
		h.Add(a, "feFlood", ("flood-color", "ignored"));
		SvgElement b = h.Filter(("id", "b"), ("href", "#a"), ("width", "3"));
		SvgElement c = h.Filter(("id", "c"), ("xlink:href", "#b"));

		RectangleF? region = SvgFilterEngine.GetFilterRegion(c, h.Context(new SvgPixelBuffer(1, 1)));
		AssertRect(new RectangleF(1, 2, 3, 4), region);

		// The primitives come from "a": a black flood over the region.
		SvgPixelBuffer? result = SvgFilterEngine.Apply(c, h.Context(new SvgPixelBuffer(10, 10)));
		Assert.NotNull(result);
		Assert.Equal(1f, FilterTestHelper.Get(result!, 1, 2).A);
		Assert.Equal(1f, FilterTestHelper.Get(result!, 3, 5).A);
		Assert.Equal(0f, FilterTestHelper.Get(result!, 4, 2).A);
		Assert.Equal(0f, FilterTestHelper.Get(result!, 0, 2).A);
		Assert.Empty(h.Warnings);
	}

	[Fact]
	public void HrefCyclesAreBroken()
	{
		var h = new FilterTestHelper();
		SvgElement a = h.Filter(("id", "a"), ("href", "#b"));
		h.Filter(("id", "b"), ("href", "#a"), ("x", "0"));
		RectangleF? region = SvgFilterEngine.GetFilterRegion(a, h.Context(new SvgPixelBuffer(1, 1), bbox: new RectangleF(0, 0, 10, 10)));
		AssertRect(new RectangleF(0, -1, 12, 12), region);
		Assert.Contains(h.Warnings, w => w.Kind == SvgWarningKind.Cycle);
	}

	[Fact]
	public void HrefToMissingElementWarns()
	{
		var h = new FilterTestHelper();
		SvgElement a = h.Filter(("href", "#nothing"));
		Assert.NotNull(SvgFilterEngine.GetFilterRegion(a, h.Context(new SvgPixelBuffer(1, 1))));
		Assert.Contains(h.Warnings, w => w.Kind == SvgWarningKind.BrokenReference);
	}

	[Fact]
	public void PrimitiveSubregionInBoundingBoxUnits()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(20, 20, ("primitiveUnits", "objectBoundingBox"));
		h.Add(filter, "feFlood", ("x", "25%"), ("y", "0.25"), ("width", "50%"), ("height", "0.5"));
		SvgPixelBuffer result = SvgFilterEngine.Apply(filter, h.Context(new SvgPixelBuffer(20, 20), bbox: new RectangleF(0, 0, 20, 20)))!;
		for (int y = 0; y < 20; y++)
		{
			for (int x = 0; x < 20; x++)
			{
				bool inside = x >= 5 && x < 15 && y >= 5 && y < 15;
				Assert.Equal(inside ? 1f : 0f, FilterTestHelper.Get(result, x, y).A);
			}
		}
	}

	[Fact]
	public void PrimitiveSubregionInUserSpaceAndPartialDefaults()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(20, 20);

		// Only x and width given: y and height default to the filter region.
		h.Add(filter, "feFlood", ("x", "4"), ("width", "3"));
		SvgPixelBuffer result = SvgFilterEngine.Apply(filter, h.Context(new SvgPixelBuffer(20, 20)))!;
		Assert.Equal(1f, FilterTestHelper.Get(result, 4, 0).A);
		Assert.Equal(1f, FilterTestHelper.Get(result, 6, 19).A);
		Assert.Equal(0f, FilterTestHelper.Get(result, 7, 10).A);
		Assert.Equal(0f, FilterTestHelper.Get(result, 3, 10).A);
	}

	[Fact]
	public void DefaultSubregionIsTheUnionOfReferencedSubregions()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(20, 20);
		h.Add(filter, "feFlood", ("x", "5"), ("y", "5"), ("width", "5"), ("height", "5"), ("result", "a"));

		// The offset result is clipped to the flood's subregion (its only input).
		h.Add(filter, "feOffset", ("in", "a"), ("dx", "3"));
		SvgPixelBuffer result = SvgFilterEngine.Apply(filter, h.Context(new SvgPixelBuffer(20, 20)))!;
		Assert.Equal(0f, FilterTestHelper.Get(result, 5, 5).A);
		Assert.Equal(1f, FilterTestHelper.Get(result, 8, 5).A);
		Assert.Equal(1f, FilterTestHelper.Get(result, 9, 9).A);
		Assert.Equal(0f, FilterTestHelper.Get(result, 10, 5).A);
	}

	[Fact]
	public void SubregionIsClippedToTheFilterRegion()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.Filter(("filterUnits", "userSpaceOnUse"), ("x", "2"), ("y", "2"), ("width", "6"), ("height", "6"));
		h.Add(filter, "feFlood", ("x", "-100"), ("y", "-100"), ("width", "1000"), ("height", "1000"));
		SvgPixelBuffer result = SvgFilterEngine.Apply(filter, h.Context(new SvgPixelBuffer(10, 10)))!;
		Assert.Equal(0f, FilterTestHelper.Get(result, 1, 1).A);
		Assert.Equal(1f, FilterTestHelper.Get(result, 2, 2).A);
		Assert.Equal(1f, FilterTestHelper.Get(result, 7, 7).A);
		Assert.Equal(0f, FilterTestHelper.Get(result, 8, 8).A);
	}

	[Fact]
	public void ZeroSizedSubregionDisablesThePrimitive()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(4, 4);
		h.Add(filter, "feFlood", ("width", "0"));
		SvgPixelBuffer result = SvgFilterEngine.Apply(filter, h.Context(new SvgPixelBuffer(4, 4)))!;
		Assert.Equal(0f, FilterTestHelper.SumAlpha(result));
	}

	[Fact]
	public void ScaledDeviceGridMapsSubregions()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(10, 10);
		h.Add(filter, "feFlood", ("x", "2"), ("y", "2"), ("width", "3"), ("height", "3"));

		// User space is scaled by 2: the 10×10 region covers 20×20 pixels.
		SvgPixelBuffer result = SvgFilterEngine.Apply(filter, h.Context(new SvgPixelBuffer(20, 20), Matrix3x2.CreateScale(2f)))!;
		Assert.Equal(0f, FilterTestHelper.Get(result, 3, 4).A);
		Assert.Equal(1f, FilterTestHelper.Get(result, 4, 4).A);
		Assert.Equal(1f, FilterTestHelper.Get(result, 9, 9).A);
		Assert.Equal(0f, FilterTestHelper.Get(result, 10, 9).A);
	}

	private static void AssertRect(RectangleF expected, RectangleF? actual)
	{
		Assert.NotNull(actual);
		Assert.Equal(expected.X, actual!.Value.X, 3);
		Assert.Equal(expected.Y, actual.Value.Y, 3);
		Assert.Equal(expected.Width, actual.Value.Width, 3);
		Assert.Equal(expected.Height, actual.Value.Height, 3);
	}
}
