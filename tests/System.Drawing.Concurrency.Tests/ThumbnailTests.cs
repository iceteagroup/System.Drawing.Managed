// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Concurrency.Tests;

/// <summary>
/// <see cref="Image.GetThumbnailImage"/> of JPEG files with an EXIF thumbnail: the embedded thumbnail is used and the
/// image is not decoded; a missing, damaged or out-of-range thumbnail falls back to the image; malformed EXIF data
/// never throws anything but the GDI+ load exception.
/// </summary>
public class ThumbnailTests
{
	private static readonly byte[] Photo = Encode(2000, 1500, (x, y) => x < 1000 ? Color.Red : Color.Lime);

	private static readonly byte[] Small = Encode(160, 120, (x, y) => y < 60 ? Color.Blue : Color.Yellow);

	[Fact]
	public void EmbeddedThumbnailIsScaledAndTheImageIsNotDecoded()
	{
		using Bitmap image = new(new MemoryStream(WorkloadInputs.WithExifThumbnail(Photo, Small)));
		Assert.True(image.IsDecodePending());
		long before = GC.GetAllocatedBytesForCurrentThread();
		using Image thumb = image.GetThumbnailImage(80, 60, null, IntPtr.Zero);
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
		Assert.True(image.IsDecodePending());
		Assert.Equal(new Size(80, 60), thumb.Size);
		Assert.Equal(PixelFormat.Format32bppPArgb, thumb.PixelFormat);

		// Blue over yellow (the thumbnail), not red | green (the image).
		using Bitmap pixels = new(thumb);
		AssertClose(Color.Blue, pixels.GetPixel(20, 15));
		AssertClose(Color.Yellow, pixels.GetPixel(60, 45));

		// A decode of the 2000 × 1500 image alone needs 9 MB of pixels.
		Assert.True(allocated < 1 << 20, $"{allocated} bytes allocated");
	}

	[Fact]
	public void ThumbnailIsStretchedToTheRequestedSize()
	{
		using Bitmap image = new(new MemoryStream(WorkloadInputs.WithExifThumbnail(Photo, Small)));
		using Image square = image.GetThumbnailImage(50, 50, null, IntPtr.Zero);
		using Bitmap pixels = new(square);
		Assert.Equal(new Size(50, 50), square.Size);
		AssertClose(Color.Blue, pixels.GetPixel(25, 10));
		AssertClose(Color.Yellow, pixels.GetPixel(25, 40));
	}

	[Fact]
	public void OwnSizeReturnsTheDecodedThumbnail()
	{
		// As GDI+: sizes 0 x 0 or the thumbnail's own size give the decoded thumbnail itself (24bpp RGB).
		using Bitmap image = new(new MemoryStream(WorkloadInputs.WithExifThumbnail(Photo, Small)));
		using Image own = image.GetThumbnailImage(0, 0, null, IntPtr.Zero);
		Assert.Equal(new Size(160, 120), own.Size);
		Assert.Equal(PixelFormat.Format24bppRgb, own.PixelFormat);
		using Image same = image.GetThumbnailImage(160, 120, null, IntPtr.Zero);
		Assert.Equal(PixelFormat.Format24bppRgb, same.PixelFormat);
		Assert.True(image.IsDecodePending());

		// Without an embedded thumbnail, 0 x 0 is 120 x 120.
		using Bitmap plain = new(new MemoryStream(Photo));
		using Image square = plain.GetThumbnailImage(0, 0, null, IntPtr.Zero);
		Assert.Equal(new Size(120, 120), square.Size);
		Assert.Equal(PixelFormat.Format32bppPArgb, square.PixelFormat);
	}

	[Fact]
	public void TheThumbnailOfTheFileIsUsedUntilThePixelsAreWritten()
	{
		// As GDI+: removing the property item keeps the thumbnail of the file in use ...
		using Bitmap image = new(new MemoryStream(WorkloadInputs.WithExifThumbnail(Photo, Small)));
		image.RemovePropertyItem(0x501B);
		using (Image thumb = image.GetThumbnailImage(80, 60, null, IntPtr.Zero))
		using (Bitmap pixels = new(thumb))
		{
			AssertClose(Color.Blue, pixels.GetPixel(20, 15));
		}

		// ... and drawing into the image makes the thumbnail show the image.
		using (Graphics g = Graphics.FromImage(image))
		{
			g.FillRectangle(Brushes.Black, 0, 0, 1000, 1500);
		}

		using (Image thumb = image.GetThumbnailImage(80, 60, null, IntPtr.Zero))
		using (Bitmap pixels = new(thumb))
		{
			AssertClose(Color.Black, pixels.GetPixel(20, 15));
			AssertClose(Color.Lime, pixels.GetPixel(60, 45));
		}
	}

	[Theory]
	[InlineData("corrupt")]
	[InlineData("not-jpeg")]
	[InlineData("offset-zero")]
	[InlineData("length-out-of-range")]
	[InlineData("offset-out-of-range")]
	[InlineData("truncated-ifd1")]
	[InlineData("none")]
	public void UnusableThumbnailFallsBackToTheImage(string kind)
	{
		byte[] thumbnail = (byte[])Small.Clone();
		if (kind == "corrupt")
		{
			for (int i = 2; i < thumbnail.Length; i++)
			{
				thumbnail[i] = (byte)(i * 37);
			}
		}
		else if (kind == "not-jpeg")
		{
			thumbnail[0] = 0x89;
		}

		byte[] file = kind switch
		{
			"none" => Photo,
			"offset-zero" => WorkloadInputs.WithExifThumbnail(Photo, thumbnail, offset: 0),
			"length-out-of-range" => WorkloadInputs.WithExifThumbnail(Photo, thumbnail, length: (uint)thumbnail.Length + 1),
			"offset-out-of-range" => WorkloadInputs.WithExifThumbnail(Photo, thumbnail, offset: 0xFFFFFFF0),
			_ => WorkloadInputs.WithExifThumbnail(Photo, thumbnail),
		};
		if (kind == "truncated-ifd1")
		{
			// The IFD1 entry count claims more entries than the segment holds: GDI+ ignores IFD1.
			int app1 = 2, tiff = app1 + 10;
			int ifd0 = tiff + BitConverter.ToInt32(file, tiff + 4);
			int ifd1 = tiff + BitConverter.ToInt32(file, ifd0 + 2 + (BitConverter.ToUInt16(file, ifd0) * 12));
			file[ifd1] = 0xFF;
			file[ifd1 + 1] = 0xFF;
		}

		using Bitmap image = new(new MemoryStream(file));
		Assert.Equal(kind is "offset-zero" or "length-out-of-range" or "corrupt" or "not-jpeg", Array.IndexOf(image.PropertyIdList, 0x501B) >= 0);
		using Image thumb = image.GetThumbnailImage(80, 60, null, IntPtr.Zero);
		using Bitmap pixels = new(thumb);
		Assert.Equal(new Size(80, 60), thumb.Size);
		AssertClose(Color.Red, pixels.GetPixel(20, 15));
		AssertClose(Color.Lime, pixels.GetPixel(60, 45));
	}

	[Fact]
	public void HugeThumbnailIsNotDecoded()
	{
		// A thumbnail whose header claims 4000 × 4000 pixels (more than the 1 MP limit) is ignored.
		byte[] huge = Encode(16, 16, (x, y) => Color.Blue);
		for (int i = 2; i + 8 < huge.Length; i++)
		{
			if (huge[i] == 0xFF && huge[i + 1] is 0xC0 or 0xC1 or 0xC2)
			{
				huge[i + 5] = 4000 >> 8;
				huge[i + 6] = 4000 & 0xFF;
				huge[i + 7] = 4000 >> 8;
				huge[i + 8] = 4000 & 0xFF;
				break;
			}
		}

		using Bitmap image = new(new MemoryStream(WorkloadInputs.WithExifThumbnail(Photo, huge)));
		using Image thumb = image.GetThumbnailImage(80, 60, null, IntPtr.Zero);
		using Bitmap pixels = new(thumb);
		AssertClose(Color.Red, pixels.GetPixel(20, 15));
	}

	[Fact]
	public void MutatedExifNeverThrowsUnexpectedExceptions()
	{
		// Random byte changes in the EXIF segment (TIFF header, IFDs, offsets, lengths, thumbnail stream).
		byte[] file = WorkloadInputs.WithExifThumbnail(Encode(64, 48, (x, y) => Color.Red), Small);
		int segment = 2 + 2 + ((file[4] << 8) | file[5]);
		Random random = new(1234);
		int embedded = 0;
		for (int iteration = 0; iteration < 3000; iteration++)
		{
			byte[] mutated = (byte[])file.Clone();
			int changes = 1 + random.Next(6);
			for (int i = 0; i < changes; i++)
			{
				// Mostly the IFD area (first 100 bytes of the TIFF structure), sometimes the thumbnail stream.
				int at = random.Next(3) == 0 ? 12 + random.Next(segment - 12) : 12 + random.Next(Math.Min(100, segment - 12));
				mutated[at] = random.Next(4) switch
				{
					0 => 0,
					1 => 0xFF,
					_ => (byte)random.Next(256),
				};
			}

			Bitmap image;
			try
			{
				image = new Bitmap(new MemoryStream(mutated));
			}
			catch (ArgumentException)
			{
				continue;
			}

			using (image)
			{
				using Image thumb = image.GetThumbnailImage(32, 24, null, IntPtr.Zero);
				Assert.Equal(new Size(32, 24), thumb.Size);
				if (image.IsDecodePending())
				{
					embedded++;
				}
			}
		}

		// Most mutations keep a usable thumbnail (it is then used without decoding the image).
		Assert.True(embedded > 100, $"{embedded} thumbnails embedded");
	}

	[Fact]
	public void ThreadsTakeThumbnailsOfOneSharedImage()
	{
		using Bitmap shared = new(new MemoryStream(WorkloadInputs.WithExifThumbnail(Photo, Small)));
		TestInputs.OnThreads(8, _ =>
		{
			for (int i = 0; i < 20; i++)
			{
				using Image thumb = shared.GetThumbnailImage(40 + i, 30, null, IntPtr.Zero);
				using Bitmap pixels = new(thumb);
				AssertClose(Color.Blue, pixels.GetPixel(pixels.Width / 2, 5));
			}
		});
		Assert.True(shared.IsDecodePending());
	}

	private static void AssertClose(Color expected, Color actual)
	{
		Assert.True(Math.Abs(expected.R - actual.R) < 40 && Math.Abs(expected.G - actual.G) < 40 && Math.Abs(expected.B - actual.B) < 40, $"expected {expected}, got {actual}");
	}

	private static byte[] Encode(int width, int height, Func<int, int, Color> color)
	{
		using Bitmap bitmap = new(width, height, PixelFormat.Format24bppRgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			for (int y = 0; y < height; y += 16)
			{
				for (int x = 0; x < width; x += 16)
				{
					using SolidBrush brush = new(color(x, y));
					g.FillRectangle(brush, x, y, 16, 16);
				}
			}
		}

		using MemoryStream ms = new();
		bitmap.Save(ms, ImageFormat.Jpeg);
		return ms.ToArray();
	}
}
