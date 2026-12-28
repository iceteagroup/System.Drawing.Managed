// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Comparison;
using System.Drawing.Drawing2D;
using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;
using System.Drawing.Text;
using Xunit;

namespace System.Drawing.Comparison.Tests;

public class ImageComparerTests
{
	private static readonly ImageComparerOptions Edges = new() { EdgeTolerance = 1 };

	[Fact]
	public void EqualImagesMatch()
	{
		using Bitmap a = Screenshot(), b = Screenshot();
		ImageComparisonResult result = ImageComparer.Compare(a, b);
		Assert.True(result.IsMatch);
		Assert.Equal(a.Width * a.Height, result.ComparedPixels);
		Assert.Equal(0, result.DifferentPixels);
		Assert.Equal(0, result.DifferentFraction);
		Assert.Equal(0, result.MaxDifference);
		Assert.Equal(0, result.MeanDifference);
		Assert.Equal(double.PositiveInfinity, result.PeakSignalToNoiseRatio);
		Assert.Empty(result.Regions);
		Assert.Equal("No pixel differs.", result.ToString());
		Assert.Equal(1, ImageComparer.GetStructuralSimilarity(a, b));
		Assert.True(ImageComparer.Compare(a, a).IsMatch);
	}

	[Fact]
	public void FindsOnePixel()
	{
		using Bitmap a = Screenshot(), b = Screenshot();
		a.SetPixel(17, 33, Color.FromArgb(10, 20, 30));
		b.SetPixel(17, 33, Color.FromArgb(14, 20, 27));
		ImageComparisonResult result = ImageComparer.Compare(a, b);
		Assert.False(result.IsMatch);
		Assert.Equal(1, result.DifferentPixels);
		Assert.Equal(4, result.MaxDifference);
		Assert.Equal(7.0 / (3 * a.Width * a.Height), result.MeanDifference, 12);
		Assert.Equal(10 * Math.Log10(255.0 * 255 * 3 * a.Width * a.Height / 25), result.PeakSignalToNoiseRatio, 9);
		ImageDifferenceRegion region = Assert.Single(result.Regions);
		Assert.Equal(new Rectangle(17, 33, 1, 1), region.Bounds);
		Assert.Equal(1, region.DifferentPixels);
		Assert.Equal(4, region.MaxDifference);
		Assert.Contains("1 x 1 at (17, 33): 1 pixels, by up to 4", result.ToString());

		Assert.False(ImageComparer.Compare(a, b, new() { Tolerance = 3 }).IsMatch);
		result = ImageComparer.Compare(a, b, new() { Tolerance = 4 });
		Assert.True(result.IsMatch);
		Assert.Equal(4, result.MaxDifference);
		Assert.Empty(result.Regions);
	}

	/// <summary>Random pictures against the definitions written out pixel by pixel.</summary>
	[Theory]
	[InlineData(0, 0, 1)]
	[InlineData(0, 1, 3)]
	[InlineData(12, 1, 8)]
	[InlineData(3, 2, 2)]
	[InlineData(40, 4, 20)]
	public void AgreesWithTheDefinition(int tolerance, int edge, int distance)
	{
		Random random = new(tolerance + (100 * edge));
		for (int round = 0; round < 12; round++)
		{
			Color[,] p = RandomPixels(random, random.Next(1, 60), random.Next(1, 90)), q = Change(random, p, round % 3 == 0);
			using Bitmap a = ToBitmap(p), b = ToBitmap(q);
			ImageComparerOptions options = new() { Tolerance = tolerance, EdgeTolerance = edge, RegionDistance = distance };
			if (round % 2 == 1)
			{
				options.IgnoredAreas.Add(new Rectangle(5, 3, 20, 10));
				options.IgnoredAreas.Add(new Rectangle(-10, 8, 25, 50));
				options.IgnoredAreas.Add(new Rectangle(500, 500, 5, 5));
			}

			CheckAgainstDefinition(p, q, options, ImageComparer.Compare(a, b, options));
		}
	}

	[Fact]
	public void PixelFormatsWithTheSameColorsMatch()
	{
		using Bitmap a = new(37, 21, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(a))
		{
			g.Clear(Color.White);
			g.FillRectangle(Brushes.Blue, 5, 5, 20, 8);
		}

		foreach (PixelFormat format in new[] { PixelFormat.Format32bppPArgb, PixelFormat.Format32bppRgb, PixelFormat.Format24bppRgb, PixelFormat.Format8bppIndexed, PixelFormat.Format4bppIndexed, PixelFormat.Format16bppRgb565, PixelFormat.Format64bppArgb })
		{
			using Bitmap b = a.Clone(new Rectangle(0, 0, 37, 21), format);
			ImageComparisonResult result = ImageComparer.Compare(a, b);
			Assert.True(result.IsMatch, $"{format}: {result}");
			Assert.Equal(1, ImageComparer.GetStructuralSimilarity(a, b));
			using Bitmap c = b.Clone(new Rectangle(0, 0, 37, 21), format);
			Assert.True(ImageComparer.Compare(b, c).IsMatch, $"{format}");
		}
	}

	[Fact]
	public void IndexedImagesWithOtherPalettesDiffer()
	{
		using Bitmap a = new(9, 9, PixelFormat.Format1bppIndexed), b = new(9, 9, PixelFormat.Format1bppIndexed);
		ColorPalette palette = b.Palette;
		palette.Entries[0] = Color.Red;
		b.Palette = palette;
		Assert.Equal(81, ImageComparer.Compare(a, b).DifferentPixels);
	}

	[Fact]
	public void TransparentPixelsHaveNoColor()
	{
		using Bitmap a = new(20, 20), b = new(20, 20);
		a.SetPixel(3, 3, Color.FromArgb(0, 255, 0, 0));
		Assert.True(ImageComparer.Compare(a, b).IsMatch);

		// White is invisible on white and black on black, but not on every background.
		foreach (Color color in new[] { Color.White, Color.Black })
		{
			using Bitmap c = new(20, 20);
			using (Graphics g = Graphics.FromImage(c))
			{
				g.FillRectangle(new SolidBrush(color), 5, 5, 4, 4);
			}

			ImageComparisonResult result = ImageComparer.Compare(a, c);
			Assert.Equal(16, result.DifferentPixels);
			Assert.Equal(255, result.MaxDifference);
			Assert.True(ImageComparer.GetStructuralSimilarity(a, c) < 0.9);
		}
	}

	[Fact]
	public void SizesMustMatch()
	{
		using Bitmap a = new(30, 20), b = new(20, 25);
		ImageComparisonResult result = ImageComparer.Compare(a, b, Edges);
		Assert.False(result.IsMatch);
		Assert.Equal((10 * 20) + (20 * 5), result.DifferentPixels);
		Assert.Equal((30 * 20) + (20 * 5), result.ComparedPixels);
		Assert.Equal(0, result.MaxDifference);
		Assert.StartsWith("The size is 20 x 25 instead of 30 x 20. ", result.ToString());
		using Bitmap picture = result.CreateDifferenceImage(a);
		Assert.Equal(new Size(30, 25), picture.Size);

		ImageComparerOptions options = new();
		options.IgnoredAreas.Add(new Rectangle(20, 0, 10, 20));
		options.IgnoredAreas.Add(new Rectangle(0, 20, 20, 5));
		result = ImageComparer.Compare(a, b, options);
		Assert.True(result.IsMatch);
		Assert.Equal(400, result.ComparedPixels);
		Assert.Throws<ArgumentException>(() => ImageComparer.GetStructuralSimilarity(a, b));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void TextThatMovedByUpToAPixelIsHarmless(bool dark)
	{
		using Bitmap text = Text("The quick brown fox jumps", dark), shifted = Text("The quick brown fox jumps", dark, dx: 1), down = Text("The quick brown fox jumps", dark, dy: 1);
		using Bitmap half = Text("The quick brown fox jumps", dark, dx: 0.5f), up = Text("The quick brown fox jumps", dark, dy: -0.5f);
		foreach (Bitmap other in new[] { shifted, down, half, up })
		{
			Assert.True(ImageComparer.Compare(text, other).DifferentPixels > 100);
			ImageComparisonResult result = ImageComparer.Compare(text, other, new() { EdgeTolerance = 1, Tolerance = 24 });
			Assert.True(result.IsMatch, result.ToString());
			Assert.True(result.HarmlessPixels > 100);
		}
	}

	[Fact]
	public void RealChangesAreNotHarmless()
	{
		using Bitmap text = Text("Total 1,280.00", false);
		foreach ((string name, Bitmap other) in new[]
		{
			("another digit", Text("Total 1,230.00", false)),
			("bold", Text("Total 1,280.00", false, bold: true)),
			("moved by 3 pixels", Text("Total 1,280.00", false, dx: 3)),
			("another color", Text("Total 1,280.00", false, color: Color.Gray)),
			("no text", Text(string.Empty, false)),
			("a line", Draw(text, g => g.DrawLine(Pens.Black, 0, 40, 200, 40))),
			("a dot", Draw(text, g => g.FillRectangle(Brushes.Black, 150, 40, 1, 1))),
			("a light tint", Draw(text, g => g.FillRectangle(new SolidBrush(Color.FromArgb(40, Color.Blue)), 0, 35, 200, 8))),
		})
		{
			using (other)
			{
				ImageComparisonResult result = ImageComparer.Compare(text, other, new() { EdgeTolerance = 1, Tolerance = 24 });
				Assert.False(result.IsMatch, name);
				Assert.NotEmpty(result.Regions);
			}
		}
	}

	/// <summary>
	/// Digits that share most of their strokes, in small text. The pairs in <paramref name="lost"/> differ by less than a
	/// move by half a pixel does, at the tolerance that such moves need.
	/// </summary>
	[Theory]
	[InlineData(13, "68")]
	[InlineData(16, "")]
	public void AnotherDigitIsFound(int size, string lost)
	{
		for (int i = 0; i < 10; i++)
		{
			for (int j = 0; j < 10; j++)
			{
				using Bitmap a = Text($"${i}", false, size: size), b = Text($"${j}", false, size: size);
				ImageComparisonResult result = ImageComparer.Compare(a, b, new() { EdgeTolerance = 1, Tolerance = 24 });
				Assert.True(!result.IsMatch || i == j || lost.Contains($"{Math.Min(i, j)}{Math.Max(i, j)}"), $"{i} and {j}: {result}");
			}
		}
	}

	[Fact]
	public void RegionsAreSortedAndSeparate()
	{
		using Bitmap a = new(300, 200, PixelFormat.Format24bppRgb), b = new(300, 200, PixelFormat.Format24bppRgb);
		using (Graphics g = Graphics.FromImage(b))
		{
			g.FillRectangle(Brushes.Red, 10, 10, 5, 5);
			g.FillRectangle(Brushes.Red, 22, 10, 5, 5);     // 8 from the first: the same region
			g.FillRectangle(Brushes.Red, 200, 100, 50, 40);
			g.FillRectangle(Brushes.Red, 100, 10, 1, 1);
			g.FillRectangle(Brushes.Red, 110, 10, 1, 1);
		}

		ImageComparisonResult result = ImageComparer.Compare(a, b);
		Assert.Equal(
			new[] { new Rectangle(200, 100, 50, 40), new Rectangle(10, 10, 17, 5), new Rectangle(100, 10, 1, 1), new Rectangle(110, 10, 1, 1) },
			result.Regions.Select(r => r.Bounds));
		Assert.Equal(result.DifferentPixels, result.Regions.Sum(r => r.DifferentPixels));
	}

	[Fact]
	public void DifferenceImageShowsWhatChanged()
	{
		using Bitmap a = new(60, 40, PixelFormat.Format24bppRgb), b = new(60, 40, PixelFormat.Format24bppRgb);
		using (Graphics g = Graphics.FromImage(b))
		{
			g.FillRectangle(Brushes.White, 20, 10, 3, 3);
		}

		ImageComparisonResult result = ImageComparer.Compare(a, b);
		using Bitmap plain = result.CreateDifferenceImage(), picture = result.CreateDifferenceImage(a);
		Assert.Equal(Color.Red.ToArgb(), plain.GetPixel(21, 11).ToArgb());
		Assert.Equal(Color.White.ToArgb(), plain.GetPixel(40, 30).ToArgb());
		Assert.Equal(Color.FromArgb(191, 191, 191).ToArgb(), picture.GetPixel(40, 30).ToArgb());
		int blue = Color.FromArgb(0, 0x60, 0xFF).ToArgb();
		Assert.Equal(blue, plain.GetPixel(16, 6).ToArgb());
		Assert.Equal(blue, plain.GetPixel(26, 16).ToArgb());
		Assert.Equal(Color.White.ToArgb(), plain.GetPixel(27, 17).ToArgb());

		b.SetPixel(0, 0, Color.White);
		b.SetPixel(59, 39, Color.White);
		using Bitmap corners = ImageComparer.Compare(a, b).CreateDifferenceImage();
		Assert.Equal(blue, corners.GetPixel(4, 0).ToArgb());
		Assert.Equal(blue, corners.GetPixel(55, 39).ToArgb());

		// The harmless pixels of an edge that moved.
		using Bitmap c = new(60, 40, PixelFormat.Format24bppRgb);
		using (Graphics g = Graphics.FromImage(c))
		{
			g.FillRectangle(Brushes.White, 21, 10, 3, 3);
		}

		b.SetPixel(0, 0, Color.Black);
		b.SetPixel(59, 39, Color.Black);
		result = ImageComparer.Compare(b, c, Edges);
		Assert.True(result.IsMatch);
		Assert.Equal(6, result.HarmlessPixels);
		using Bitmap harmless = result.CreateDifferenceImage();
		Assert.Equal(Color.FromArgb(0xFF, 0xB0, 0).ToArgb(), harmless.GetPixel(20, 11).ToArgb());
	}

	/// <summary>
	/// Values of scikit-image 0.26 (structural_similarity of the luma, gaussian_weights=True, sigma=1.5,
	/// use_sample_covariance=False, data_range=255) for the same pictures.
	/// </summary>
	[Theory]
	[InlineData("contrast", 0.8269695292882723)]
	[InlineData("box", 0.9587524106880445)]
	[InlineData("mirror", -0.049226473031034695)]
	[InlineData("brighter", 0.9958986055680967)]
	public void StructuralSimilarityAgreesWithAnotherImplementation(string change, double expected)
	{
		using Bitmap a = Pattern((_, _, c) => c, false);
		using Bitmap b = change switch
		{
			"contrast" => Pattern((_, _, c) => (c / 2) + 60, false),
			"box" => Pattern((x, y, c) => y is >= 40 and < 60 && x is >= 30 and < 90 ? 128 : c, false),
			"mirror" => Pattern((_, _, c) => c, true),
			_ => Pattern((_, _, c) => Math.Min(255, c + 10), false),
		};
		double native = ImageComparer.GetStructuralSimilarity(a, b);
		Assert.Equal(expected, native, 5);
		Assert.Equal(native, ImageComparer.GetStructuralSimilarity(b, a), 12);

		SimdLevel level = SimdMath.Limit;
		try
		{
			SimdMath.Limit = SimdLevel.Scalar;
			Assert.Equal(native, ImageComparer.GetStructuralSimilarity(a, b));
		}
		finally
		{
			SimdMath.Limit = level;
		}
	}

	[Theory]
	[InlineData(1, 1)]
	[InlineData(3, 200)]
	[InlineData(200, 4)]
	[InlineData(11, 11)]
	[InlineData(12, 75)]
	public void StructuralSimilarityOfSmallImages(int width, int height)
	{
		using Bitmap a = new(width, height, PixelFormat.Format24bppRgb), b = new(width, height, PixelFormat.Format24bppRgb), c = new(width, height, PixelFormat.Format24bppRgb);
		using (Graphics g = Graphics.FromImage(b))
		{
			g.Clear(Color.White);
		}

		c.SetPixel(width / 2, height / 2, Color.White);
		Assert.Equal(1, ImageComparer.GetStructuralSimilarity(a, a));
		Assert.InRange(ImageComparer.GetStructuralSimilarity(a, b), 0, 0.001);
		Assert.InRange(ImageComparer.GetStructuralSimilarity(a, c), 0, 0.9999);
	}

	[Fact]
	public void ComparesOnSeveralThreads()
	{
		using Bitmap a = Text("Threads", false), b = Text("Threats", false);
		long expected = ImageComparer.Compare(a, b).DifferentPixels;
		double similarity = ImageComparer.GetStructuralSimilarity(a, b);
		Parallel.For(0, 64, _ =>
		{
			Assert.Equal(expected, ImageComparer.Compare(a, b).DifferentPixels);
			Assert.Equal(similarity, ImageComparer.GetStructuralSimilarity(a, b));
		});
	}

	[Fact]
	public void ChecksItsArguments()
	{
		using Bitmap a = new(5, 5), b = new(5, 5);
		Assert.Throws<ArgumentNullException>(() => ImageComparer.Compare(null!, a));
		Assert.Throws<ArgumentNullException>(() => ImageComparer.Compare(a, null!));
		Assert.Throws<ArgumentNullException>(() => ImageComparer.GetStructuralSimilarity(null!, a));
		Assert.Throws<ArgumentNullException>(() => ImageComparer.GetStructuralSimilarity(a, null!));
		Assert.Throws<ArgumentOutOfRangeException>(() => new ImageComparerOptions { Tolerance = 256 });
		Assert.Throws<ArgumentOutOfRangeException>(() => new ImageComparerOptions { EdgeTolerance = 5 });
		Assert.Throws<ArgumentOutOfRangeException>(() => new ImageComparerOptions { RegionDistance = 0 });
		BitmapData data = b.LockBits(new Rectangle(0, 0, 5, 5), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		Assert.Throws<InvalidOperationException>(() => ImageComparer.Compare(a, b));
		b.UnlockBits(data);
		b.Dispose();
		Assert.Throws<ArgumentException>(() => ImageComparer.Compare(a, b));
	}

	private static void CheckAgainstDefinition(Color[,] p, Color[,] q, ImageComparerOptions options, ImageComparisonResult result)
	{
		int width = Math.Max(p.GetLength(0), q.GetLength(0)), height = Math.Max(p.GetLength(1), q.GetLength(1));
		long compared = 0, harmless = 0;
		int max = 0;
		List<Point> different = new();
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				bool inP = Inside(p, x, y), inQ = Inside(q, x, y);
				if ((!inP && !inQ) || options.IgnoredAreas.Any(r => r.Contains(x, y)))
				{
					continue;
				}

				compared++;
				if (!inP || !inQ)
				{
					different.Add(new Point(x, y));
					continue;
				}

				int difference = Visible(p[x, y]).Zip(Visible(q[x, y]), (i, j) => Math.Abs(i - j)).Max();
				max = Math.Max(max, difference);
				if (difference > options.Tolerance)
				{
					if (options.EdgeTolerance > 0 && IsHarmless(x, y))
					{
						harmless++;
					}
					else
					{
						different.Add(new Point(x, y));
					}
				}
			}
		}

		Assert.Equal(compared, result.ComparedPixels);
		Assert.Equal(harmless, result.HarmlessPixels);
		Assert.Equal(max, result.MaxDifference);
		Assert.Equal(different.Count, result.DifferentPixels);

		// The regions: whatever can be reached in steps of at most the distance.
		List<(Rectangle Bounds, long Count)> regions = new();
		HashSet<Point> left = new(different);
		while (left.Count > 0)
		{
			Queue<Point> next = new();
			next.Enqueue(left.First());
			left.Remove(next.Peek());
			Rectangle bounds = Rectangle.Empty;
			long count = 0;
			while (next.Count > 0)
			{
				Point at = next.Dequeue();
				count++;
				bounds = count == 1 ? new Rectangle(at, new Size(1, 1)) : Rectangle.Union(bounds, new Rectangle(at, new Size(1, 1)));
				foreach (Point near in left.Where(o => Math.Abs(o.X - at.X) <= options.RegionDistance && Math.Abs(o.Y - at.Y) <= options.RegionDistance).ToList())
				{
					left.Remove(near);
					next.Enqueue(near);
				}
			}

			regions.Add((bounds, count));
		}

		static string Describe(IEnumerable<(Rectangle Bounds, long Count)> list) => string.Join("\n", list.Select(r => r.ToString()).OrderBy(s => s, StringComparer.Ordinal));
		Assert.Equal(Describe(regions), Describe(result.Regions.Select(r => (r.Bounds, r.DifferentPixels))));

		static bool Inside(Color[,] pixels, int x, int y) => x < pixels.GetLength(0) && y < pixels.GetLength(1);

		// The channels on black and on white, from premultiplied values as the images store them.
		static int[] Visible(Color c)
		{
			int[] black = new[] { c.R, c.G, c.B }.Select(v => ((v * c.A) + 127) / 255).ToArray();
			return black.Concat(black.Select(v => v + 255 - c.A)).ToArray();
		}

		// One move for all pixels at most two pixels away.
		bool IsHarmless(int x, int y)
		{
			int r = options.EdgeTolerance;
			for (int dy = -r; dy < r; dy++)
			{
				for (int dx = -r; dx < r; dx++)
				{
					bool all = true;
					for (int i = -2; i <= 2 && all; i++)
					{
						for (int j = -2; j <= 2 && all; j++)
						{
							int u = x + i, v = y + j;
							if (u >= 0 && v >= 0 && Inside(p, u, v) && Inside(q, u, v) && !options.IgnoredAreas.Any(a => a.Contains(u, v)))
							{
								all = Between(q, p, u, v, u + dx, v + dy) && Between(p, q, u, v, u - dx - 1, v - dy - 1);
							}
						}
					}

					if (all)
					{
						return true;
					}
				}
			}

			return false;
		}

		// The colors, or the sums of three in a row or in a column.
		bool Between(Color[,] own, Color[,] other, int x, int y, int left, int top)
			=> InRange(own, other, x, y, left, top, 0, 0) || InRange(own, other, x, y, left, top, 1, 0) || InRange(own, other, x, y, left, top, 0, 1);

		bool InRange(Color[,] own, Color[,] other, int x, int y, int left, int top, int dx, int dy)
		{
			int tolerance = options.Tolerance * (dx + dy == 0 ? 1 : 3);
			int[] value = Sum(own, x, y, dx, dy);
			List<int[]> near = new();
			for (int i = 0; i < 4; i++)
			{
				near.Add(Sum(other, Math.Clamp(left + (i & 1), 0, other.GetLength(0) - 1), Math.Clamp(top + (i >> 1), 0, other.GetLength(1) - 1), dx, dy));
			}

			return Enumerable.Range(0, value.Length).All(c => near.Min(n => n[c]) - tolerance <= value[c] && value[c] <= near.Max(n => n[c]) + tolerance);
		}

		static int[] Sum(Color[,] pixels, int x, int y, int dx, int dy)
		{
			int[] At(int i, int j) => Visible(pixels[Math.Clamp(i, 0, pixels.GetLength(0) - 1), Math.Clamp(j, 0, pixels.GetLength(1) - 1)]);
			return dx + dy == 0 ? At(x, y) : At(x - dx, y - dy).Zip(At(x, y), (a, b) => a + b).Zip(At(x + dx, y + dy), (a, b) => a + b).ToArray();
		}
	}

	private static Color[,] RandomPixels(Random random, int width, int height)
	{
		Color[] colors = { Color.White, Color.Black, Color.FromArgb(200, 200, 200), Color.FromArgb(128, 255, 0, 0), Color.Transparent, Color.FromArgb(40, 60, 90) };
		Color[,] pixels = new Color[width, height];
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				pixels[x, y] = colors[((x / 5) + (y / 7)) % colors.Length];
				if (random.Next(20) == 0)
				{
					pixels[x, y] = colors[random.Next(colors.Length)];
				}
			}
		}

		return pixels;
	}

	private static Color[,] Change(Random random, Color[,] pixels, bool resize)
	{
		int width = pixels.GetLength(0), height = pixels.GetLength(1);
		Color[,] changed = new Color[Math.Max(1, width + (resize ? random.Next(-6, 7) : 0)), Math.Max(1, height + (resize ? random.Next(-40, 41) : 0))];
		int shift = random.Next(2);
		for (int y = 0; y < changed.GetLength(1); y++)
		{
			for (int x = 0; x < changed.GetLength(0); x++)
			{
				Color c = pixels[Math.Min(width - 1, x + (y > 20 ? shift : 0)), Math.Min(height - 1, y)];
				int noise = random.Next(12) == 0 ? random.Next(-30, 31) : 0;
				changed[x, y] = random.Next(80) == 0
					? Color.FromArgb(random.Next(256), random.Next(256), random.Next(256), random.Next(256))
					: Color.FromArgb(c.A, Math.Clamp(c.R + noise, 0, 255), c.G, c.B);
			}
		}

		return changed;
	}

	private static Bitmap ToBitmap(Color[,] pixels)
	{
		Bitmap bitmap = new(pixels.GetLength(0), pixels.GetLength(1));
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				bitmap.SetPixel(x, y, pixels[x, y]);
			}
		}

		return bitmap;
	}

	private static Bitmap Pattern(Func<int, int, int, int> change, bool mirror)
	{
		Bitmap bitmap = new(200, 150, PixelFormat.Format24bppRgb);
		for (int y = 0; y < 150; y++)
		{
			for (int x = 0; x < 200; x++)
			{
				int c(int v) => change(x, y, v % 256);
				bitmap.SetPixel(mirror ? 199 - x : x, y, Color.FromArgb(c((x * 2) + y), c((x * x / 16) + (y * 3)), c(x * y / 8)));
			}
		}

		return bitmap;
	}

	private static Bitmap Screenshot()
	{
		Bitmap bitmap = new(240, 150);
		using Graphics g = Graphics.FromImage(bitmap);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.Clear(Color.WhiteSmoke);
		g.FillEllipse(Brushes.SteelBlue, 100, 20, 90, 70);
		g.DrawString("Screenshot", SystemFonts.DefaultFont, Brushes.Black, 5, 5);
		return bitmap;
	}

	private static Bitmap Text(string text, bool dark, float dx = 0, float dy = 0, Color? color = null, bool bold = false, int size = 13)
	{
		Bitmap bitmap = new(220, 50, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(dark ? Color.FromArgb(32, 32, 32) : Color.White);
		g.TextRenderingHint = TextRenderingHint.AntiAlias;
		using Font font = new("Arial", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
		using SolidBrush brush = new(color ?? (dark ? Color.White : Color.Black));
		g.DrawString(text, font, brush, 10 + dx, 10 + dy);
		return bitmap;
	}

	private static Bitmap Draw(Bitmap source, Action<Graphics> draw)
	{
		Bitmap bitmap = new(source);
		using Graphics g = Graphics.FromImage(bitmap);
		draw(g);
		return bitmap;
	}
}
