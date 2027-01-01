// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading.Tasks;
using Xunit;

namespace System.Drawing.Gpu.Tests;

/// <summary>
/// Photos that stay on the GPU after they were drawn, images that take several passes, and the drawings that go to the GPU
/// together.
/// </summary>
public class KeptPictureTests : GpuTest
{
	private const int Width = 300;
	private const int Height = 260;

	public static TheoryData<float, int, int> Blurs()
	{
		TheoryData<float, int, int> data = new();
		foreach (float radius in new[] { 2F, 2.7F, 4, 5.4F, 7, 9, 12, 15, 24, 48, 90, 135 })
		{
			data.Add(radius, 301, 187);
			data.Add(radius, 128, 64);
			data.Add(radius, 67, 1);
			data.Add(radius, 3, 2);
		}

		return data;
	}

	/// <summary>Auto has the arithmetic of the CPU; Full blurs a reduced picture, edges included.</summary>
	[Theory]
	[MemberData(nameof(Blurs))]
	public void ABlurOfAWholePicture(float radius, int width, int height)
	{
		using Bitmap picture = Picture(width, height);
		AssertSame(4, () =>
		{
			Bitmap b = OnCanvas(picture);
			ImageEffects.GaussianBlur(b, new Rectangle(0, 0, width, height), radius, BlurEdgeMode.Duplicate);
			return b;
		});
	}

	[Theory]
	[InlineData(3F)]
	[InlineData(8F)]
	[InlineData(20F)]
	[InlineData(70F)]
	public void ABlurThatEndsInside(float radius)
	{
		AssertSame(2, () =>
		{
			Bitmap b = new(400, 380, PixelFormat.Format32bppPArgb);
			using Graphics g = Graphics.FromImage(b);
			g.FillRectangle(Brushes.Red, 150, 160, 91, 37);
			g.FillRectangle(Brushes.Blue, 180, 180, 31, 47);
			ImageEffects.GaussianBlur(b, new Rectangle(0, 0, b.Width, b.Height), radius);
			return b;
		});
	}

	[Theory]
	[InlineData(PixelFormat.Format32bppPArgb)]
	[InlineData(PixelFormat.Format32bppArgb)]
	[InlineData(PixelFormat.Format32bppRgb)]
	[InlineData(PixelFormat.Format24bppRgb)]
	public void APhotoStaysAndChanges(PixelFormat format)
	{
		using Bitmap photo = Picture(200, 180, format);
		AssertSame(2, () =>
		{
			using Bitmap source = (Bitmap)photo.Clone();
			Bitmap b = new(Width, Height, PixelFormat.Format32bppPArgb);
			using Graphics g = Graphics.FromImage(b);
			g.DrawImage(source, 0, 0, 200, 180);
			g.DrawImage(source, 20, 20, 200, 180);
			bool full = GpuAcceleration.Mode == GpuMode.Full;
			Assert.Equal(full, source.Raster.Remote is not null);

			// The processor reads it: the same pixels, and there is nothing to copy.
			Assert.Equal(photo.GetPixel(40, 40), source.GetPixel(40, 40));
			source.SetPixel(100, 100, Color.Red);
			using (Graphics sg = Graphics.FromImage(source))
			{
				sg.FillRectangle(Brushes.Lime, 30, 30, 50, 60);
			}

			g.DrawImage(source, 90, 70, 200, 180);
			g.DrawImage(source, 91, 71, 200, 180);
			return b;
		});
	}

	[Fact]
	public void APhotoGoesWhileItsDrawingWaits()
	{
		AssertSame(2, () =>
		{
			Bitmap b = new(Width, Height, PixelFormat.Format32bppPArgb);
			using Graphics g = Graphics.FromImage(b);
			for (int i = 0; i < 5; i++)
			{
				using Bitmap source = Picture(150 + i, 160);
				g.DrawImage(source, 30 * i, 20 * i, source.Width, 160);
				g.DrawImage(source, 30 * i, (20 * i) + 1, source.Width, 160);
			}

			return b;
		});
	}

	public static TheoryData<InterpolationMode, float, float, float> Images()
	{
		TheoryData<InterpolationMode, float, float, float> data = new();
		foreach (InterpolationMode mode in new[] { InterpolationMode.Bilinear, InterpolationMode.Bicubic, InterpolationMode.HighQualityBilinear, InterpolationMode.HighQualityBicubic, InterpolationMode.NearestNeighbor })
		{
			data.Add(mode, 0, 1.7F, 1.3F);
			data.Add(mode, 0, 0.45F, 0.3F);
			data.Add(mode, 0, 0.07F, 0.9F);
			data.Add(mode, 0, 1.4F, 0.6F);
			data.Add(mode, 30, 1, 1);
			data.Add(mode, 200, 1.5F, 0.8F);
			data.Add(mode, 90, 0.5F, 0.5F);
		}

		return data;
	}

	[Theory]
	[MemberData(nameof(Images))]
	public void AnImageOfAPhoto(InterpolationMode mode, float angle, float scaleX, float scaleY)
	{
		using Bitmap photo = Picture(230, 210);
		foreach (bool copy in new[] { false, true })
		{
			AssertSame(3, () =>
			{
				Bitmap b = new(Width, Height, PixelFormat.Format32bppPArgb);
				using Graphics g = Graphics.FromImage(b);
				g.Clear(Color.FromArgb(100, 20, 90, 200));
				g.InterpolationMode = mode;
				g.PixelOffsetMode = PixelOffsetMode.HighQuality;
				g.CompositingMode = copy ? CompositingMode.SourceCopy : CompositingMode.SourceOver;
				g.TranslateTransform(Width / 2F, Height / 2F);
				g.RotateTransform(angle);
				g.ScaleTransform(scaleX, scaleY);
				g.DrawImage(photo, -115, -105, 230, 210);
				g.DrawImage(photo, new Rectangle(-90, -80, 100, 90), 40, 30, 100, 90, GraphicsUnit.Pixel);
				return b;
			});
		}
	}

	[Fact]
	public void ManyLayersOfAFrame()
	{
		// Every layer is used again in the same frame, after its first pixels were drawn and read back.
		AssertSame(3, () =>
		{
			Bitmap b = new(Width, Height, PixelFormat.Format32bppPArgb);
			using Bitmap layer = new(200, 190, PixelFormat.Format32bppPArgb), other = new(200, 190, PixelFormat.Format32bppPArgb);
			using Graphics g = Graphics.FromImage(b), lg = Graphics.FromImage(layer), og = Graphics.FromImage(other);
			g.Clear(Color.White);
			for (int i = 0; i < 45; i++)
			{
				using SolidBrush brush = new(Color.FromArgb(200, (i * 5) % 256, (i * 31) % 256, 128));
				lg.Clear(Color.Transparent);
				lg.FillEllipse(brush, i, 2 * i, 90, 80);
				if (i % 9 == 4)
				{
					layer.SetPixel(i, i, Color.Black);
				}

				og.Clear(Color.FromArgb(40, 10, 20, 30));
				og.DrawImageUnscaled(layer, 3, 4);
				if (i % 7 == 3)
				{
					ImageEffects.GaussianBlur(other, new Rectangle(0, 0, 200, 190), 6, BlurEdgeMode.Duplicate);
				}

				g.DrawImageUnscaled(other, 2 * i, i);
			}

			return b;
		});
	}

	[Fact]
	public void RowsBecomeRectangles()
	{
		Start();
		GpuAcceleration.Mode = GpuMode.Full;
		using Bitmap b = new(Width, Height, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(b);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		using GraphicsPath path = new();
		path.AddRectangle(new Rectangle(20, 20, 100, 200));
		path.AddRectangle(new Rectangle(140, 20, 50, 200));
		path.AddRectangle(new Rectangle(210, 20, 30, 200));
		g.FillPath(Brushes.Red, path);
		GpuPicture picture = Assert.IsType<GpuPicture>(b.Raster.Remote);
		Assert.InRange(picture.Recorded, 1, 6);
	}

	[Fact]
	public void ThreadsDrawTheSamePhoto()
	{
		Start();
		using Bitmap photo = Picture(200, 180);
		GpuAcceleration.Mode = GpuMode.Off;
		uint[] expected = Draw();
		GpuAcceleration.Mode = GpuMode.Full;
		Parallel.For(0, 64, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
		{
			if (i % 5 == 0)
			{
				Assert.Equal(200, photo.Width);
				_ = photo.GetPixel(i, i);
			}

			uint[] actual = Draw();
			for (int p = 0; p < expected.Length; p++)
			{
				Assert.InRange(Worst(expected[p], actual[p]), 0, 2);
			}
		});
		Assert.StartsWith("Ready", GpuAcceleration.Status, StringComparison.Ordinal);

		uint[] Draw()
		{
			using Bitmap b = new(Width, Height, PixelFormat.Format32bppPArgb);
			using (Graphics g = Graphics.FromImage(b))
			{
				g.DrawImage(photo, 0, 0, 200, 180);
				g.FillRectangle(Brushes.Green, 50, 50, 120, 20);
				g.DrawImage(photo, 80, 70, 200, 180);
			}

			return Pixels(b);
		}
	}

	private static Bitmap OnCanvas(Bitmap picture)
	{
		Bitmap b = new(picture.Width, picture.Height, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(b);
		g.CompositingMode = CompositingMode.SourceCopy;
		g.DrawImageUnscaled(picture, 0, 0);
		return b;
	}

	private static void AssertSame(int tolerance, Func<Bitmap> draw)
	{
		Start();
		GpuAcceleration.Mode = GpuMode.Off;
		using Bitmap cpu = draw();
		GpuAcceleration.Mode = GpuMode.Full;
		using Bitmap gpu = draw();
		Assert.NotNull(gpu.Raster.Remote);
		uint[] a = Pixels(cpu), b = Pixels(gpu);
		Assert.StartsWith("Ready", GpuAcceleration.Status, StringComparison.Ordinal);
		int worst = 0, where = 0, over = 0;
		for (int i = 0; i < a.Length; i++)
		{
			int difference = Worst(a[i], b[i]);
			over += difference > tolerance ? 1 : 0;
			(worst, where) = difference > worst ? (difference, i) : (worst, where);
		}

		Assert.True(worst <= tolerance, $"{over} pixels differ, the most ({where % cpu.Width}, {where / cpu.Width}): CPU {a[where]:x8}, GPU {b[where]:x8}");
	}

	private static int Worst(uint a, uint b)
	{
		int worst = 0;
		for (int shift = 0; shift < 32; shift += 8)
		{
			worst = Math.Max(worst, Math.Abs((int)((a >> shift) & 255) - (int)((b >> shift) & 255)));
		}

		return worst;
	}
}
