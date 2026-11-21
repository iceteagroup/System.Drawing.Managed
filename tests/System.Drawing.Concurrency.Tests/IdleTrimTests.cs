// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Svg.Filters;
using Xunit;

namespace System.Drawing.Concurrency.Tests;

/// <summary>
/// The idle release policy (<see cref="IdleTrimmer"/>): pools and caches give their memory back when the process is
/// idle, without a garbage collection, and keep it under steady load.
/// </summary>
[Collection("Pools")]
public class IdleTrimTests
{
	[Fact]
	public void IdleArraysAreDroppedOnTheInjectedClockWithoutACollection()
	{
		using FakeClock clock = new();
		int gen2 = GC.CollectionCount(2);

		byte[] array = LargeArrayPool<byte>.Rent(4 << 20);
		LargeArrayPool<byte>.Return(array);
		long pooled = LargeArrayPool.PooledBytes;
		Assert.True(pooled >= 4 << 20);

		// Not idle long enough: kept.
		clock.Advance(LargeArrayPool.MinIdleMilliseconds - 1);
		IdleTrimmer.Sweep();
		long kept = LargeArrayPool.PooledBytes;

		// Idle for the idle time: dropped, and nothing is left for the timer to do.
		clock.Advance(1);
		bool more = IdleTrimmer.Sweep();
		long after = LargeArrayPool.PooledBytes;

		// The pool also trims after a Gen2 collection. On a loaded machine the runtime can start one on its own; the
		// test then cannot tell the two rules apart and proves nothing either way.
		if (GC.CollectionCount(2) != gen2)
		{
			return;
		}

		Assert.Equal(pooled, kept);
		Assert.False(more);
		Assert.Equal(0, after);
	}

	[Fact]
	public void OptInCollectionRunsOnceAfterAnIdleSweepDroppedEnough()
	{
		using FakeClock clock = new();
		bool on = IdleTrimmer.CollectAfterIdleRelease;
		long threshold = IdleTrimmer.CollectThresholdBytes;
		try
		{
			IdleTrimmer.CollectThresholdBytes = 4 << 20;
			LargeArrayPool.TrimAll();
			LargeArrayPool.TakeIdleReleased();

			// Off (the default): an idle drop never collects.
			IdleTrimmer.CollectAfterIdleRelease = false;
			long before = IdleTrimmer.CollectCount;
			LargeArrayPool<byte>.Return(LargeArrayPool<byte>.Rent(6 << 20));
			clock.Advance(LargeArrayPool.MinIdleMilliseconds);
			IdleTrimmer.Sweep();
			IdleTrimmer.CollectIfReleased();
			Assert.Equal(before, IdleTrimmer.CollectCount);

			// On: below the threshold, nothing; at the threshold, one collection, and not again until more is dropped.
			IdleTrimmer.CollectAfterIdleRelease = true;
			LargeArrayPool<byte>.Return(LargeArrayPool<byte>.Rent(2 << 20));
			clock.Advance(LargeArrayPool.MinIdleMilliseconds);
			IdleTrimmer.Sweep();
			IdleTrimmer.CollectIfReleased();
			Assert.Equal(before, IdleTrimmer.CollectCount);

			LargeArrayPool<byte>.Return(LargeArrayPool<byte>.Rent(6 << 20));
			clock.Advance(LargeArrayPool.MinIdleMilliseconds);
			IdleTrimmer.Sweep();
			IdleTrimmer.CollectIfReleased();
			Assert.Equal(before + 1, IdleTrimmer.CollectCount);
			IdleTrimmer.Sweep();
			IdleTrimmer.CollectIfReleased();
			Assert.Equal(before + 1, IdleTrimmer.CollectCount);
		}
		finally
		{
			IdleTrimmer.CollectAfterIdleRelease = on;
			IdleTrimmer.CollectThresholdBytes = threshold;
			LargeArrayPool.TrimAll();
		}
	}

	[Fact]
	public void SteadyLoadKeepsReusingTheSameArrays()
	{
		using FakeClock clock = new();

		// A request every 2 s for 10 minutes with a sweep every 5 s: the pooled array is never reallocated.
		byte[] first = LargeArrayPool<byte>.Rent(3 << 20);
		LargeArrayPool<byte>.Return(first);
		for (int t = 0; t < 600_000; t += 1000)
		{
			clock.Set(t);
			if (t % 2000 == 0)
			{
				byte[] rented = LargeArrayPool<byte>.Rent(3 << 20);
				Assert.Same(first, rented);
				LargeArrayPool<byte>.Return(rented);
			}

			if (t % IdleTrimmer.DefaultPeriodMilliseconds == 0)
			{
				Assert.True(IdleTrimmer.Sweep());
			}
		}

		// A burst after a pause shorter than the idle time (since the last return, at 598 s) still finds it.
		clock.Set(598_000 + LargeArrayPool.MinIdleMilliseconds - 1);
		IdleTrimmer.Sweep();
		Assert.Same(first, LargeArrayPool<byte>.Rent(3 << 20));
	}

	[Fact]
	public void SharedGlyphCachesAndSvgPoolAreDroppedWhenIdle()
	{
		using FakeClock clock = new();

		// Fill the shared glyph caches through the public API.
		using (Bitmap bitmap = new(200, 40))
		using (Graphics g = Graphics.FromImage(bitmap))
		using (Font font = new(FontFamily.GenericSansSerif, 12))
		{
			g.DrawString("Idle glyphs 0123", font, Brushes.Black, 2, 2);
		}

		BufferPool.Give(new float[8192]);
		Assert.True(GlyphMaskCache.Shared.Count + GlyphOutlineCache.Shared.Count > 0);
		Assert.True(BufferPool.PooledFloats > 0);

		// The SVG pool and the arrays go after 10 s, glyphs only after 60 s.
		clock.Advance(Math.Max(LargeArrayPool.MinIdleMilliseconds, BufferPool.IdleMilliseconds));
		Assert.True(IdleTrimmer.Sweep());
		Assert.Equal(0, BufferPool.PooledFloats);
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
			// Used every 10 s (hits refresh the stamp from the sweep's coarse clock).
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
	public void TimerRunsOnlyWhileSomethingIsPooled()
	{
		int period = IdleTrimmer.PeriodMilliseconds;
		int idle = LargeArrayPool.MinIdleMilliseconds;
		int glyphMasks = GlyphMaskCache.IdleMilliseconds;
		int glyphOutlines = GlyphOutlineCache.IdleMilliseconds;
		int svg = BufferPool.IdleMilliseconds;
		IdleTrimmer.Stop();
		try
		{
			IdleTrimmer.PeriodMilliseconds = 50;
			LargeArrayPool.MinIdleMilliseconds = 200;
			GlyphMaskCache.IdleMilliseconds = GlyphOutlineCache.IdleMilliseconds = BufferPool.IdleMilliseconds = 200;
			LargeArrayPool.TrimAll();
			BufferPool.Clear();
			GlyphMaskCache.Shared.Clear();
			GlyphOutlineCache.Shared.Clear();
			Assert.False(IdleTrimmer.IsTimerRunning);

			// Returning an array starts the timer; once it was idle for the idle time the timer drops it and stops.
			int gen2 = GC.CollectionCount(2);
			LargeArrayPool<byte>.Return(LargeArrayPool<byte>.Rent(2 << 20));
			Assert.True(IdleTrimmer.IsTimerRunning);
			Assert.True(WaitFor(() => LargeArrayPool.PooledBytes == 0 && !IdleTrimmer.IsTimerRunning));
			if (GC.CollectionCount(2) == gen2)
			{
				// (A collection by someone else could also have done it; usually there is none.)
				Assert.Equal(0, LargeArrayPool.PooledBytes);
			}

			// And again: the timer restarts for the next burst.
			LargeArrayPool<float>.Return(LargeArrayPool<float>.Rent(1 << 20));
			Assert.True(IdleTrimmer.IsTimerRunning);
			Assert.True(WaitFor(() => LargeArrayPool.PooledBytes == 0 && !IdleTrimmer.IsTimerRunning));
		}
		finally
		{
			IdleTrimmer.PeriodMilliseconds = period;
			LargeArrayPool.MinIdleMilliseconds = idle;
			GlyphMaskCache.IdleMilliseconds = glyphMasks;
			GlyphOutlineCache.IdleMilliseconds = glyphOutlines;
			BufferPool.IdleMilliseconds = svg;
			IdleTrimmer.Stop();
		}
	}

	[Fact]
	public void ConcurrentReturnsNeverLeaveArraysWithoutATimer()
	{
		// Many threads return arrays while the timer sweeps and stops: at the end, whatever is pooled has a timer.
		int period = IdleTrimmer.PeriodMilliseconds;
		int idle = LargeArrayPool.MinIdleMilliseconds;
		IdleTrimmer.Stop();
		try
		{
			IdleTrimmer.PeriodMilliseconds = 1;
			LargeArrayPool.MinIdleMilliseconds = 1;
			Parallel.For(0, 4000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
			{
				byte[] a = LargeArrayPool<byte>.Rent((1 << 20) + ((i % 7) << 16));
				LargeArrayPool<byte>.Return(a);
			});

			// Only the timer can drop what the last returns left (no collection is induced here).
			Assert.True(WaitFor(() => LargeArrayPool.PooledBytes == 0 && !IdleTrimmer.IsTimerRunning));
		}
		finally
		{
			IdleTrimmer.PeriodMilliseconds = period;
			LargeArrayPool.MinIdleMilliseconds = idle;
			IdleTrimmer.Stop();
		}
	}

	private static bool WaitFor(Func<bool> condition)
	{
		Stopwatch sw = Stopwatch.StartNew();
		while (sw.ElapsedMilliseconds < 15_000)
		{
			if (condition())
			{
				return true;
			}

			Thread.Sleep(10);
		}

		return condition();
	}

	/// <summary>Replaces the trimmer's clock and stops its timer for the life of the instance; starts empty.</summary>
	private sealed class FakeClock : IDisposable
	{
		private readonly long start = Environment.TickCount64;
		private long now;

		public FakeClock()
		{
			this.now = this.start;
			IdleTrimmer.Stop();
			IdleTrimmer.TimerEnabled = false;
			IdleTrimmer.Clock = () => Interlocked.Read(ref this.now);
			Clear();
			IdleTrimmer.Sweep();
		}

		public void Advance(long milliseconds) => Interlocked.Add(ref this.now, milliseconds);

		public void Set(long milliseconds) => Interlocked.Exchange(ref this.now, this.start + milliseconds);

		public void Dispose()
		{
			Clear();
			IdleTrimmer.Clock = static () => Environment.TickCount64;
			IdleTrimmer.TimerEnabled = true;

			// Puts the coarse clock back on the real one.
			IdleTrimmer.Sweep();
		}

		private static void Clear()
		{
			LargeArrayPool.TrimAll();
			BufferPool.Clear();
			GlyphMaskCache.Shared.Clear();
			GlyphOutlineCache.Shared.Clear();
		}
	}
}
