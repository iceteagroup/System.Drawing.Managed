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
				});
			}
		}
		finally
		{
			GpuDevice.MapsUploadsForTests = null;
			GpuEngine.Instance.ResetForTests();
		}
	}
}
