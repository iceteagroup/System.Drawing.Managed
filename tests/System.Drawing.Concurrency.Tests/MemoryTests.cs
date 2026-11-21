// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Memory;
using System.Drawing.Imaging;
using System.Drawing.Svg.Filters;
using Xunit;

namespace System.Drawing.Concurrency.Tests;

/// <summary>The bounded pools, and the GDI+ guarantee that a new bitmap is cleared even when it reuses pooled memory.</summary>
[Collection("Pools")]
public class MemoryTests
{
	[Fact]
	public void NewBitmapsAreClearedAfterDirtyBitmapsOfTheSameSizeAreDisposed()
	{
		foreach ((int w, int h, PixelFormat f) in new[] { (512, 512, PixelFormat.Format32bppArgb), (700, 500, PixelFormat.Format24bppRgb), (2000, 600, PixelFormat.Format8bppIndexed) })
		{
			for (int i = 0; i < 3; i++)
			{
				using (Bitmap dirty = new(w, h, f))
				{
					Fill(dirty, 0xA5);
				}

				using Bitmap fresh = new(w, h, f);
				Assert.True(IsZero(fresh), $"{w}x{h} {f}");
			}
		}
	}

	[Fact]
	public void NewBitmapsOnOtherThreadsNeverSeePixelsOfDisposedOnes()
	{
		long violations = 0;
		DateTime end = DateTime.UtcNow.AddSeconds(2);
		TestInputs.OnThreads(8, t =>
		{
			while (DateTime.UtcNow < end)
			{
				if (t % 2 == 0)
				{
					using Bitmap dirty = new(640, 480, PixelFormat.Format32bppArgb);
					Fill(dirty, 0x5A);
				}
				else
				{
					using Bitmap fresh = new(640, 480, PixelFormat.Format32bppArgb);
					if (!IsZero(fresh))
					{
						Interlocked.Increment(ref violations);
					}
				}
			}
		});

		Assert.Equal(0, violations);
	}

	[Fact]
	public unsafe void WriteOnlyLockInAnotherFormatIsCleared()
	{
		using (Bitmap dirty = new(1024, 300, PixelFormat.Format32bppArgb))
		{
			// The converted copy of a lock comes from a pool: leave secrets in it.
			BitmapData secret = dirty.LockBits(new Rectangle(0, 0, 1024, 300), ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);
			new Span<byte>((void*)secret.Scan0, secret.Stride * 300).Fill(0x77);
			dirty.UnlockBits(secret);
		}

		using Bitmap bitmap = new(1024, 300, PixelFormat.Format32bppArgb);
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, 1024, 300), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
		try
		{
			Assert.True(new ReadOnlySpan<byte>((void*)data.Scan0, data.Stride * 300).IndexOfAnyExcept((byte)0) < 0);
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
	}

	[Fact]
	public void LargePoolIgnoresADoubleReturn()
	{
		LargeArrayPool.TrimAll();
		byte[] array = LargeArrayPool<byte>.Rent(3 << 20);
		LargeArrayPool<byte>.Return(array);
		LargeArrayPool<byte>.Return(array);
		Assert.Equal(1, LargeArrayPool<byte>.Count);
		byte[] a = LargeArrayPool<byte>.Rent(3 << 20);
		byte[] b = LargeArrayPool<byte>.Rent(3 << 20);
		Assert.NotSame(a, b);
		LargeArrayPool<byte>.Return(a);
		LargeArrayPool<byte>.Return(b);
		LargeArrayPool.TrimAll();
		Assert.Equal(0, LargeArrayPool.PooledBytes);
	}

	[Fact]
	public void LargePoolClearsReusedExactArraysAndRoundsLargeRentals()
	{
		LargeArrayPool.TrimAll();
		byte[] exact = LargeArrayPool<byte>.RentExact(2_000_000, clear: true);
		Assert.Equal(2_000_000, exact.Length);
		exact[12345] = 9;
		LargeArrayPool<byte>.ReturnExact(exact);
		byte[] again = LargeArrayPool<byte>.RentExact(2_000_000, clear: true);
		Assert.Same(exact, again);
		Assert.Equal(0, again[12345]);

		float[] rounded = LargeArrayPool<float>.Rent(1_000_001);
		Assert.True(rounded.Length >= 1_000_001 && rounded.Length <= 1_000_001 * 9 / 8 + 1);
		LargeArrayPool<float>.Return(rounded);

		// Small rentals go to the shared pool.
		int[] small = LargeArrayPool<int>.Rent(100);
		LargeArrayPool<int>.Return(small);
		LargeArrayPool.TrimAll();
	}

	[Fact]
	public void LargePoolStaysWithinItsBudgetUnderConcurrentUse()
	{
		LargeArrayPool.TrimAll();
		long max = 0;
		TestInputs.OnThreads(8, t =>
		{
			Random random = new(t);
			for (int i = 0; i < 200; i++)
			{
				byte[] a = LargeArrayPool<byte>.Rent(random.Next(1 << 20, 24 << 20));
				float[] b = LargeArrayPool<float>.Rent(random.Next(1 << 18, 4 << 20));
				a[0] = 1;
				b[0] = 1;
				LargeArrayPool<byte>.Return(a);
				LargeArrayPool<float>.Return(b);
				long pooled = LargeArrayPool.PooledBytes;
				InterlockedMax(ref max, pooled);
			}
		});

		Assert.True(max <= LargeArrayPool.MaxPooledBytes, $"{max} > {LargeArrayPool.MaxPooledBytes}");
		LargeArrayPool.TrimAll();
		Assert.Equal(0, LargeArrayPool.PooledBytes);
	}

	[Fact]
	public void LargePoolIsTrimmedByFullCollections()
	{
		int idle = LargeArrayPool.MinIdleMilliseconds;
		LargeArrayPool.MinIdleMilliseconds = 0;
		try
		{
			LargeArrayPool.TrimAll();
			LargeArrayPool<byte>.Return(LargeArrayPool<byte>.Rent(5 << 20));
			Assert.True(LargeArrayPool.PooledBytes > 0);

			// Arrays not reused for two Gen2 collections (and the idle time, 0 here) are dropped.
			for (int i = 0; i < 6 && LargeArrayPool.PooledBytes > 0; i++)
			{
				GC.Collect(2, GCCollectionMode.Forced, blocking: true);
				GC.WaitForPendingFinalizers();
			}

			Assert.Equal(0, LargeArrayPool.PooledBytes);
		}
		finally
		{
			LargeArrayPool.MinIdleMilliseconds = idle;
		}
	}

	[Fact]
	public void HugeArraysDoNotEvictSmallerOnes()
	{
		// A one-off array of more than a quarter of the budget is kept only when it fits: it never drops the
		// arrays that are reused.
		LargeArrayPool.TrimAll();
		long budget = LargeArrayPool.MaxPooledBytes;
		int small = (int)(budget / 8);
		List<byte[]> kept = new();
		for (int i = 0; i < 7; i++)
		{
			kept.Add(LargeArrayPool<byte>.RentExact(small + i, clear: false));
		}

		foreach (byte[] array in kept)
		{
			LargeArrayPool<byte>.ReturnExact(array);
		}

		long before = LargeArrayPool.PooledBytes;
		LargeArrayPool<byte>.ReturnExact(new byte[(budget / 4) + 1]);
		Assert.Equal(before, LargeArrayPool.PooledBytes);
		foreach (byte[] array in kept)
		{
			Assert.Same(array, LargeArrayPool<byte>.RentExact(array.Length, clear: false));
		}

		// With room, it is kept; another huge array takes the place of an older one.
		LargeArrayPool.TrimAll();
		byte[] huge = new byte[(budget / 4) + 1];
		byte[] other = new byte[(budget * 2 / 5) + 1];
		byte[] third = new byte[(budget * 2 / 5) + 2];
		LargeArrayPool<byte>.ReturnExact(huge);
		LargeArrayPool<byte>.ReturnExact(other);
		LargeArrayPool<byte>.ReturnExact(third);
		Assert.NotSame(huge, LargeArrayPool<byte>.RentExact(huge.Length, clear: false));
		Assert.Same(other, LargeArrayPool<byte>.RentExact(other.Length, clear: false));
		Assert.Same(third, LargeArrayPool<byte>.RentExact(third.Length, clear: false));
		LargeArrayPool.TrimAll();
	}

	[Fact]
	public void LargePoolKeepsRecentlyUsedArraysOverFullCollections()
	{
		// Frequent Gen2 collections (induced ones, as a benchmark harness makes between iterations, or large-object
		// allocations) must not drop arrays that are in use every few milliseconds: they are kept for
		// MinIdleMilliseconds.
		Assert.True(LargeArrayPool.MinIdleMilliseconds >= 1000);
		LargeArrayPool.TrimAll();
		using var pins = new ArrayPins();
		short[] array = LargeArrayPool<short>.RentPinned(1 << 20, clear: false, pins);
		LargeArrayPool<short>.ReturnPinned(array);
		for (int i = 0; i < 4; i++)
		{
			GC.Collect(2, GCCollectionMode.Forced, blocking: true);
			GC.WaitForPendingFinalizers();
		}

		short[] again = LargeArrayPool<short>.RentPinned(1 << 20, clear: false, pins);
		if (!Gen2GcCallback.IsMemoryPressureHigh())
		{
			// Under high memory load (a busy test machine) every collection drops everything, as it should.
			Assert.Same(array, again);
		}

		LargeArrayPool<short>.ReturnPinned(again);
		LargeArrayPool.TrimAll();
	}

	[Fact]
	public void RepeatedJpegLoadsReuseTheFileTheRasterAndTheDecoderBuffers()
	{
		// Load, decode, thumbnail and dispose the same large JPEG again and again: once warm, the file bytes, the
		// raster, the decoder planes and the thumbnail's sampler come from the pools (GetThumbnailImage with the
		// default bilinear filter converts two source rows at a time, not a 32 bpp copy of the image).
		byte[] jpeg = DeferredJpegTests.NoisyJpeg(900, 700, 3);
		long raster = 0;
		long allocated = 0;
		for (int i = 0; i < 8; i++)
		{
			long before = GC.GetAllocatedBytesForCurrentThread();
			using (Bitmap bitmap = new(new MemoryStream(jpeg, writable: false)))
			{
				BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, bitmap.PixelFormat);
				raster = (long)data.Stride * data.Height;
				bitmap.UnlockBits(data);
				using Image thumb = bitmap.GetThumbnailImage(64, 48, null, IntPtr.Zero);
			}

			if (i >= 4)
			{
				allocated = Math.Max(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
			}
		}

		if (!Gen2GcCallback.IsMemoryPressureHigh())
		{
			Assert.True(allocated < Math.Min(raster, jpeg.Length) / 2, $"{allocated} bytes per load (raster {raster}, file {jpeg.Length})");
		}

		LargeArrayPool.TrimAll();
	}

	[Theory]
	[InlineData(0L, 64L << 20)]
	[InlineData(1L << 30, 64L << 20)]
	[InlineData(4L << 30, 128L << 20)]
	[InlineData(16L << 30, 256L << 20)]
	public void DefaultBudgetScalesWithAvailableMemory(long available, long expected)
	{
		Assert.Equal(expected, LargeArrayPool.DefaultLimit(available));
	}

	[Theory]
	[InlineData(PixelFormat.Format24bppRgb)]
	[InlineData(PixelFormat.Format32bppArgb)]
	[InlineData(PixelFormat.Format8bppIndexed)]
	public void BitmapsInLongerPooledArraysBehaveExactlyLikeExactOnes(PixelFormat format)
	{
		// Bitmap memory comes from size classes: a bitmap may get a pooled array up to 20% longer than its pixels,
		// whose tail held another image. Nothing may read or write past the pixels: every result equals the one made
		// in an exact-length array, and the tail of the array is still zero afterwards.
		const int W = 333, H = 401;
		LargeArrayPool.TrimAll();
		Results reference = Exercise(format, W, H);

		int stride = ((((W * Image.GetPixelFormatSize(format)) + 31) / 32) * 4);
		int pixels = stride * H;
		for (int extra = 1; extra <= pixels / 5; extra += pixels / 13)
		{
			LargeArrayPool.TrimAll();
			byte[] dirty = new byte[pixels + extra];
			dirty.AsSpan().Fill(0xC3);
			LargeArrayPool<byte>.ReturnExact(dirty);
			Results actual = Exercise(format, W, H, dirty);
			Assert.True(actual.UsedDirty, $"the bitmap did not reuse the {pixels + extra}-byte array");
			Assert.Equal(reference.Png, actual.Png);
			Assert.Equal(reference.Bmp, actual.Bmp);
			Assert.Equal(reference.Jpeg, actual.Jpeg);
			Assert.Equal(reference.Locked, actual.Locked);
			Assert.Equal(reference.Clone, actual.Clone);
			Assert.Equal(reference.Rotated, actual.Rotated);
			Assert.Equal(reference.Drawn, actual.Drawn);
			Assert.True(actual.TailZero, "the tail of the array was written");
		}

		LargeArrayPool.TrimAll();
	}

	[Fact]
	public void ManySmallChunksAreKeptUpToTheBudget()
	{
		// A progressive JPEG keeps its coefficients in 2 MB chunks (26 for a 5000 x 3500 photo, per decode). The pool
		// used to keep at most 32 arrays per element type, so with a few decodes at once most chunks were dropped and
		// reallocated on the pinned heap (1.6 GB of garbage per 256 LoadResizeSave operations on 16 threads).
		LargeArrayPool.TrimAll();
		int count = (int)Math.Min(100, (LargeArrayPool.MaxPooledBytes / (2 << 20)) - 1);
		List<short[]> chunks = new();
		using var pins = new ArrayPins();
		for (int i = 0; i < count; i++)
		{
			chunks.Add(LargeArrayPool<short>.RentPinned(1 << 20, clear: false, pins));
		}

		foreach (short[] chunk in chunks)
		{
			LargeArrayPool<short>.ReturnPinned(chunk);
		}

		Assert.Equal(count, LargeArrayPool<short>.Count);
		LargeArrayPool.TrimAll();
	}

	[Fact]
	public void DifferentPhotoSizesReuseEachOthersMemory()
	{
		// Rasters of nearby sizes (here 6% apart) share pooled arrays instead of each needing its exact length.
		LargeArrayPool.TrimAll();
		byte[] first;
		using (Bitmap a = new(1500, 1000, PixelFormat.Format24bppRgb))
		{
			first = GetArray(a);
		}

		using Bitmap b = new(1460, 990, PixelFormat.Format24bppRgb);
		Assert.Same(first, GetArray(b));
		Assert.True(IsZero(b));
		LargeArrayPool.TrimAll();
	}

	private static byte[] GetArray(Bitmap bitmap)
		=> ((System.Drawing.Engine.Pixels.PixelBuffer)typeof(Image).GetProperty("Raster", Reflection.BindingFlags.Instance | Reflection.BindingFlags.NonPublic)!.GetValue(bitmap)!).Data;

	private static Results Exercise(PixelFormat format, int w, int h, byte[]? dirty = null)
	{
		Results r = new();
		using Bitmap bitmap = new(w, h, format);
		byte[] array = GetArray(bitmap);
		r.UsedDirty = dirty != null && ReferenceEquals(array, dirty);
		if (format == PixelFormat.Format8bppIndexed)
		{
			BitmapData data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, format);
			byte[] row = new byte[w];
			for (int y = 0; y < h; y++)
			{
				for (int x = 0; x < w; x++)
				{
					row[x] = (byte)((x * 7) + (y * 3));
				}

				Runtime.InteropServices.Marshal.Copy(row, 0, data.Scan0 + (y * data.Stride), w);
			}

			bitmap.UnlockBits(data);
		}
		else
		{
			using Graphics g = Graphics.FromImage(bitmap);
			g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
			using Drawing2D.LinearGradientBrush brush = new(new Rectangle(0, 0, w, h), Color.Navy, Color.Orange, 35f);
			g.FillEllipse(brush, -20, 10, w + 10, h - 5);
			g.DrawLine(Pens.Black, 0, h - 1, w - 1, 0);
		}

		r.Png = Save(bitmap, ImageFormat.Png);
		r.Bmp = Save(bitmap, ImageFormat.Bmp);
		r.Jpeg = format == PixelFormat.Format8bppIndexed ? Array.Empty<byte>() : Save(bitmap, ImageFormat.Jpeg);
		BitmapData locked = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, format);
		r.Locked = new byte[locked.Stride * h];
		Runtime.InteropServices.Marshal.Copy(locked.Scan0, r.Locked, 0, r.Locked.Length);
		bitmap.UnlockBits(locked);
		using (Bitmap clone = (Bitmap)bitmap.Clone())
		{
			r.Clone = Save(clone, ImageFormat.Png);
		}

		using (Bitmap rotated = (Bitmap)bitmap.Clone())
		{
			rotated.RotateFlip(RotateFlipType.Rotate90FlipX);
			r.Rotated = Save(rotated, ImageFormat.Png);
		}

		using (Bitmap target = new(w + 20, h + 20, PixelFormat.Format32bppArgb))
		using (Graphics g = Graphics.FromImage(target))
		{
			g.InterpolationMode = Drawing2D.InterpolationMode.Bilinear;
			g.DrawImage(bitmap, new Rectangle(3, 4, w + 9, h + 11));
			g.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic;
			g.DrawImage(bitmap, new Rectangle(0, 0, w / 3, h / 3));
			r.Drawn = Save(target, ImageFormat.Png);
		}

		int logical = ((((w * Image.GetPixelFormatSize(format)) + 31) / 32) * 4) * h;
		r.TailZero = array.AsSpan(logical).IndexOfAnyExcept((byte)0) < 0;
		return r;
	}

	private static byte[] Save(Image image, ImageFormat format)
	{
		using MemoryStream ms = new();
		image.Save(ms, format);
		return ms.ToArray();
	}

	private sealed class Results
	{
		public bool UsedDirty { get; set; }

		public bool TailZero { get; set; }

		public byte[] Png { get; set; } = Array.Empty<byte>();

		public byte[] Bmp { get; set; } = Array.Empty<byte>();

		public byte[] Jpeg { get; set; } = Array.Empty<byte>();

		public byte[] Locked { get; set; } = Array.Empty<byte>();

		public byte[] Clone { get; set; } = Array.Empty<byte>();

		public byte[] Rotated { get; set; } = Array.Empty<byte>();

		public byte[] Drawn { get; set; } = Array.Empty<byte>();
	}

	[Fact]
	public void SvgBufferPoolIsBoundedForManyDistinctSizes()
	{
		BufferPool.Clear();
		for (int i = 0; i < 2000; i++)
		{
			BufferPool.Give(new float[4096 + (i * 997)]);
		}

		Assert.True(BufferPool.PooledFloats <= 16L << 20);
		BufferPool.Clear();
		Assert.Equal(0, BufferPool.PooledFloats);
	}

	private static void InterlockedMax(ref long target, long value)
	{
		long current = Interlocked.Read(ref target);
		while (value > current)
		{
			long seen = Interlocked.CompareExchange(ref target, value, current);
			if (seen == current)
			{
				return;
			}

			current = seen;
		}
	}

	private static unsafe void Fill(Bitmap bitmap, byte value)
	{
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.WriteOnly, bitmap.PixelFormat);
		try
		{
			new Span<byte>((void*)data.Scan0, data.Stride * bitmap.Height).Fill(value);
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
	}

	private static unsafe bool IsZero(Bitmap bitmap)
	{
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, bitmap.PixelFormat);
		try
		{
			int rowBytes = ((bitmap.Width * Image.GetPixelFormatSize(bitmap.PixelFormat)) + 7) / 8;
			for (int y = 0; y < bitmap.Height; y++)
			{
				if (new ReadOnlySpan<byte>((byte*)data.Scan0 + ((nint)y * data.Stride), rowBytes).IndexOfAnyExcept((byte)0) >= 0)
				{
					return false;
				}
			}

			return true;
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
	}
}
