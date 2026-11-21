// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using DrawingCorpus.Cases;

namespace SdmMetafileTests;

/// <summary>Helpers of the metafile recording tests: drawing scripts directly and through a recorded metafile.</summary>
internal static class RecordingTestUtil
{
	/// <summary>Draws a script directly on a new canvas.</summary>
	/// <param name="draw">The script.</param>
	/// <returns>The ARGB pixels.</returns>
	public static int[] DrawDirect(Action<Graphics> draw)
	{
		using Bitmap bitmap = new(MetafileRecordingScripts.Width, MetafileRecordingScripts.Height, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			draw(g);
		}

		return Pixels(bitmap);
	}

	/// <summary>Draws a metafile onto a new canvas, its frame onto the whole canvas.</summary>
	/// <param name="metafile">The metafile.</param>
	/// <returns>The ARGB pixels.</returns>
	public static int[] Play(Metafile metafile)
	{
		using Bitmap bitmap = new(MetafileRecordingScripts.Width, MetafileRecordingScripts.Height, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.DrawImage(metafile, new Rectangle(0, 0, MetafileRecordingScripts.Width, MetafileRecordingScripts.Height));
		}

		return Pixels(bitmap);
	}

	/// <summary>Records a script and returns the bytes of the metafile.</summary>
	/// <param name="draw">The script.</param>
	/// <returns>The bytes.</returns>
	public static byte[] Record(Action<Graphics> draw)
	{
		using MemoryStream stream = MetafileRecordingScripts.Record(draw);
		return stream.ToArray();
	}

	/// <summary>Records a script, plays it back and returns the pixels.</summary>
	/// <param name="draw">The script.</param>
	/// <returns>The ARGB pixels.</returns>
	public static int[] RecordAndPlay(Action<Graphics> draw)
	{
		using Metafile metafile = new(new MemoryStream(Record(draw)));
		return Play(metafile);
	}

	/// <summary>Returns the ARGB pixels of a bitmap.</summary>
	/// <param name="bitmap">The bitmap.</param>
	/// <returns>The pixels, row by row.</returns>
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

	/// <summary>Compares two images: the number of pixels that differ by more than a tolerance and the largest difference.</summary>
	/// <param name="a">The first image.</param>
	/// <param name="b">The second image.</param>
	/// <param name="tolerance">The largest channel difference that is not counted.</param>
	/// <returns>The count of differing pixels and the largest channel difference.</returns>
	public static (int Count, int Max) Compare(int[] a, int[] b, int tolerance = 2)
	{
		int count = 0, max = 0;
		for (int i = 0; i < a.Length; i++)
		{
			int d = 0;
			for (int shift = 0; shift < 32; shift += 8)
			{
				d = Math.Max(d, Math.Abs(((a[i] >> shift) & 0xFF) - ((b[i] >> shift) & 0xFF)));
			}

			max = Math.Max(max, d);
			if (d > tolerance)
			{
				count++;
			}
		}

		return (count, max);
	}
}
