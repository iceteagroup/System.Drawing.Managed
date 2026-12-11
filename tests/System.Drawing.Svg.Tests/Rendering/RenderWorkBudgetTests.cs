// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Rendering;
using System.Globalization;
using System.Text;
using Xunit;
using static System.Drawing.Svg.Tests.Rendering.RenderTestHelpers;

namespace System.Drawing.Svg.Tests.Rendering;

/// <summary>The global per-render work budget that bounds chained markers, patterns, masks and clip paths.</summary>
public class RenderWorkBudgetTests
{
	[Fact]
	public void ChainedMarkersOnManyVertexPathsStopWithAWarning()
	{
		// 8 levels of 40 vertices each: 40^8 marker instances if every level were rendered in full.
		string svg = ChainedMarkers(levels: 8, vertices: 40);

		// The budget ends the render: the warning names it (a render of 40^8 instances would not end).
		SvgRenderResult result = WithBackstop(() =>
		{
			(Bitmap b, SvgRenderResult r) = Render(Load(svg), 100, 100);
			b.Dispose();
			return r;
		});

		Assert.Contains(result.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded && w.Message.Contains("reference instances", StringComparison.Ordinal));
	}

	[Fact]
	public void ChainedPatternsStopWithAWarning()
	{
		// Every pattern fills 30 rectangles of different sizes with the next pattern: 30^8 tiles without a budget.
		var sb = new StringBuilder("<svg width='100' height='100'><defs>");
		const int Levels = 8;
		for (int i = 0; i < Levels; i++)
		{
			sb.Append(CultureInfo.InvariantCulture, $"<pattern id='p{i}' width='0.5' height='0.5'>");
			for (int j = 0; j < 30; j++)
			{
				string fill = i + 1 < Levels ? $"url(#p{i + 1})" : "red";
				sb.Append(CultureInfo.InvariantCulture, $"<rect x='{j}' width='{10 + j}' height='{10 + j}' fill='{fill}'/>");
			}

			sb.Append("</pattern>");
		}

		sb.Append("</defs><rect width='100' height='100' fill='url(#p0)'/></svg>");

		// A tighter budget than the default keeps the test quick on a loaded machine; the default is exercised by the markers.
		var options = new SvgLoadOptions { Limits = new SvgLimits { MaxReferenceInstances = 5_000 } };
		string svg = sb.ToString();
		SvgRenderResult result = WithBackstop(() =>
		{
			(Bitmap b, SvgRenderResult r) = Render(Load(svg, options), 100, 100);
			b.Dispose();
			return r;
		});

		Assert.Contains(result.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded && w.Message.Contains("reference instances", StringComparison.Ordinal));
	}

	[Fact]
	public void ReferenceInstanceLimitIsConfigurable()
	{
		string svg = ChainedMarkers(levels: 2, vertices: 10);
		var options = new SvgLoadOptions { Limits = new SvgLimits { MaxReferenceInstances = 5 } };
		(Bitmap b, SvgRenderResult result) = Render(Load(svg, options), 100, 100);
		b.Dispose();
		Assert.Contains(result.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded && w.Message.Contains("reference instances", StringComparison.Ordinal));
	}

	[Fact]
	public void RenderedElementLimitIsConfigurable()
	{
		var sb = new StringBuilder("<svg width='20' height='20'>");
		for (int i = 0; i < 50; i++)
		{
			sb.Append("<rect width='1' height='1' fill='red'/>");
		}

		sb.Append("</svg>");
		var options = new SvgLoadOptions { Limits = new SvgLimits { MaxRenderedElements = 10 } };
		(Bitmap b, SvgRenderResult result) = Render(Load(sb.ToString(), options), 20, 20);
		b.Dispose();
		Assert.Contains(result.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded && w.Message.Contains("rendered elements", StringComparison.Ordinal));
	}

	[Fact]
	public void LayerPixelLimitIsConfigurable()
	{
		// Each group with opacity renders into a 40 x 40 layer; the budget allows about one of them.
		const string Svg = "<svg width='40' height='40'>" +
			"<g opacity='0.5'><rect width='40' height='40' fill='red'/><rect width='20' height='20' fill='blue'/></g>" +
			"<g opacity='0.5'><rect width='40' height='40' fill='red'/><rect width='20' height='20' fill='blue'/></g></svg>";
		var options = new SvgLoadOptions { Limits = new SvgLimits { MaxLayerPixels = 2000 } };
		(Bitmap b, SvgRenderResult result) = Render(Load(Svg, options), 40, 40);
		b.Dispose();
		Assert.Contains(result.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded && w.Message.Contains("MaxLayerPixels", StringComparison.Ordinal));
	}

	[Fact]
	public void NormalDocumentsAreNotAffected()
	{
		// A path with a few markers and a patterned rectangle stay far below the default budgets.
		const string Svg = "<svg width='40' height='40'><defs>" +
			"<marker id='m' markerWidth='4' markerHeight='4' refX='2' refY='2'><circle cx='2' cy='2' r='2' fill='blue'/></marker>" +
			"<pattern id='p' width='4' height='4' patternUnits='userSpaceOnUse'><rect width='2' height='2' fill='red'/></pattern></defs>" +
			"<rect width='40' height='20' fill='url(#p)'/>" +
			"<path d='M5 30 L15 30 L25 30 L35 30' stroke='black' fill='none' marker-mid='url(#m)'/></svg>";
		(Bitmap b, SvgRenderResult result) = Render(Load(Svg), 40, 40);
		b.Dispose();
		Assert.DoesNotContain(result.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
	}

	[Fact]
	public void IdenticalPatternTilesAreRenderedOnce()
	{
		// 20 shapes painted with one pattern at one scale: one tile instance, even with the budget set to 1.
		var sb = new StringBuilder("<svg width='100' height='100'><defs><pattern id='p' width='4' height='4' patternUnits='userSpaceOnUse'><rect width='2' height='2' fill='red'/></pattern></defs>");
		for (int i = 0; i < 20; i++)
		{
			sb.Append(CultureInfo.InvariantCulture, $"<rect x='{i * 5}' width='4' height='4' fill='url(#p)'/>");
		}

		sb.Append("</svg>");
		var options = new SvgLoadOptions { Limits = new SvgLimits { MaxReferenceInstances = 1 } };
		(Bitmap b, SvgRenderResult result) = Render(Load(sb.ToString(), options), 100, 100);
		b.Dispose();
		Assert.DoesNotContain(result.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
	}

	private static string PatternedShapes()
	{
		// One pattern (rotated, with a gradient, a stroke and a translucent circle) painted by shapes of several sizes, with
		// fill and stroke, so that the tile cache is hit by most of them.
		var sb = new StringBuilder("<svg width='120' height='120'><defs>" +
			"<linearGradient id='g' x2='1' y2='1'><stop offset='0' stop-color='#f80'/><stop offset='1' stop-color='#08f'/></linearGradient>" +
			"<pattern id='p' width='10' height='10' patternUnits='userSpaceOnUse' patternTransform='rotate(20)'>" +
			"<rect width='10' height='10' fill='url(#g)'/><circle cx='5' cy='5' r='3' fill='white' fill-opacity='0.6' stroke='black' stroke-width='0.5'/></pattern></defs>");
		for (int i = 0; i < 6; i++)
		{
			sb.Append(CultureInfo.InvariantCulture, $"<rect x='{i * 18}' y='{i * 10}' width='30' height='30' fill='url(#p)' stroke='url(#p)' stroke-width='4' opacity='{1 - (i * 0.1)}'/>");
		}

		sb.Append("<circle cx='60' cy='90' r='25' fill='url(#p)'/><path d='M5 110 L115 110' stroke='url(#p)' stroke-width='8'/></svg>");
		return sb.ToString();
	}

	private static byte[] Pixels(Bitmap bitmap)
	{
		byte[] bytes = new byte[bitmap.Width * bitmap.Height * 4];
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				BitConverter.GetBytes(bitmap.GetPixel(x, y).ToArgb()).CopyTo(bytes, ((y * bitmap.Width) + x) * 4);
			}
		}

		return bytes;
	}

	[Fact]
	public void PatternsRenderIdenticallyWithAndWithoutTheTileCache()
	{
		string svg = PatternedShapes();
		(Bitmap cachedBitmap, SvgRenderResult cachedResult) = Render(Load(svg), 120, 120);
		byte[] cached = Pixels(cachedBitmap);
		cachedBitmap.Dispose();
		Assert.DoesNotContain(cachedResult.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);

		byte[] uncached;
		ShapePainter.TileCacheDisabled = true;
		try
		{
			(Bitmap bitmap, SvgRenderResult result) = Render(Load(svg), 120, 120);
			uncached = Pixels(bitmap);
			bitmap.Dispose();
			Assert.DoesNotContain(result.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);

			// The switch does disable the cache: with a budget of one tile instance, the later shapes are skipped.
			var options = new SvgLoadOptions { Limits = new SvgLimits { MaxReferenceInstances = 1 } };
			(Bitmap limited, SvgRenderResult limitedResult) = Render(Load(svg, options), 120, 120);
			limited.Dispose();
			Assert.Contains(limitedResult.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
		}
		finally
		{
			ShapePainter.TileCacheDisabled = false;
		}

		// The pattern is painted, and the cache does not change one pixel.
		Assert.Contains(cached, b => b != 0);
		Assert.True(cached.AsSpan().SequenceEqual(uncached), "The render with the tile cache differs from the render without it.");
	}

	[Fact]
	public void PatternCycleTilesAreNotSharedAcrossDifferentReferenceStacks()
	{
		// A paints a red square and, in its other quarter, B; B paints A. Equal tile sizes, so the tile B gets while A is
		// being painted (A is active, the cycle is cut: B's tile is empty) has the key of the tile shape 2 needs from B,
		// painted with A inactive (A's red square shows).
		const string Svg = "<svg width='100' height='50'><defs>" +
			"<pattern id='A' width='10' height='10' patternUnits='userSpaceOnUse'><rect width='5' height='5' fill='red'/><rect x='5' y='5' width='5' height='5' fill='url(#B)'/></pattern>" +
			"<pattern id='B' width='10' height='10' patternUnits='userSpaceOnUse'><rect width='10' height='10' fill='url(#A)'/></pattern></defs>" +
			"<rect x='0' y='0' width='40' height='40' fill='url(#A)'/><rect x='50' y='0' width='40' height='40' fill='url(#B)'/></svg>";

		AssertSameWithAndWithoutTheTileCache(Svg, 100, 50, new Rectangle(50, 0, 40, 40));
	}

	[Fact]
	public void PatternChainTilesAreNotSharedAcrossDifferentDepths()
	{
		// 20 patterns, each filled with the next one, the last one red; the nesting limit (16) cuts the chain short when it
		// starts at p0, but not when it starts at p10, whose tile must not be the one that p0's chain rendered.
		const int Levels = 20;
		var sb = new StringBuilder("<svg width='100' height='50'><defs>");
		for (int i = 0; i < Levels; i++)
		{
			string fill = i + 1 < Levels ? $"url(#p{i + 1})" : "red";
			sb.Append(CultureInfo.InvariantCulture, $"<pattern id='p{i}' width='10' height='10' patternUnits='userSpaceOnUse'><rect width='10' height='10' fill='{fill}'/></pattern>");
		}

		sb.Append("</defs><rect x='0' y='0' width='40' height='40' fill='url(#p0)'/><rect x='50' y='0' width='40' height='40' fill='url(#p10)'/></svg>");

		var options = new SvgLoadOptions { Limits = new SvgLimits { MaxDepth = 16 } };
		AssertSameWithAndWithoutTheTileCache(sb.ToString(), 100, 50, new Rectangle(50, 0, 40, 40), options);
	}

	[Fact]
	public void PatternTilesRenderedAfterAWorkLimitWasHitAreNotShared()
	{
		// The budget runs out inside the first tile and stays out: a cache hit would give the second shape what the budget denies it.
		const string Svg = "<svg width='100' height='50'><defs>" +
			"<pattern id='p' width='10' height='10' patternUnits='userSpaceOnUse'><rect width='5' height='5' fill='red'/><rect x='5' y='5' width='5' height='5' fill='url(#q)'/></pattern>" +
			"<pattern id='q' width='10' height='10' patternUnits='userSpaceOnUse'><rect width='10' height='10' fill='blue'/></pattern></defs>" +
			"<rect x='0' y='0' width='40' height='40' fill='url(#p)'/><rect x='50' y='0' width='40' height='40' fill='url(#p)'/></svg>";

		// p's own tile is the one reference instance of the budget: q is skipped inside it, and the second shape gets no tile
		// at all (a reused tile would paint it for free).
		var options = new SvgLoadOptions { Limits = new SvgLimits { MaxReferenceInstances = 1 } };
		AssertSameWithAndWithoutTheTileCache(Svg, 100, 50, new Rectangle(0, 0, 40, 40), options);
	}

	/// <summary>
	/// Asserts that the render of <paramref name="svg"/> has the same pixels and warnings with and without the pattern tile
	/// cache, and that <paramref name="region"/> has red pixels.
	/// </summary>
	private static void AssertSameWithAndWithoutTheTileCache(string svg, int width, int height, Rectangle region, SvgLoadOptions? options = null)
	{
		(Bitmap cachedBitmap, SvgRenderResult cachedResult) = Render(Load(svg, options), width, height);
		byte[] cached = Pixels(cachedBitmap);
		int cachedRed = CountRed(cachedBitmap, region);
		cachedBitmap.Dispose();

		byte[] uncached;
		int uncachedRed;
		SvgRenderResult uncachedResult;
		ShapePainter.TileCacheDisabled = true;
		try
		{
			(Bitmap bitmap, uncachedResult) = Render(Load(svg, options), width, height);
			uncached = Pixels(bitmap);
			uncachedRed = CountRed(bitmap, region);
			bitmap.Dispose();
		}
		finally
		{
			ShapePainter.TileCacheDisabled = false;
		}

		Assert.True(uncachedRed > 0, "The region has no red pixels without the cache.");
		Assert.Equal(uncachedRed, cachedRed);
		Assert.True(cached.AsSpan().SequenceEqual(uncached), "The render with the tile cache differs from the render without it.");
		Assert.Equal(
			uncachedResult.Warnings.Select(w => (w.Kind, w.Message, w.ElementId)).Order().ToArray(),
			cachedResult.Warnings.Select(w => (w.Kind, w.Message, w.ElementId)).Order().ToArray());
	}

	private static int CountRed(Bitmap bitmap, Rectangle region)
	{
		int count = 0;
		for (int y = region.Top; y < region.Bottom; y++)
		{
			for (int x = region.Left; x < region.Right; x++)
			{
				Color c = bitmap.GetPixel(x, y);
				if (c.A > 0 && c.R > 200 && c.G < 50 && c.B < 50)
				{
					count++;
				}
			}
		}

		return count;
	}

	private static string ChainedMarkers(int levels, int vertices)
	{
		var sb = new StringBuilder("<svg width='100' height='100'><defs>");
		for (int i = 0; i < levels; i++)
		{
			string next = i + 1 < levels ? $" marker-mid='url(#m{i + 1})'" : string.Empty;
			sb.Append(CultureInfo.InvariantCulture, $"<marker id='m{i}' markerWidth='10' markerHeight='10' overflow='visible'><path d='{PathData(vertices)}' stroke='black' fill='none'{next}/></marker>");
		}

		sb.Append(CultureInfo.InvariantCulture, $"</defs><path d='{PathData(vertices)}' stroke='black' stroke-width='1' fill='none' marker-mid='url(#m0)'/></svg>");
		return sb.ToString();
	}

	private static string PathData(int vertices)
	{
		var sb = new StringBuilder("M0 0");
		for (int i = 1; i < vertices; i++)
		{
			sb.Append(CultureInfo.InvariantCulture, $" L{i} {i % 3}");
		}

		return sb.ToString();
	}
}
