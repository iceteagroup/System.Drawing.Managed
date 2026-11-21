// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace System.Drawing.Printing.Tests;

/// <summary>Helpers of the printing tests.</summary>
internal static class TestUtil
{
	/// <summary>Returns the ARGB pixels of a bitmap, row by row.</summary>
	/// <param name="bitmap">The bitmap.</param>
	/// <returns>The pixels.</returns>
	public static int[] Pixels(Bitmap bitmap)
	{
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			int[] pixels = new int[bitmap.Width * bitmap.Height];
			for (int y = 0; y < bitmap.Height; y++)
			{
				Marshal.Copy(data.Scan0 + (y * data.Stride), pixels, y * bitmap.Width, bitmap.Width);
			}

			return pixels;
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
	}

	/// <summary>Draws an image (a preview page) on a white bitmap of its pixel size and returns the bitmap.</summary>
	/// <param name="image">The image.</param>
	/// <returns>The bitmap.</returns>
	public static Bitmap Render(Image image)
	{
		Bitmap bitmap = new(image.Width, image.Height, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		g.DrawImage(image, new Rectangle(0, 0, image.Width, image.Height));
		return bitmap;
	}

	/// <summary>Runs an action with a printing backend registered, then restores the platform default.</summary>
	/// <param name="backend">The backend.</param>
	/// <param name="action">The action.</param>
	public static void WithBackend(PrintingBackend? backend, Action action)
	{
		PrintingBackend.Register(backend);
		try
		{
			action();
		}
		finally
		{
			PrintingBackend.Register(null);
		}
	}

	/// <summary>Creates a document that prints <paramref name="pages"/> pages with a test drawing.</summary>
	/// <param name="pages">The number of pages.</param>
	/// <returns>The document.</returns>
	public static PrintDocument CreateDocument(int pages)
	{
		PrintDocument document = new() { DocumentName = "Test document" };
		int page = 0;
		document.BeginPrint += (_, _) => page = 0;
		document.PrintPage += (_, e) =>
		{
			Draw(e.Graphics!, page, e.MarginBounds);
			page++;
			e.HasMorePages = page < pages;
		};

		return document;
	}

	/// <summary>The test drawing of a page: a red rectangle, a blue line and text inside the margins.</summary>
	/// <param name="g">The page graphics.</param>
	/// <param name="page">The page index.</param>
	/// <param name="margins">The margin bounds.</param>
	public static void Draw(Graphics g, int page, Rectangle margins)
	{
		g.FillRectangle(Brushes.Red, margins.Left, margins.Top, 200, 100);
		g.DrawLine(Pens.Blue, margins.Left, margins.Top + 150, margins.Right, margins.Bottom);
		using Font font = new("Arial", 12);
		g.DrawString("Page " + (page + 1), font, Brushes.Black, margins.Left, margins.Top + 200);
	}
}
