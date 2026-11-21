// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Rendering;
using Xunit;
using static System.Drawing.Svg.Tests.Rendering.RenderTestHelpers;

namespace System.Drawing.Svg.Tests.Rendering;

/// <summary>Renders through the real text layout and filter engine (no fakes).</summary>
public class IntegrationTests
{
	private static readonly SvgRenderServices Real = SvgRenderServices.Default;

	[Fact]
	public void RealTextLayoutPaintsGlyphs()
	{
		using Bitmap b = RenderSvg("<svg width='100' height='40'><text x='5' y='30' font-size='30' fill='blue'>HH</text></svg>", 100, 40, allowWarnings: true, services: Real);
		int blue = 0;
		for (int y = 0; y < 40; y++)
		{
			for (int x = 0; x < 100; x++)
			{
				Color c = b.GetPixel(x, y);
				if (c.A > 200 && c.B > 200 && c.R < 50)
				{
					blue++;
				}
			}
		}

		Assert.True(blue > 50, "expected glyph pixels, got " + blue);
	}

	[Fact]
	public void RealFloodFilterFillsRegion()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><filter id='f' x='0' y='0' width='1' height='1'><feFlood flood-color='lime'/></filter><rect x='10' y='10' width='20' height='20' fill='red' filter='url(#f)'/></svg>",
			40,
			40,
			services: Real);
		AssertPixel(b, 20, 20, Rgb(0, 255, 0));
		AssertClear(b, 5, 5);
	}

	[Fact]
	public void RealFeImageReferencesElement()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><defs><rect id='r' x='0' y='0' width='10' height='10' fill='blue'/></defs>" +
			"<filter id='f' filterUnits='userSpaceOnUse' x='0' y='0' width='40' height='40'><feImage href='#r'/></filter>" +
			"<rect width='40' height='40' fill='red' filter='url(#f)'/></svg>",
			40,
			40,
			allowWarnings: true,
			services: Real);
		AssertPixel(b, 5, 5, Rgb(0, 0, 255));
		AssertClear(b, 30, 30);
	}

	[Fact]
	public void HairlineStrokeIsFaint()
	{
		using Bitmap b = RenderSvg("<svg width='20' height='20'><line x1='10.5' y1='0' x2='10.5' y2='20' stroke='black' stroke-width='0.1'/></svg>", 20, 20, services: Real);
		Assert.InRange(b.GetPixel(10, 10).A, 10, 50);
	}
}
