// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging.Metafiles;
using System.Drawing.Imaging.Metafiles.Wmf;
using Xunit;

namespace System.Drawing.WmfPlayer.Tests;

/// <summary>Plays test metafiles into bitmaps and checks pixels.</summary>
internal static class TestUtil
{
	public static int Rgb(int r, int g, int b) => WmfWriter.Rgb(r, g, b);

	/// <summary>Plays a metafile onto a white bitmap so the frame fills it.</summary>
	public static Bitmap Render(WmfWriter writer, Rectangle? placeable, int width, int height, out WmfPlaybackReport report, int inch = 1440, Action<Graphics>? setup = null, RectangleF? destination = null)
	{
		(byte[] data, WmfHeader header) = writer.Build(placeable, inch);
		return Render(data, header, width, height, out report, setup, destination);
	}

	public static Bitmap Render(byte[] data, WmfHeader header, int width, int height, out WmfPlaybackReport report, Action<Graphics>? setup = null, RectangleF? destination = null)
	{
		Bitmap bitmap = new(width, height);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		setup?.Invoke(g);
		report = Imaging.Metafiles.WmfPlayer.PlayWithReport(data, header, g, destination ?? new RectangleF(0, 0, width, height));
		return bitmap;
	}

	public static void AssertColor(Bitmap bitmap, int x, int y, Color expected, int tolerance = 40)
	{
		Color actual = bitmap.GetPixel(x, y);
		bool ok = Math.Abs(actual.R - expected.R) <= tolerance && Math.Abs(actual.G - expected.G) <= tolerance && Math.Abs(actual.B - expected.B) <= tolerance
			&& Math.Abs(actual.A - expected.A) <= tolerance;
		Assert.True(ok, $"Pixel ({x},{y}) is {actual}, expected {expected}.");
	}

	public static void AssertColor(Bitmap bitmap, int x, int y, int r, int g, int b, int tolerance = 40)
		=> AssertColor(bitmap, x, y, Color.FromArgb(r, g, b), tolerance);

	public static bool IsWhite(Color c) => c.R > 230 && c.G > 230 && c.B > 230;

	/// <summary>Counts the pixels in a rectangle that match a predicate.</summary>
	public static int Count(Bitmap bitmap, Rectangle rect, Func<Color, bool> predicate)
	{
		int n = 0;
		for (int y = Math.Max(rect.Top, 0); y < Math.Min(rect.Bottom, bitmap.Height); y++)
		{
			for (int x = Math.Max(rect.Left, 0); x < Math.Min(rect.Right, bitmap.Width); x++)
			{
				if (predicate(bitmap.GetPixel(x, y)))
				{
					n++;
				}
			}
		}

		return n;
	}

	/// <summary>The bounding box of the non-white pixels, or empty.</summary>
	public static Rectangle InkBounds(Bitmap bitmap, Rectangle? within = null)
	{
		Rectangle r = within ?? new Rectangle(0, 0, bitmap.Width, bitmap.Height);
		int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
		for (int y = r.Top; y < r.Bottom; y++)
		{
			for (int x = r.Left; x < r.Right; x++)
			{
				if (!IsWhite(bitmap.GetPixel(x, y)))
				{
					minX = Math.Min(minX, x);
					minY = Math.Min(minY, y);
					maxX = Math.Max(maxX, x);
					maxY = Math.Max(maxY, y);
				}
			}
		}

		return maxX < 0 ? Rectangle.Empty : Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
	}

	/// <summary>A directory for rendered images to inspect (WMF_TEST_OUTPUT, or a temp folder).</summary>
	public static string OutputDirectory
	{
		get
		{
			string dir = Environment.GetEnvironmentVariable("WMF_TEST_OUTPUT") ?? Path.Combine(Path.GetTempPath(), "wmf-player-tests");
			Directory.CreateDirectory(dir);
			return dir;
		}
	}
}
