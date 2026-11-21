// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging.Metafiles;
using System.Drawing.Imaging.Metafiles.Emf;
using Xunit;

namespace System.Drawing.EmfPlayer.Tests;

/// <summary>Plays test metafiles into bitmaps and checks pixels.</summary>
internal static class TestUtil
{
	public static int Rgb(int r, int g, int b) => EmfWriter.Rgb(r, g, b);

	public static EmfHeader Header(byte[] data)
	{
		Assert.True(EmfHeader.TryRead(data, out EmfHeader? header));
		return header!;
	}

	/// <summary>Plays a metafile onto a white bitmap so its frame fills it.</summary>
	public static Bitmap Render(EmfWriter writer, int size, out EmfPlaybackReport report, Action<Graphics>? setup = null)
		=> Render(writer.Build(size, size), size, size, out report, setup);

	public static Bitmap Render(byte[] data, int width, int height, out EmfPlaybackReport report, Action<Graphics>? setup = null, RectangleF? destination = null)
	{
		Bitmap bitmap = new(width, height);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		setup?.Invoke(g);
		report = Imaging.Metafiles.EmfPlayer.PlayWithReport(data, Header(data), g, destination ?? new RectangleF(0, 0, width, height));
		return bitmap;
	}

	/// <summary>Wraps EMF+ records into a dual or EMF+ only metafile.</summary>
	public static byte[] PlusFile(Action<EmfPlusWriter> records, int size = 100, bool dual = true, Action<EmfWriter>? emf = null)
	{
		EmfWriter w = new();
		EmfPlusWriter p = new();
		p.Header(dual);
		w.EmfPlus(p.Build());
		records(p);
		w.EmfPlus(p.Build());
		emf?.Invoke(w);
		p.EndOfFile();
		w.EmfPlus(p.Build());
		return w.Build(size, size);
	}

	public static Bitmap RenderPlus(Action<EmfPlusWriter> records, out EmfPlaybackReport report, int size = 100)
		=> Render(PlusFile(records, size), size, size, out report);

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

	public static Rectangle InkBounds(Bitmap bitmap)
	{
		int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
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

	public static string OutputDirectory
	{
		get
		{
			string dir = Environment.GetEnvironmentVariable("EMF_TEST_OUTPUT") ?? Path.Combine(Path.GetTempPath(), "emf-player-tests");
			Directory.CreateDirectory(dir);
			return dir;
		}
	}
}
