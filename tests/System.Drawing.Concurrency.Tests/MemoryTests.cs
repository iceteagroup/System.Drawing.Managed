// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Concurrency.Tests;

/// <summary>The GDI+ guarantee that a new bitmap is cleared.</summary>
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
			// The converted copy of a lock is a rented buffer: leave secrets in it.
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
