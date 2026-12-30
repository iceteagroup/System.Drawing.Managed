using System.Drawing.Comparison;
using System.Drawing.Drawing2D;
using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Comparison.Tests;

/// <summary>
/// The vector code of <see cref="ImageComparer"/> against its scalar code, pixel by pixel, on pictures large enough that
/// most of their pixels are away from the borders. The scalar code is checked against the definition in
/// <see cref="ImageComparerTests"/>.
/// </summary>
public class MoveVectorsTests
{
	[Theory]
	[InlineData(1, 0, false)]
	[InlineData(1, 0, true)]
	[InlineData(1, 24, false)]
	[InlineData(1, 24, true)]
	[InlineData(2, 5, true)]
	[InlineData(3, 24, false)]
	[InlineData(4, 0, false)]
	[InlineData(4, 60, true)]
	[InlineData(1, 255, true)]
	public void AgreesWithTheScalarCode(int edge, int tolerance, bool transparent)
	{
		Random random = new((edge * 1000) + tolerance);
		long harmless = 0, different = 0;
		for (int round = 0; round < 6; round++)
		{
			int width = random.Next(60, 230), height = random.Next(40, 110);
			float move = round % 3 == 0 ? edge : (float)random.NextDouble() * edge;
			int seed = random.Next();
			using Bitmap a = Draw(seed, width, height, 0, transparent), b = Draw(seed, width, height, move, transparent);
			Scribble(random, b, transparent);
			ImageComparerOptions options = new() { EdgeTolerance = edge, Tolerance = tolerance };
			if (round % 2 == 1)
			{
				options.IgnoredAreas.Add(new Rectangle(13, 9, 31, 17));
				options.IgnoredAreas.Add(new Rectangle(width - 20, -5, 90, 30));
			}

			ImageComparisonResult vectors = CheckAgainstScalarCode(a, b, options);
			harmless += vectors.HarmlessPixels;
			different += vectors.DifferentPixels;
		}

		// The pictures have both kinds, so that the comparison says something.
		if (tolerance < 255)
		{
			Assert.True(harmless > 100, $"{harmless} harmless pixels");
			Assert.True(different > 100, $"{different} different pixels");
		}
	}

	/// <summary>Rows with and without transparent pixels, in the same step of the comparison and in later ones that use its buffers again.</summary>
	[Theory]
	[InlineData(1, 0)]
	[InlineData(1, 24)]
	[InlineData(3, 10)]
	public void OpaqueAndTransparentRowsMeet(int edge, int tolerance)
	{
		Random random = new(edge + tolerance);
		using Bitmap a = new(150, 400, PixelFormat.Format32bppArgb), b = new(150, 400, PixelFormat.Format32bppArgb);
		using Bitmap opaque = Draw(1, 150, 400, 0, false), opaqueMoved = Draw(1, 150, 400, edge * 0.7f, false);
		using Bitmap clear = Draw(2, 150, 400, 0, true), clearMoved = Draw(2, 150, 400, edge * 0.7f, true);
		int left = 0;
		bool transparent = false;
		for (int y = 0; y < 400; y++)
		{
			if (left-- == 0)
			{
				transparent = !transparent;
				left = random.Next(1, 50);
			}

			for (int x = 0; x < 150; x++)
			{
				a.SetPixel(x, y, (transparent ? clear : opaque).GetPixel(x, y));
				b.SetPixel(x, y, (transparent ? clearMoved : opaqueMoved).GetPixel(x, y));
			}
		}

		Scribble(random, b, transparent: true);
		ImageComparisonResult result = CheckAgainstScalarCode(a, b, new() { EdgeTolerance = edge, Tolerance = tolerance });
		Assert.True(result.HarmlessPixels > 100 && result.DifferentPixels > 100, result.ToString());
	}

	private static ImageComparisonResult CheckAgainstScalarCode(Bitmap a, Bitmap b, ImageComparerOptions options)
	{
		ImageComparisonResult vectors = ImageComparer.Compare(a, b, options), scalar;
		SimdMath.Limit = SimdLevel.Scalar;
		try
		{
			scalar = ImageComparer.Compare(a, b, options);
		}
		finally
		{
			SimdMath.Limit = SimdMath.DefaultLimit;
		}

		Assert.Equal(scalar.ToString(), vectors.ToString());
		Assert.Equal(scalar.HarmlessPixels, vectors.HarmlessPixels);
		Assert.Equal(scalar.DifferentPixels, vectors.DifferentPixels);
		Assert.Equal(scalar.MeanDifference, vectors.MeanDifference);
		using Bitmap p = scalar.CreateDifferenceImage(a), q = vectors.CreateDifferenceImage(a);
		Assert.Equal(Pixels(p), Pixels(q));
		return vectors;
	}

	private static Bitmap Draw(int seed, int width, int height, float move, bool transparent)
	{
		Random random = new(seed);
		Bitmap bitmap = new(width, height, PixelFormat.Format32bppArgb);
		using Graphics graphics = Graphics.FromImage(bitmap);
		graphics.Clear(transparent ? Color.FromArgb(random.Next(256), 90, 160, 220) : Color.FromArgb(240, 244, 250));
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		graphics.TranslateTransform(move, move);
		for (int i = 0; i < 40; i++)
		{
			Color color = Color.FromArgb(transparent ? random.Next(256) : 255, random.Next(256), random.Next(256), random.Next(256));
			using Pen pen = new(color, 1 + (2 * (float)random.NextDouble()));
			graphics.DrawEllipse(pen, random.Next(width), random.Next(height), random.Next(4, 40), random.Next(4, 40));
		}

		return bitmap;
	}

	/// <summary>Changes that no move explains: single pixels and small blocks.</summary>
	private static void Scribble(Random random, Bitmap bitmap, bool transparent)
	{
		for (int i = 0; i < 25; i++)
		{
			Color color = Color.FromArgb(transparent ? random.Next(256) : 255, random.Next(256), random.Next(256), random.Next(256));
			int left = random.Next(bitmap.Width), top = random.Next(bitmap.Height), size = random.Next(1, 5);
			for (int y = top; y < Math.Min(bitmap.Height, top + size); y++)
			{
				for (int x = left; x < Math.Min(bitmap.Width, left + size); x++)
				{
					bitmap.SetPixel(x, y, color);
				}
			}
		}
	}

	private static byte[] Pixels(Bitmap bitmap)
	{
		BitmapData data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		byte[] bytes = new byte[data.Stride * data.Height];
		Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
		bitmap.UnlockBits(data);
		return bytes;
	}
}
