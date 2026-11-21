// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Concurrency.Tests;

/// <summary>
/// JPEG files decoded on first pixel access, and decoded at a reduced size by a <see cref="Graphics.DrawImage(Image, Rectangle)"/>
/// that shrinks them enough: the deferral must be invisible, also to several threads using one image.
/// </summary>
public class DeferredJpegTests
{
	private static readonly Lazy<byte[]> LargeJpeg = new(() => NoisyJpeg(900, 700, 1));
	private static readonly Lazy<byte[]> SmallJpeg = new(() => NoisyJpeg(640, 480, 2));

	private static byte[] Jpeg => TestInputs.Inputs.Jpeg;

	[Fact]
	public void HeaderFactsDoNotDecode()
	{
		using Bitmap eager = new(new MemoryStream(Jpeg));
		Touch(eager);
		using Bitmap lazy = new(new MemoryStream(Jpeg));
		Assert.True(lazy.IsDecodePending());
		Assert.Equal(eager.Width, lazy.Width);
		Assert.Equal(eager.Height, lazy.Height);
		Assert.Equal(eager.Size, lazy.Size);
		Assert.Equal(eager.PixelFormat, lazy.PixelFormat);
		Assert.Equal(eager.HorizontalResolution, lazy.HorizontalResolution);
		Assert.Equal(eager.VerticalResolution, lazy.VerticalResolution);
		Assert.Equal(eager.PhysicalDimension, lazy.PhysicalDimension);
		Assert.Equal(eager.Flags, lazy.Flags);
		Assert.Equal(eager.RawFormat, lazy.RawFormat);
		Assert.Equal(eager.PropertyIdList, lazy.PropertyIdList);
		Assert.Equal(eager.FrameDimensionsList, lazy.FrameDimensionsList);
		Assert.Equal(1, lazy.GetFrameCount(FrameDimension.Page));
		Assert.True(lazy.IsDecodePending());

		// Pixel access decodes, with the same pixels as the eager decode.
		Assert.Equal(eager.GetPixel(17, 33), lazy.GetPixel(17, 33));
		Assert.False(lazy.IsDecodePending());
		Assert.Equal(WorkloadInputs.HashPixels(eager), WorkloadInputs.HashPixels(lazy));
	}

	[Fact]
	public void CloneOfAPendingImageDecodesTheSameFile()
	{
		using Bitmap lazy = new(new MemoryStream(Jpeg));
		using Bitmap clone = (Bitmap)lazy.Clone();
		Assert.True(clone.IsDecodePending());
		Assert.Equal(lazy.PropertyIdList, clone.PropertyIdList);
		Assert.Equal(WorkloadInputs.HashPixels(lazy), WorkloadInputs.HashPixels(clone));
	}

	[Fact]
	public void DisposedPendingImageThrowsLikeAnyDisposedImage()
	{
		Bitmap lazy = new(new MemoryStream(Jpeg));
		lazy.Dispose();
		Assert.Throws<ArgumentException>(() => lazy.Width);
		Assert.Throws<ArgumentException>(() => lazy.PixelFormat);
		using Bitmap target = new(10, 10);
		using Graphics g = Graphics.FromImage(target);
		Assert.Throws<ArgumentException>(() => g.DrawImage(lazy, new Rectangle(0, 0, 10, 10)));
	}

	[Theory]
	[InlineData(InterpolationMode.HighQualityBicubic, PixelOffsetMode.HighQuality, 64)]
	[InlineData(InterpolationMode.HighQualityBicubic, PixelOffsetMode.None, 100)]
	[InlineData(InterpolationMode.HighQualityBilinear, PixelOffsetMode.HighQuality, 40)]
	[InlineData(InterpolationMode.HighQualityBicubic, PixelOffsetMode.HighQuality, 25)]
	public void ReducedDecodeDrawsLikeTheFullDecode(InterpolationMode mode, PixelOffsetMode offset, int width)
	{
		using Bitmap lazy = new(new MemoryStream(Jpeg));
		using Bitmap full = new(new MemoryStream(Jpeg));
		Touch(full);
		uint[] a = Pixels(Thumbnail(lazy, width, mode, offset));
		Assert.True(lazy.IsDecodePending());
		uint[] b = Pixels(Thumbnail(full, width, mode, offset));
		int worst = 0;
		for (int i = 0; i < a.Length; i++)
		{
			for (int c = 0; c < 24; c += 8)
			{
				worst = Math.Max(worst, Math.Abs((int)((a[i] >> c) & 255) - (int)((b[i] >> c) & 255)));
			}
		}

		Assert.True(worst <= 6, $"worst channel difference {worst}");
	}

	[Fact]
	public void LowQualityModesAndColorAdjustmentsUseTheFullDecode()
	{
		using Bitmap lazy = new(new MemoryStream(Jpeg));
		using Bitmap full = new(new MemoryStream(Jpeg));
		Touch(full);
		Assert.Equal(Pixels(Thumbnail(full, 64, InterpolationMode.Bilinear, PixelOffsetMode.None)), Pixels(Thumbnail(lazy, 64, InterpolationMode.Bilinear, PixelOffsetMode.None)));
		Assert.False(lazy.IsDecodePending());

		using Bitmap lazy2 = new(new MemoryStream(Jpeg));
		using ImageAttributes attributes = new();
		attributes.SetGamma(0.7f);
		Assert.Equal(Pixels(Thumbnail(full, 64, InterpolationMode.HighQualityBicubic, PixelOffsetMode.None, attributes)), Pixels(Thumbnail(lazy2, 64, InterpolationMode.HighQualityBicubic, PixelOffsetMode.None, attributes)));
		Assert.False(lazy2.IsDecodePending());
	}

	[Fact]
	public void ThreadsDrawAndDecodeOneSharedPendingImage()
	{
		// Readers draw thumbnails (reduced decodes at two scales, replacing each other in the cache) while others
		// read pixels (the full decode): every result is one of the single-threaded references.
		ulong full;
		ulong pixel;
		using (Bitmap reference = new(new MemoryStream(Jpeg)))
		{
			Touch(reference);
			full = WorkloadInputs.HashPixels(reference);
			pixel = (ulong)reference.GetPixel(500, 300).ToArgb();
		}

		ulong[] reduced = new ulong[2];
		ulong[] decoded = new ulong[2];
		using (Bitmap a = new(new MemoryStream(Jpeg)))
		{
			reduced[0] = Hash(Thumbnail(a, 48, InterpolationMode.HighQualityBicubic, PixelOffsetMode.HighQuality));
			reduced[1] = Hash(Thumbnail(a, 120, InterpolationMode.HighQualityBicubic, PixelOffsetMode.HighQuality));
			Touch(a);
			decoded[0] = Hash(Thumbnail(a, 48, InterpolationMode.HighQualityBicubic, PixelOffsetMode.HighQuality));
			decoded[1] = Hash(Thumbnail(a, 120, InterpolationMode.HighQualityBicubic, PixelOffsetMode.HighQuality));
		}

		for (int round = 0; round < 6; round++)
		{
			using Bitmap shared = new(new MemoryStream(Jpeg));
			TestInputs.OnThreads(12, t =>
			{
				for (int i = 0; i < 6; i++)
				{
					if (t % 4 == 3 && i == 2 + (round % 3))
					{
						Assert.Equal(pixel, (ulong)shared.GetPixel(500, 300).ToArgb());
						continue;
					}

					int size = (t + i) % 2;
					ulong hash = Hash(Thumbnail(shared, size == 0 ? 48 : 120, InterpolationMode.HighQualityBicubic, PixelOffsetMode.HighQuality));
					Assert.True(hash == reduced[size] || hash == decoded[size], $"thread {t} draw {i}: unexpected thumbnail");
					Assert.Equal(1024, shared.Width);
				}
			});

			Assert.Equal(full, WorkloadInputs.HashPixels(shared));
		}
	}

	[Fact]
	public void FileBytesSharedWithClonesOutliveTheOriginal()
	{
		byte[] jpeg = LargeJpeg.Value;
		// The file bytes of a large JPEG are pooled and owned by every image that may still decode them: the clones
		// of a pending image decode correctly after the original was decoded or disposed, in any order.
		ulong expected;
		using (Bitmap reference = new(new NonSeekableStream(jpeg)))
		{
			expected = WorkloadInputs.HashPixels(reference);
		}

		for (int order = 0; order < 4; order++)
		{
			Bitmap original = new(new MemoryStream(jpeg, writable: false));
			Bitmap first = (Bitmap)original.Clone();
			Bitmap second = (Bitmap)first.Clone();
			if (order % 2 == 0)
			{
				Touch(original);
			}

			original.Dispose();
			if (order >= 2)
			{
				Assert.Equal(expected, WorkloadInputs.HashPixels(second));
				second.Dispose();
				Assert.Equal(expected, WorkloadInputs.HashPixels(first));
				first.Dispose();
			}
			else
			{
				first.Dispose();

				// Churn the pool: other files may now reuse arrays that are free.
				for (int i = 0; i < 3; i++)
				{
					using Bitmap other = new(new MemoryStream(SmallJpeg.Value, writable: false));
					Touch(other);
				}

				Assert.Equal(expected, WorkloadInputs.HashPixels(second));
				second.Dispose();
			}
		}
	}

	[Fact]
	public void ReusedFileArraysNeverLeakTheirOldTail()
	{
		byte[] jpeg = LargeJpeg.Value;
		// A smaller file read into an array that held a larger one decodes exactly like the file alone: the decoder
		// stops at the file length, whatever the rest of the pooled array holds.
		byte[] small = SmallJpeg.Value;
		Assert.True(small.Length < jpeg.Length);
		ulong expected;
		using (Bitmap reference = new(new NonSeekableStream(small)))
		{
			expected = WorkloadInputs.HashPixels(reference);
		}

		for (int i = 0; i < 4; i++)
		{
			using (Bitmap large = new(new MemoryStream(jpeg, writable: false)))
			{
				Touch(large);
			}

			using Bitmap again = new(new MemoryStream(small, writable: false));
			Assert.Equal(expected, WorkloadInputs.HashPixels(again));
			using Image fromStream = Image.FromStream(new MemoryStream(small, writable: false));
			Assert.Equal(expected, WorkloadInputs.HashPixels((Bitmap)fromStream));
		}
	}

	[Fact]
	public void ThreadsCloneDecodeAndDisposeOnePendingImage()
	{
		byte[] jpeg = LargeJpeg.Value;
		ulong expected;
		using (Bitmap reference = new(new NonSeekableStream(jpeg)))
		{
			expected = WorkloadInputs.HashPixels(reference);
		}

		for (int round = 0; round < 4; round++)
		{
			Bitmap shared = new(new MemoryStream(jpeg, writable: false));
			ulong[] results = new ulong[12];
			Barrier barrier = new(12);
			TestInputs.OnThreads(12, t =>
			{
				barrier.SignalAndWait();
				if (t == 0)
				{
					// One thread decodes the original while the others clone it.
					Touch(shared);
				}

				using Bitmap clone = (Bitmap)shared.Clone();
				barrier.SignalAndWait();
				if (t == 1)
				{
					shared.Dispose();
				}

				results[t] = WorkloadInputs.HashPixels(clone);
			});

			Assert.All(results, r => Assert.Equal(expected, r));
		}
	}

	/// <summary>A JPEG of noise (so that it compresses badly: 85 000 bytes and more are read into a pooled array).</summary>
	internal static byte[] NoisyJpeg(int width, int height, int seed)
	{
		using Bitmap bitmap = new(width, height, PixelFormat.Format24bppRgb);
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, bitmap.PixelFormat);
		byte[] row = new byte[data.Stride];
		Random random = new(seed);
		for (int y = 0; y < height; y++)
		{
			random.NextBytes(row);
			System.Runtime.InteropServices.Marshal.Copy(row, 0, data.Scan0 + (y * data.Stride), row.Length);
		}

		bitmap.UnlockBits(data);
		using MemoryStream ms = new();
		bitmap.Save(ms, ImageFormat.Jpeg);
		Assert.True(ms.Length >= 85_000, $"{ms.Length} bytes");
		return ms.ToArray();
	}

	private static void Touch(Bitmap b)
	{
		BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, b.PixelFormat);
		b.UnlockBits(d);
	}

	private static Bitmap Thumbnail(Bitmap source, int width, InterpolationMode mode, PixelOffsetMode offset, ImageAttributes? attributes = null)
	{
		int height = source.Height * width / source.Width;
		Bitmap thumb = new(width, height, PixelFormat.Format24bppRgb);
		using Graphics g = Graphics.FromImage(thumb);
		g.InterpolationMode = mode;
		g.PixelOffsetMode = offset;
		g.CompositingMode = CompositingMode.SourceCopy;
		g.DrawImage(source, new Rectangle(0, 0, width, height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
		return thumb;
	}

	private static ulong Hash(Bitmap bitmap)
	{
		using (bitmap)
		{
			return WorkloadInputs.HashPixels(bitmap);
		}
	}

	private static uint[] Pixels(Bitmap bitmap)
	{
		using (bitmap)
		{
			uint[] result = new uint[bitmap.Width * bitmap.Height];
			for (int y = 0; y < bitmap.Height; y++)
			{
				for (int x = 0; x < bitmap.Width; x++)
				{
					result[(y * bitmap.Width) + x] = (uint)bitmap.GetPixel(x, y).ToArgb();
				}
			}

			return result;
		}
	}

	/// <summary>A stream that cannot seek: the image is read the plain way (an exact-length copy of the file).</summary>
	private sealed class NonSeekableStream : MemoryStream
	{
		public NonSeekableStream(byte[] data)
			: base(data, writable: false)
		{
		}

		public override bool CanSeek => false;
	}
}
