// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;
using Xunit;

namespace System.Drawing.Concurrency.Tests;

/// <summary>
/// The idle release of the shared glyph caches (<see cref="IdleTrimmer"/>): what stayed unused is dropped when the caches
/// are used again, without a timer or a garbage collection; what is used is kept.
/// </summary>
[Collection("Pools")]
public class IdleTrimTests
{
	[Fact]
	public void SharedGlyphCachesAreDroppedWhenIdle()
	{
		using FakeClock clock = new();
		DrawGlyphs("Idle glyphs 0123");
		Assert.True(GlyphMaskCache.Shared.Count + GlyphOutlineCache.Shared.Count > 0);

		clock.Advance(Math.Min(GlyphMaskCache.IdleMilliseconds, GlyphOutlineCache.IdleMilliseconds) - 1);
		Assert.True(IdleTrimmer.Sweep());
		Assert.True(GlyphMaskCache.Shared.Count + GlyphOutlineCache.Shared.Count > 0);

		clock.Advance(Math.Max(GlyphMaskCache.IdleMilliseconds, GlyphOutlineCache.IdleMilliseconds));
		Assert.False(IdleTrimmer.Sweep());
		Assert.Equal(0, GlyphMaskCache.Shared.Count);
		Assert.Equal(0, GlyphOutlineCache.Shared.Count);
	}

	[Fact]
	public void RecentlyUsedGlyphsSurviveTheSweep()
	{
		using FakeClock clock = new();
		using Font font = new(FontFamily.GenericSansSerif, 12);
		using Bitmap bitmap = new(200, 40);
		using Graphics g = Graphics.FromImage(bitmap);
		g.DrawString("ABC", font, Brushes.Black, 2, 2);
		for (int i = 0; i < 20; i++)
		{
			// Used every 10 s: the hits refresh the stamps.
			clock.Advance(10_000);
			IdleTrimmer.Sweep();
			g.DrawString("ABC", font, Brushes.Black, 2, 2);
		}

		Assert.True(GlyphMaskCache.Shared.Count + GlyphOutlineCache.Shared.Count > 0);
		clock.Advance(GlyphMaskCache.IdleMilliseconds + 10_000);
		IdleTrimmer.Sweep();
		Assert.Equal(0, GlyphMaskCache.Shared.Count + GlyphOutlineCache.Shared.Count);
	}

	[Fact]
	public void TheNextUseSweepsWhatStayedIdle()
	{
		using FakeClock clock = new();
		IdleTrimmer.AutoSweep = true;
		DrawGlyphs("Old glyphs");
		int old = GlyphMaskCache.Shared.Count;
		long sweeps = IdleTrimmer.SweepCount;

		// Nothing happens while the caches are not used, however long.
		clock.Advance(GlyphMaskCache.IdleMilliseconds + IdleTrimmer.PeriodMilliseconds);
		int idle = GlyphMaskCache.Shared.Count;
		long idleSweeps = IdleTrimmer.SweepCount;

		// The next use that stores something sweeps: the old glyphs go, the new ones stay.
		DrawGlyphs("xyz");
		int afterUse = GlyphMaskCache.Shared.Count;
		long useSweeps = IdleTrimmer.SweepCount;

		// Within the period no other sweep runs.
		clock.Advance(IdleTrimmer.PeriodMilliseconds - 1);
		DrawGlyphs("QRS");
		long laterSweeps = IdleTrimmer.SweepCount;

		Assert.True(old > 0);
		Assert.Equal(old, idle);
		Assert.Equal(sweeps, idleSweeps);
		Assert.Equal(sweeps + 1, useSweeps);
		Assert.True(afterUse > 0 && afterUse < old);
		Assert.Equal(useSweeps, laterSweeps);
	}

	[Fact]
	public void ConcurrentTextSweepsWithoutATimer()
	{
		// Many threads draw text while some of them sweep: no deadlock, and the cache stays within its budget.
		int period = IdleTrimmer.PeriodMilliseconds;
		try
		{
			IdleTrimmer.PeriodMilliseconds = 1;
			Parallel.For(0, 400, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => DrawGlyphs("Text " + (i % 37), 9 + (i % 5)));
			Assert.True(GlyphMaskCache.Shared.SizeBytes <= GlyphMaskCache.Shared.CapacityBytes);
		}
		finally
		{
			IdleTrimmer.PeriodMilliseconds = period;
		}
	}

	private static void DrawGlyphs(string text, float size = 12)
	{
		using Bitmap bitmap = new(200, 40);
		using Graphics g = Graphics.FromImage(bitmap);
		using Font font = new(FontFamily.GenericSansSerif, size);
		g.DrawString(text, font, Brushes.Black, 2, 2);
	}

	/// <summary>Replaces the trimmer's clock and turns its automatic sweeps off for the life of the instance; starts empty.</summary>
	private sealed class FakeClock : IDisposable
	{
		private long now = Environment.TickCount64;

		public FakeClock()
		{
			IdleTrimmer.AutoSweep = false;
			IdleTrimmer.Clock = () => Interlocked.Read(ref this.now);
			Clear();
			IdleTrimmer.Sweep();
		}

		public void Advance(long milliseconds) => Interlocked.Add(ref this.now, milliseconds);

		public void Dispose()
		{
			Clear();
			IdleTrimmer.Clock = null;
			IdleTrimmer.AutoSweep = true;
		}

		private static void Clear()
		{
			GlyphMaskCache.Shared.Clear();
			GlyphOutlineCache.Shared.Clear();
		}
	}
}
