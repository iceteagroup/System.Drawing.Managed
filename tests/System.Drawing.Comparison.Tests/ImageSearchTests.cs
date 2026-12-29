// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Comparison;
using System.Drawing.Drawing2D;
using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;
using System.Drawing.Text;
using Xunit;

namespace System.Drawing.Comparison.Tests;

public class ImageSearchTests
{
	[Fact]
	public void FindsEveryCopy()
	{
		using Bitmap screen = Screen(Color.White), icon = Icon(Color.White);
		IReadOnlyList<ImageMatch> matches = ImageComparer.Find(screen, icon, new() { MinSimilarity = 1 });
		Assert.Equal(new[] { new Point(40, 30), new Point(300, 30), new Point(251, 177) }, matches.Select(m => m.Bounds.Location));
		Assert.All(matches, m => Assert.Equal(1, m.Similarity));
		Assert.All(matches, m => Assert.Equal(icon.Size, m.Bounds.Size));
		Assert.Equal(matches.Select(m => m.Bounds), ImageComparer.Find(screen, icon).Select(m => m.Bounds));
		Assert.Equal(new Point(40, 30), Assert.Single(ImageComparer.Find(screen, icon, new() { MaxMatches = 1 })).Bounds.Location);
		Assert.Equal("24 x 24 at (40, 30): 1", matches[0].ToString());
	}

	[Fact]
	public void TransparentPixelsMatchAnyBackground()
	{
		using Bitmap screen = Screen(Color.DarkSlateBlue), icon = Icon(Color.Transparent), opaque = Icon(Color.White);
		Assert.Empty(ImageComparer.Find(screen, opaque));
		IReadOnlyList<ImageMatch> matches = ImageComparer.Find(screen, icon);
		Assert.Equal(3, matches.Count);
		Assert.All(matches, m => Assert.Equal(1, m.Similarity));
	}

	[Fact]
	public void AnotherColorOrBrightnessIsLessSimilar()
	{
		using Bitmap screen = Screen(Color.White), icon = Icon(Color.White), other = Icon(Color.White, Color.SeaGreen);
		Assert.Empty(ImageComparer.Find(screen, other));
		using Bitmap blank = new(400, 300, PixelFormat.Format24bppRgb);
		Assert.Empty(ImageComparer.Find(blank, icon));
	}

	[Fact]
	public void FindsTextThatIsSmoothedDifferently()
	{
		using Bitmap screen = new(400, 200, PixelFormat.Format24bppRgb), word = new(60, 20, PixelFormat.Format24bppRgb);
		using Font font = new("Arial", 16, GraphicsUnit.Pixel);
		using (Graphics g = Graphics.FromImage(screen))
		{
			g.Clear(Color.White);
			g.TextRenderingHint = TextRenderingHint.AntiAlias;
			g.DrawString("Open", font, Brushes.Black, 50, 40);
			g.DrawString("Save", font, Brushes.Black, 200.3f, 120);
			g.DrawString("Close", font, Brushes.Black, 50, 120);
		}

		using (Graphics g = Graphics.FromImage(word))
		{
			g.Clear(Color.White);
			g.TextRenderingHint = TextRenderingHint.AntiAlias;
			g.DrawString("Save", font, Brushes.Black, 0, 0);
		}

		ImageMatch match = ImageComparer.Find(screen, word, new() { MinSimilarity = 0.8 })[0];
		Assert.Equal(new Rectangle(200, 120, 60, 20), match.Bounds);
		Assert.InRange(match.Similarity, 0.8, 0.999);
	}

	/// <summary>Random pictures against the index computed at every position.</summary>
	[Theory]
	[InlineData(0.5, false)]
	[InlineData(0.9, false)]
	[InlineData(0.5, true)]
	[InlineData(0.8, true)]
	public void AgreesWithTheDefinition(double limit, bool transparent)
	{
		Random random = new(7);
		for (int round = 0; round < 10; round++)
		{
			using Bitmap image = new(random.Next(40, 120), random.Next(40, 110), PixelFormat.Format24bppRgb);
			using (Graphics g = Graphics.FromImage(image))
			{
				g.Clear(Color.White);
				for (int i = 0; i < 25; i++)
				{
					using SolidBrush brush = new(Color.FromArgb(random.Next(256), random.Next(256), random.Next(256)));
					g.FillRectangle(brush, random.Next(-5, 110), random.Next(-5, 100), random.Next(1, 30), random.Next(1, 30));
				}
			}

			int w = random.Next(1, 38), h = random.Next(1, 38);
			using Bitmap picture = image.Clone(new Rectangle(random.Next(image.Width - w), random.Next(image.Height - h), w, h), PixelFormat.Format32bppArgb);
			for (int i = 0; i < 1 + (w * h / 40); i++)
			{
				picture.SetPixel(random.Next(w), random.Next(h), transparent && i > 0 ? Color.FromArgb(random.Next(255), 10, 20, 30) : Color.FromArgb(random.Next(256), 0, 90));
			}

			if (transparent && Enumerable.Range(0, w * h).All(i => picture.GetPixel(i % w, i / w).A < 255))
			{
				picture.SetPixel(0, 0, Color.Red);
			}

			double[,] indices = Indices(image, picture);
			IReadOnlyList<ImageMatch> matches = ImageComparer.Find(image, picture, new() { MinSimilarity = limit });
			CheckGreedy(indices, matches, limit, w, h);

			SimdLevel level = SimdMath.Limit;
			try
			{
				SimdMath.Limit = SimdLevel.Scalar;
				Assert.Equal(matches.Select(m => m.ToString()), ImageComparer.Find(image, picture, new() { MinSimilarity = limit }).Select(m => m.ToString()));
			}
			finally
			{
				SimdMath.Limit = level;
			}
		}
	}

	[Fact]
	public void PicturesOfOneColor()
	{
		using Bitmap image = new(100, 80, PixelFormat.Format24bppRgb), white = new(10, 10, PixelFormat.Format24bppRgb), black = new(10, 10, PixelFormat.Format24bppRgb);
		using (Graphics g = Graphics.FromImage(image))
		{
			g.FillRectangle(Brushes.White, 30, 20, 20, 10);
		}

		using (Graphics g = Graphics.FromImage(white))
		{
			g.Clear(Color.White);
		}

		IReadOnlyList<ImageMatch> matches = ImageComparer.Find(image, white, new() { MinSimilarity = 1 });
		Assert.Equal(new[] { new Rectangle(30, 20, 10, 10), new Rectangle(40, 20, 10, 10) }, matches.Select(m => m.Bounds));
		Assert.Single(ImageComparer.Find(black, black));
		matches = ImageComparer.Find(image, black, new() { MinSimilarity = 1 });
		Assert.All(matches, m => Assert.False(m.Bounds.IntersectsWith(new Rectangle(30, 20, 20, 10))));
		Assert.All(matches, m => Assert.DoesNotContain(matches, o => o != m && o.Bounds.IntersectsWith(m.Bounds)));
	}

	[Fact]
	public void SizesAndArguments()
	{
		using Bitmap image = Screen(Color.White), wide = new(500, 5), clear = new(5, 5);
		Assert.Empty(ImageComparer.Find(image, wide));
		Assert.Equal(new Rectangle(0, 0, 400, 300), Assert.Single(ImageComparer.Find(image, image)).Bounds);
		Assert.Throws<ArgumentException>(() => ImageComparer.Find(image, clear));
		Assert.Throws<ArgumentNullException>(() => ImageComparer.Find(null!, clear));
		Assert.Throws<ArgumentNullException>(() => ImageComparer.Find(image, null!));
		Assert.Throws<ArgumentOutOfRangeException>(() => new ImageSearchOptions { MinSimilarity = 0 });
		Assert.Throws<ArgumentOutOfRangeException>(() => new ImageSearchOptions { MinSimilarity = 1.1 });
		Assert.Throws<ArgumentOutOfRangeException>(() => new ImageSearchOptions { MaxMatches = 0 });
	}

	/// <summary>Each match has the index of its place, no better place was free, and no free place is left.</summary>
	private static void CheckGreedy(double[,] indices, IReadOnlyList<ImageMatch> matches, double limit, int w, int h)
	{
		const double Near = 1e-4;
		bool[,] taken = new bool[indices.GetLength(0), indices.GetLength(1)];
		foreach (ImageMatch match in matches)
		{
			Assert.False(taken[match.Bounds.X, match.Bounds.Y]);
			Assert.InRange(match.Similarity, indices[match.Bounds.X, match.Bounds.Y] - Near, indices[match.Bounds.X, match.Bounds.Y] + Near);
			Assert.True(match.Similarity >= limit);
			for (int y = 0; y < indices.GetLength(1); y++)
			{
				for (int x = 0; x < indices.GetLength(0); x++)
				{
					Assert.True(taken[x, y] || indices[x, y] <= match.Similarity + Near);
				}
			}

			for (int y = Math.Max(0, match.Bounds.Y - h + 1); y < Math.Min(indices.GetLength(1), match.Bounds.Y + h); y++)
			{
				for (int x = Math.Max(0, match.Bounds.X - w + 1); x < Math.Min(indices.GetLength(0), match.Bounds.X + w); x++)
				{
					taken[x, y] = true;
				}
			}
		}

		for (int y = 0; y < indices.GetLength(1); y++)
		{
			for (int x = 0; x < indices.GetLength(0); x++)
			{
				Assert.True(taken[x, y] || indices[x, y] < limit + Near, $"{x}, {y}: {indices[x, y]}");
			}
		}
	}

	private static double[,] Indices(Bitmap image, Bitmap picture)
	{
		int w = picture.Width, h = picture.Height;
		Color[,] a = Read(image), b = Read(picture);
		double[,] indices = new double[image.Width - w + 1, image.Height - h + 1];
		for (int y = 0; y < indices.GetLength(1); y++)
		{
			for (int x = 0; x < indices.GetLength(0); x++)
			{
				double worst = 1;
				foreach (Func<Color, int> channel in new Func<Color, int>[] { c => c.R, c => c.G, c => c.B })
				{
					long n = 0, p = 0, q = 0, pp = 0, qq = 0, pq = 0;
					for (int j = 0; j < h; j++)
					{
						for (int i = 0; i < w; i++)
						{
							if (b[i, j].A == 255)
							{
								int s = channel(a[x + i, y + j]), t = channel(b[i, j]);
								n++;
								p += s;
								q += t;
								pp += s * s;
								qq += t * t;
								pq += s * t;
							}
						}
					}

					double ma = (double)p / n, mb = (double)q / n;
					double va = ((double)pp / n) - (ma * ma), vb = ((double)qq / n) - (mb * mb), cov = ((double)pq / n) - (ma * mb);
					worst = Math.Min(worst, ((2 * ma * mb) + 6.5025) * ((2 * cov) + 58.5225) / (((ma * ma) + (mb * mb) + 6.5025) * (va + vb + 58.5225)));
				}

				indices[x, y] = worst;
			}
		}

		return indices;
	}

	private static Color[,] Read(Bitmap bitmap)
	{
		Color[,] pixels = new Color[bitmap.Width, bitmap.Height];
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				pixels[x, y] = bitmap.GetPixel(x, y);
			}
		}

		return pixels;
	}

	private static Bitmap Icon(Color back, Color? color = null)
	{
		Bitmap icon = new(24, 24);
		using Graphics g = Graphics.FromImage(icon);
		g.Clear(back);
		using SolidBrush brush = new(color ?? Color.OrangeRed);
		g.FillEllipse(brush, 3, 3, 17, 17);
		g.FillRectangle(Brushes.Navy, 10, 6, 3, 11);
		return icon;
	}

	private static Bitmap Screen(Color back)
	{
		Bitmap screen = new(400, 300, PixelFormat.Format24bppRgb);
		using Graphics g = Graphics.FromImage(screen);
		g.Clear(back);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		using Font font = new("Arial", 13, GraphicsUnit.Pixel);
		for (int y = 60; y < 170; y += 18)
		{
			g.DrawString("Some lines of text to look through", font, Brushes.Gray, 10, y);
		}

		using Bitmap icon = Icon(Color.Transparent);
		foreach (Point at in new[] { new Point(40, 30), new Point(300, 30), new Point(251, 177) })
		{
			g.DrawImageUnscaled(icon, at);
		}

		return screen;
	}
}
