// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Numerics;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.OpenType;

public class CacheTests
{
	private static OpenTypeFace Face() => FontFile.Load(TrueTypeTests.Basic().Build()).GetFace(0);

	[Fact]
	public void CachesUnscaledOutlines()
	{
		var cache = new GlyphOutlineCache();
		OpenTypeFace face = Face();
		GlyphOutline a = cache.GetUnscaled(face, 1);
		GlyphOutline b = cache.GetUnscaled(face, 1);
		Assert.Same(a, b);
		Assert.Equal(1, cache.Hits);
		Assert.Equal(1, cache.Misses);
		Assert.Equal(new RectangleF(100, 0, 400, 400), a.Bounds);
	}

	[Fact]
	public void SmallSizesAreCachedPerBucketAndScaled()
	{
		var cache = new GlyphOutlineCache();
		OpenTypeFace face = Face();
		GlyphOutline outline = cache.Get(face, 1, 10, out Matrix3x2 toPixels);
		var sink = new RecordingSink();
		outline.Replay(sink, toPixels);
		Assert.Equal("M1,0 L5,0 L5,-4 L1,-4 Z", sink.ToString());

		// 10.1 px rounds to a different bucket (1/4 px); 10.05 shares the 10 px bucket with a residual scale.
		cache.Get(face, 1, 10.05F, out Matrix3x2 residual);
		Assert.Equal(1, cache.Hits);
		Assert.Equal(10.05F / 10F, residual.M11, 5);
		cache.Get(face, 1, 10.25F, out _);
		Assert.Equal(2, cache.Misses);
		Assert.Equal(2, cache.Count);

		// Large sizes share the unscaled entry.
		GlyphOutline big = cache.Get(face, 1, 500, out Matrix3x2 large);
		Assert.Same(cache.GetUnscaled(face, 1), big);
		Assert.Equal(0.5F, large.M11, 5);
		Assert.Equal(-0.5F, large.M22, 5);
	}

	[Fact]
	public void MemoryCapEvictsLeastRecentlyUsed()
	{
		var cache = new GlyphOutlineCache(capacityBytes: 400);
		OpenTypeFace face = Face();
		for (int g = 1; g <= 7; g++)
		{
			cache.GetUnscaled(face, g);
		}

		Assert.True(cache.SizeBytes <= 400 || cache.Count == 1);
		Assert.True(cache.Count < 7);

		cache.Remove(face);
		Assert.Equal(0, cache.Count);
		Assert.Equal(0, cache.SizeBytes);
	}

	[SkippableFact]
	public void ConcurrentUseIsSafe()
	{
		OpenTypeFace? face = TestFonts.Load("DejaVuSans.ttf");
		if (face is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		var cache = new GlyphOutlineCache(256 * 1024);
		Parallel.For(0, 8, t =>
		{
			for (int i = 0; i < 2000; i++)
			{
				int g = ((i * 7) + t) % face.GlyphCount;
				GlyphOutline o = cache.Get(face, g, 8 + (i % 40), out _);
				Assert.NotNull(o);
			}
		});

		Assert.True(cache.SizeBytes <= 256 * 1024 + 64 * 1024);
	}
}
