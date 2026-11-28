// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.OpenType.Hinting;
using System.Numerics;
using Xunit;

namespace System.Drawing.Engine.Tests.Text;

public class GlyphMaskCacheTests
{
	[Fact]
	public void KeysDistinguishEveryComponent()
	{
		Matrix3x2 m = Matrix3x2.CreateScale(16);
		var key = new GlyphMaskKey(1, 2, m, 0, 3, 4, GlyphMaskMode.BoxFilter);
		Assert.Equal(key, new GlyphMaskKey(1, 2, m with { M31 = 7 }, 0, 3, 4, GlyphMaskMode.BoxFilter));
		Assert.NotEqual(key, new GlyphMaskKey(9, 2, m, 0, 3, 4, GlyphMaskMode.BoxFilter));
		Assert.NotEqual(key, new GlyphMaskKey(1, 9, m, 0, 3, 4, GlyphMaskMode.BoxFilter));
		Assert.NotEqual(key, new GlyphMaskKey(1, 2, Matrix3x2.CreateScale(17), 0, 3, 4, GlyphMaskMode.BoxFilter));
		Assert.NotEqual(key, new GlyphMaskKey(1, 2, m, 0.5f, 3, 4, GlyphMaskMode.BoxFilter));
		Assert.NotEqual(key, new GlyphMaskKey(1, 2, m, 0, 2, 4, GlyphMaskMode.BoxFilter));
		Assert.NotEqual(key, new GlyphMaskKey(1, 2, m, 0, 3, 5, GlyphMaskMode.BoxFilter));
		Assert.NotEqual(key, new GlyphMaskKey(1, 2, m, 0, 3, 4, GlyphMaskMode.ExactArea));
	}

	[Fact]
	public void KeysDistinguishTheOutlineSize()
	{
		// Unhinted outlines up to 128 ppem are cached pre-scaled to a size bucket, so the linear transformation of
		// two sizes on a quarter pixel is the identity for both: the size must be part of the key.
		var key = new GlyphMaskKey(1, 2, Matrix3x2.Identity, 0, 3, 4, GlyphMaskMode.BoxFilter, outlineSize: GlyphOutlineCache.GetSizeBucket(10));
		Assert.NotEqual(key, new GlyphMaskKey(1, 2, Matrix3x2.Identity, 0, 3, 4, GlyphMaskMode.BoxFilter, outlineSize: GlyphOutlineCache.GetSizeBucket(14)));
	}

	[Theory]
	[InlineData(10F, 14F)]
	[InlineData(14F, 10F)]
	[InlineData(12F, 16F)]
	public void MaskedTextIsDrawnAtItsSizeAfterAnotherSize(float first, float second)
	{
		// A face of its own, so no other test has cached masks for it.
		OpenTypeFace face = FontFile.Load(FindLiberationSans()).GetFace(0);
		var layoutFace = new LayoutFace(face, false, false);

		// Masks are cached per eighth of a pixel of the glyph origin: draw the first size at every sub-pixel position
		// so the second size lands on one the first size used.
		for (int i = 0; i < GlyphMaskCache.Subpixels; i++)
		{
			for (int j = 0; j < GlyphMaskCache.Subpixels; j++)
			{
				MaskOf(layoutFace, first, (float)i / GlyphMaskCache.Subpixels, (float)j / GlyphMaskCache.Subpixels);
			}
		}

		GlyphMask drawn = MaskOf(layoutFace, second, 0, 0);
		GlyphMask expected = MaskOf(new LayoutFace(FontFile.Load(FindLiberationSans()).GetFace(0), false, false), second, 0, 0);
		Assert.Equal(expected.Height, drawn.Height);
		Assert.Equal(expected.Width, drawn.Width);
		Assert.Equal(expected.Coverage, drawn.Coverage);
	}

	private static GlyphMask MaskOf(LayoutFace face, float pixelsPerEm, float x, float y)
	{
		var layout = new TextLayout();
		layout.Run("N", new LayoutFont(face, pixelsPerEm, false, false, null), new RectangleF(x, y, 0, 0), TextLayoutFormat.Default);
		var geometry = new TextGeometry();
		geometry.BuildMaskedFill(layout, Matrix3x2.Identity, null, GlyphMaskMode.BoxFilter);
		return Assert.Single(geometry.Placements).Mask;
	}

	private static string FindLiberationSans()
	{
		string? dir = AppContext.BaseDirectory;
		while (dir is not null && !File.Exists(Path.Combine(dir, "Resources", "LiberationSans-Regular.ttf")))
		{
			dir = Path.GetDirectoryName(dir);
		}

		return Path.Combine(dir!, "Resources", "LiberationSans-Regular.ttf");
	}

	[Fact]
	public void StaysUnderItsByteCapAndEvictsLeastRecentlyUsed()
	{
		var cache = new GlyphMaskCache(64 * 1024);
		var first = new GlyphMaskKey(1, 0, Matrix3x2.Identity, 0, 0, 0, GlyphMaskMode.BoxFilter);
		cache.Add(first, Mask(10, 10));
		for (int g = 1; g < 2000; g++)
		{
			cache.Add(new GlyphMaskKey(1, g, Matrix3x2.Identity, 0, 0, 0, GlyphMaskMode.BoxFilter), Mask(10, 10));
			Assert.NotNull(cache.TryGet(first)); // kept alive by use
			Assert.True(cache.SizeBytes <= cache.CapacityBytes);
		}

		Assert.Null(cache.TryGet(new GlyphMaskKey(1, 1, Matrix3x2.Identity, 0, 0, 0, GlyphMaskMode.BoxFilter)));
		Assert.True(cache.Count < 2000);
	}

	[Fact]
	public void ConcurrentUseReturnsOneMaskPerKey()
	{
		var cache = new GlyphMaskCache(1 << 20);
		var winners = new GlyphMask[64];
		Parallel.For(0, 16, t =>
		{
			for (int round = 0; round < 200; round++)
			{
				for (int g = 0; g < 64; g++)
				{
					var key = new GlyphMaskKey(7, g, Matrix3x2.Identity, 0, 1, 2, GlyphMaskMode.Aliased);
					GlyphMask mask = cache.TryGet(key) ?? cache.Add(key, Mask(4, 4));
					GlyphMask? previous = Interlocked.CompareExchange(ref winners[g], mask, null);
					Assert.Same(previous ?? mask, mask);
				}
			}
		});
		Assert.Equal(64, cache.Count);
		Assert.True(cache.SizeBytes <= cache.CapacityBytes);
	}

	[Fact]
	public void MaskRowsKnowTheirInk()
	{
		byte[] c = new byte[12];
		c[5] = 10;
		c[6] = 20;
		var mask = new GlyphMask(c, 4, 3, -1, -2);
		Assert.Equal(new short[] { 0, 1, 0 }, mask.RowStart);
		Assert.Equal(new short[] { 0, 3, 0 }, mask.RowEnd);
	}

	[Fact]
	public void StrikesFindTheirGlyphsByIntegerAcrossRebuildsAndRemovals()
	{
		var cache = new GlyphMaskCache(64L << 20);
		var strikeKey = new GlyphStrikeKey(3, Matrix3x2.CreateScale(14), 0, GlyphMaskMode.BoxFilter, HintingMode.None, 14);
		GlyphMaskCache.Strike strike = cache.GetStrike(strikeKey);
		var masks = new Dictionary<int, GlyphMask>();
		for (int g = 0; g < 500; g++)
		{
			int key = GlyphStrikeKey.GlyphKey(g, (byte)(g % 8), (byte)((g / 8) % 8));
			masks[key] = cache.Add(strike, key, Mask(3, 3));
		}

		foreach (KeyValuePair<int, GlyphMask> pair in masks)
		{
			Assert.Same(pair.Value, cache.TryGet(strike, pair.Key));
		}

		// The integer key and the full key reach the same mask.
		var full = new GlyphMaskKey(3, 7, Matrix3x2.CreateScale(14), 0, 7, 0, GlyphMaskMode.BoxFilter, HintingMode.None, 14);
		Assert.Same(masks[GlyphStrikeKey.GlyphKey(7, 7, 0)], cache.TryGet(full));
		Assert.Null(cache.TryGet(strike, GlyphStrikeKey.GlyphKey(600, 0, 0)));
		Assert.Equal(500, cache.Count);
	}

	[Fact]
	public void AMaskIsCachedOnceAndTheSharedEmptyMaskAsACopy()
	{
		var cache = new GlyphMaskCache(1 << 20);
		var a = new GlyphMaskKey(1, 1, Matrix3x2.Identity, 0, 0, 0, GlyphMaskMode.BoxFilter);
		var b = new GlyphMaskKey(1, 2, Matrix3x2.Identity, 0, 0, 0, GlyphMaskMode.BoxFilter);
		GlyphMask mask = Mask(4, 4);
		Assert.Same(mask, cache.Add(a, mask));

		// The same mask object for another key (a mask is its own cache entry): cached as a copy of the same pixels.
		GlyphMask copy = cache.Add(b, mask);
		Assert.NotSame(mask, copy);
		Assert.Equal(mask.Width, copy.Width);
		Assert.Same(mask, cache.TryGet(a));
		Assert.Same(copy, cache.TryGet(b));

		GlyphMask empty1 = cache.Add(new GlyphMaskKey(1, 3, Matrix3x2.Identity, 0, 0, 0, GlyphMaskMode.BoxFilter), GlyphMask.Empty);
		GlyphMask empty2 = cache.Add(new GlyphMaskKey(1, 4, Matrix3x2.Identity, 0, 0, 0, GlyphMaskMode.BoxFilter), GlyphMask.Empty);
		Assert.NotSame(GlyphMask.Empty, empty1);
		Assert.NotSame(empty1, empty2);
		Assert.Equal(0, empty1.Width);
	}

	[Fact]
	public void ClearAndIdleSweepDropMasksAndStrikesKeepWorking()
	{
		var cache = new GlyphMaskCache(1 << 20);
		var strikeKey = new GlyphStrikeKey(5, Matrix3x2.Identity, 0, GlyphMaskMode.ExactArea, HintingMode.None, 0);
		GlyphMaskCache.Strike strike = cache.GetStrike(strikeKey);
		cache.Add(strike, 1, Mask(2, 2));
		cache.Clear();
		Assert.Equal(0, cache.Count);
		Assert.Equal(0, cache.SizeBytes);

		// A strike dropped while held is replaced on the next use.
		Assert.Null(cache.TryGet(strike, 1));
		GlyphMask again = cache.Add(strike, 1, Mask(2, 2));
		Assert.Same(again, cache.TryGet(cache.GetStrike(strikeKey), 1));
		Assert.False(cache.SweepIdle(long.MaxValue));
		Assert.Equal(0, cache.Count);
		Assert.Equal(0, cache.SizeBytes);
	}

	[Fact]
	public void HitsAndMissesAreCounted()
	{
		var cache = new GlyphMaskCache(1 << 20);
		var key = new GlyphMaskKey(1, 1, Matrix3x2.Identity, 0, 0, 0, GlyphMaskMode.BoxFilter);
		Assert.Null(cache.TryGet(key));
		cache.Add(key, Mask(2, 2));
		Assert.NotNull(cache.TryGet(key));
		cache.Record(3, 1);
		Assert.Equal(4, cache.Hits);
		Assert.Equal(2, cache.Misses);
	}

	private static GlyphMask Mask(int w, int h) => new GlyphMask(new byte[w * h], w, h, 0, 0);
}
