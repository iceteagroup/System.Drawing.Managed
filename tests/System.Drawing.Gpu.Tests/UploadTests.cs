// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Gpu.Tests;

/// <summary>The shapes on their way to the GPU: in memory that it reads itself, and with a copy.</summary>
public class UploadTests : GpuTest
{
	/// <summary>Small and large drawings in turn, pictures in one submission, and more than the memory for one has room for.</summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ManyPicturesInTurn(bool maps)
	{
		GpuDevice.MapsUploadsForTests = maps;
		GpuEngine.Instance.ResetForTests();
		try
		{
			using Bitmap noise = Picture(300, 280);
			for (int round = 0; round < 12; round++)
			{
				int shapes = round % 3 == 0 ? 3000 : 20;
				// Every layer is rounded again: on a Radeon Pro WX 2100 two pixels are off by 2.
				AssertSame(1, () =>
				{
					Bitmap bitmap = new(300, 280, PixelFormat.Format32bppPArgb);
					using Graphics g = Graphics.FromImage(bitmap);
					g.SmoothingMode = SmoothingMode.AntiAlias;
					for (int i = 0; i < 4; i++)
					{
						using Bitmap layer = new(300, 280, PixelFormat.Format32bppPArgb);
						using (Graphics lg = Graphics.FromImage(layer))
						{
							lg.SmoothingMode = SmoothingMode.AntiAlias;
							using SolidBrush brush = new(Color.FromArgb(90 + (40 * i), 60 * i, 200 - round, 90));
							for (int k = 0; k < shapes; k++)
							{
								lg.FillPolygon(brush, new PointF[] { new(k % 290, i), new((k % 290) + 9, 50 + (k / 290 * 20)), new(k % 290, 70 + (k / 290 * 20)) });
							}

							using TextureBrush texture = new(noise);
							lg.FillPie(texture, 20 * i, 100, 150, 150, 10 * round, 200);
						}

						g.DrawImageUnscaled(layer, i, 2 * i);
					}

					return bitmap;
				}, others: 4);
			}
		}
		finally
		{
			GpuDevice.MapsUploadsForTests = null;
			GpuEngine.Instance.ResetForTests();
		}
	}

	/// <summary>A bitmap that is only a part of another one is a copy, also when that one is not drawn yet or changes later.</summary>
	[Theory]
	[InlineData(0, 0, PixelFormat.Format32bppPArgb, CompositingMode.SourceOver)]
	[InlineData(-31, -17, PixelFormat.Format32bppPArgb, CompositingMode.SourceOver)]
	[InlineData(-31, -17, PixelFormat.Format32bppPArgb, CompositingMode.SourceCopy)]
	[InlineData(5, 0, PixelFormat.Format32bppPArgb, CompositingMode.SourceOver)]
	[InlineData(-90, -70, PixelFormat.Format32bppPArgb, CompositingMode.SourceOver)]
	[InlineData(-31, -17, PixelFormat.Format32bppRgb, CompositingMode.SourceOver)]
	[InlineData(-31, -17, PixelFormat.Format32bppArgb, CompositingMode.SourceOver)]
	public void APartOfAPicture(int x, int y, PixelFormat format, CompositingMode mode)
	{
		GpuDevice.CopiesPartsForTests = true;
		try
		{
			AssertSame(1, () =>
			{
				// The memory of a bitmap waits for its first use, once the mode was not off before.
				GpuAcceleration.Mode = GpuAcceleration.Mode;
				using Bitmap whole = new(350, 330, PixelFormat.Format32bppPArgb);
				using Graphics g = Graphics.FromImage(whole);
				using SolidBrush brush = new(Color.FromArgb(120, 20, 90, 200));
				g.FillRectangle(brush, 40, 30, 260, 250);
				g.FillRectangle(Brushes.Gold, 90, 80, 100, 110);
				Bitmap part = new(280, 270, format);
				using (Graphics to = Graphics.FromImage(part))
				{
					to.CompositingMode = mode;
					to.DrawImageUnscaled(whole, x, y);
				}

				g.FillRectangle(Brushes.Red, 0, 0, 350, 330);
				return part;
			});
		}
		finally
		{
			GpuDevice.CopiesPartsForTests = null;
		}
	}

	/// <summary>A reduced image that is the whole picture, and ones that are not.</summary>
	[Theory]
	[InlineData(0, 0, 300, 260, true, true)]
	[InlineData(0, 0, 300, 260, true, false)]
	[InlineData(0, 0, 300, 260, false, true)]
	[InlineData(-40, -30, 420, 350, true, true)]
	[InlineData(20, 0, 280, 260, true, true)]
	public void AReducedImage(int x, int y, int width, int height, bool replaces, bool copies)
	{
		GpuDevice.CopiesPartsForTests = copies;
		try
		{
			using Bitmap photo = Picture(900, 700);
			AssertSame(2, () =>
			{
				GpuAcceleration.Mode = GpuAcceleration.Mode;
				Bitmap bitmap = new(300, 260, PixelFormat.Format32bppPArgb);
				using Graphics g = Graphics.FromImage(bitmap);
				g.InterpolationMode = InterpolationMode.HighQualityBicubic;
				g.PixelOffsetMode = PixelOffsetMode.HighQuality;
				g.CompositingMode = replaces ? CompositingMode.SourceCopy : CompositingMode.SourceOver;
				g.DrawImage(photo, new Rectangle(x, y, width, height), 0, 0, 900, 700, GraphicsUnit.Pixel);
				return bitmap;
			});
		}
		finally
		{
			GpuDevice.CopiesPartsForTests = null;
		}
	}
}
