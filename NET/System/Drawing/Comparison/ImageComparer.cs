// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Drawing.Engine.Pixels;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading;

namespace System.Drawing.Comparison;

/// <summary>
/// Compares two images: which pixels differ, where, and how much, for tests of user interfaces and renderers.
/// </summary>
/// <remarks>
/// The active frame of each image is compared, with 8 bits per color channel, whatever the pixel formats. The images
/// are only read: several threads can compare the same image.
/// </remarks>
public static class ImageComparer
{
	/// <summary>The rows one parallel step compares.</summary>
	private const int BandHeight = 32;

	/// <summary>
	/// Compares two images pixel by pixel.
	/// </summary>
	/// <param name="expected">The reference image.</param>
	/// <param name="actual">The image to check.</param>
	/// <param name="options">What to tolerate and to ignore, or <see langword="null"/> to count every difference.</param>
	/// <returns>The differences.</returns>
	/// <remarks>
	/// Images of different sizes are compared from their top left corner: the pixels that only one of them has are
	/// different.
	/// </remarks>
	/// <exception cref="ArgumentNullException">An image is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">An image is locked by <see cref="Bitmap.LockBits(Rectangle, Imaging.ImageLockMode, Imaging.PixelFormat)"/>.</exception>
	public static ImageComparisonResult Compare(Image expected, Image actual, ImageComparerOptions? options = null)
	{
		Arguments.ThrowIfNull(expected);
		Arguments.ThrowIfNull(actual);
		options ??= new ImageComparerOptions();

		Comparison comparison = new(expected.Raster, actual.Raster, options);
		int bands = (comparison.Height + BandHeight - 1) / BandHeight;
		ParallelRows.For(0, bands, (long)comparison.Width * BandHeight, () => new Worker(comparison), static (band, worker) => worker.Compare(band));
		GC.KeepAlive(expected);
		GC.KeepAlive(actual);
		return comparison.GetResult();
	}

	/// <summary>
	/// Computes the structural similarity (SSIM) of two images, which judges like an eye: a slightly different
	/// brightness everywhere costs little, a lost detail costs much.
	/// </summary>
	/// <param name="expected">The reference image.</param>
	/// <param name="actual">The image to check.</param>
	/// <returns>1 for images that look the same, less the more they differ, seldom below 0.</returns>
	/// <remarks>
	/// The mean SSIM index of Wang, Bovik, Sheikh and Simoncelli, "Image Quality Assessment: From Error Visibility to
	/// Structural Similarity" (2004), of the luma (ITU-R BT.601), with the paper's Gaussian window of 11 x 11 pixels. In
	/// an image smaller than that the window has the image's size. Images with transparent pixels are judged on
	/// black and on white, and the lower value counts.
	/// </remarks>
	/// <exception cref="ArgumentNullException">An image is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The images have different sizes.</exception>
	/// <exception cref="InvalidOperationException">An image is locked by <see cref="Bitmap.LockBits(Rectangle, Imaging.ImageLockMode, Imaging.PixelFormat)"/>.</exception>
	public static double GetStructuralSimilarity(Image expected, Image actual)
	{
		Arguments.ThrowIfNull(expected);
		Arguments.ThrowIfNull(actual);
		PixelBuffer a = expected.Raster, b = actual.Raster;
		if (a.Width != b.Width || a.Height != b.Height)
		{
			throw new ArgumentException("The structural similarity needs images of the same size.", nameof(actual));
		}

		double similarity = StructuralSimilarity.Compute(a, b);
		GC.KeepAlive(expected);
		GC.KeepAlive(actual);
		return similarity;
	}

	/// <summary>
	/// Finds a small picture in a larger one, such as an icon or a button in a screenshot.
	/// </summary>
	/// <param name="image">The image to search.</param>
	/// <param name="picture">
	/// The picture to find, at the size that it has in the image. Pixels that are not opaque match anything, so an icon is
	/// found on every background.
	/// </param>
	/// <param name="options">How similar a match must be, or <see langword="null"/> for the defaults.</param>
	/// <returns>The places that show the picture, the most similar first. They do not overlap. Empty when there is none.</returns>
	/// <remarks>
	/// The similarity is the SSIM index (see <see cref="GetStructuralSimilarity"/>) with the whole picture as its only
	/// window, of the red, the green or the blue channel, whichever is lowest: another brightness, contrast or color
	/// costs as well as another shape. Transparent pixels of <paramref name="image"/> count as white. A picture that is
	/// scaled or turned in the image is not found.
	/// </remarks>
	/// <exception cref="ArgumentNullException">An image is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The picture has no opaque pixel.</exception>
	/// <exception cref="InvalidOperationException">An image is locked by <see cref="Bitmap.LockBits(Rectangle, Imaging.ImageLockMode, Imaging.PixelFormat)"/>.</exception>
	public static IReadOnlyList<ImageMatch> Find(Image image, Image picture, ImageSearchOptions? options = null)
	{
		Arguments.ThrowIfNull(image);
		Arguments.ThrowIfNull(picture);
		ImageMatch[] matches = ImageSearch.Find(image.Raster, picture.Raster, options ?? new ImageSearchOptions());
		GC.KeepAlive(image);
		GC.KeepAlive(picture);
		return matches;
	}

	/// <summary>
	/// Returns whether two buffers store pixels in the same way, so that rows with the same bytes have the same pixels.
	/// </summary>
	/// <param name="a">A buffer.</param>
	/// <param name="b">Another buffer.</param>
	/// <returns><see langword="true"/> when their bytes can be compared.</returns>
	internal static bool HasSameStorage(PixelBuffer a, PixelBuffer b)
		=> a.Layout == b.Layout && (!PixelLayoutInfo.IsIndexed(a.Layout) || a.PaletteSpan.SequenceEqual(b.PaletteSpan));

	/// <summary>Returns the bytes of the first <paramref name="width"/> whole pixels of a row.</summary>
	/// <param name="buffer">The buffer.</param>
	/// <param name="y">The row.</param>
	/// <param name="width">The number of pixels.</param>
	/// <returns>The bytes; of a pixel that shares its byte with others, all of it.</returns>
	internal static ReadOnlySpan<byte> RowBytes(PixelBuffer buffer, int y, int width)
		=> buffer.Row(y).Slice(0, (int)((((long)width * PixelLayoutInfo.BitsPerPixel(buffer.Layout)) + 7) / 8));

	/// <summary>
	/// Returns the largest visible difference of a color channel of two premultiplied pixels: on black, or on white,
	/// where the background adds 255 - alpha to every channel. Any other background gives a value between.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int Difference(uint p, uint q, out int sum, out int squares)
	{
		int alpha = (int)(p >> 24) - (int)(q >> 24);
		int r = Channel((int)((p >> 16) & 0xFF) - (int)((q >> 16) & 0xFF), alpha);
		int g = Channel((int)((p >> 8) & 0xFF) - (int)((q >> 8) & 0xFF), alpha);
		int b = Channel((int)(p & 0xFF) - (int)(q & 0xFF), alpha);
		sum = r + g + b;
		squares = (r * r) + (g * g) + (b * b);
		return Math.Max(r, Math.Max(g, b));

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static int Channel(int onBlack, int alpha) => Math.Max(Math.Abs(onBlack), Math.Abs(onBlack - alpha));
	}

	/// <summary>A run of different pixels in a row, with gaps up to the region distance.</summary>
	private struct Run
	{
		public int Left;
		public int Right;
		public int Count;
		public int Max;
	}

	/// <summary>The color channels of a premultiplied pixel, or of a sum of pixels, on black and on white (less a constant).</summary>
	private struct Channels
	{
		private int r;
		private int g;
		private int b;
		private int whiteR;
		private int whiteG;
		private int whiteB;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public Channels(uint pixel)
		{
			int alpha = (int)(pixel >> 24);
			this.r = (int)((pixel >> 16) & 0xFF);
			this.g = (int)((pixel >> 8) & 0xFF);
			this.b = (int)(pixel & 0xFF);
			this.whiteR = this.r - alpha;
			this.whiteG = this.g - alpha;
			this.whiteB = this.b - alpha;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Add(in Channels other)
		{
			this.r += other.r;
			this.g += other.g;
			this.b += other.b;
			this.whiteR += other.whiteR;
			this.whiteG += other.whiteG;
			this.whiteB += other.whiteB;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void TakeSmaller(in Channels other)
		{
			this.r = Math.Min(this.r, other.r);
			this.g = Math.Min(this.g, other.g);
			this.b = Math.Min(this.b, other.b);
			this.whiteR = Math.Min(this.whiteR, other.whiteR);
			this.whiteG = Math.Min(this.whiteG, other.whiteG);
			this.whiteB = Math.Min(this.whiteB, other.whiteB);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void TakeLarger(in Channels other)
		{
			this.r = Math.Max(this.r, other.r);
			this.g = Math.Max(this.g, other.g);
			this.b = Math.Max(this.b, other.b);
			this.whiteR = Math.Max(this.whiteR, other.whiteR);
			this.whiteG = Math.Max(this.whiteG, other.whiteG);
			this.whiteB = Math.Max(this.whiteB, other.whiteB);
		}

		public readonly bool IsBetween(in Channels min, in Channels max, int tolerance)
			=> this.r >= min.r - tolerance && this.r <= max.r + tolerance
				&& this.g >= min.g - tolerance && this.g <= max.g + tolerance
				&& this.b >= min.b - tolerance && this.b <= max.b + tolerance
				&& this.whiteR >= min.whiteR - tolerance && this.whiteR <= max.whiteR + tolerance
				&& this.whiteG >= min.whiteG - tolerance && this.whiteG <= max.whiteG + tolerance
				&& this.whiteB >= min.whiteB - tolerance && this.whiteB <= max.whiteB + tolerance;
	}

#pragma warning disable SA1401 // Fields: private to the comparer.
	/// <summary>The inputs and the collected results of one comparison.</summary>
	private sealed class Comparison
	{
		public readonly PixelBuffer Expected;
		public readonly PixelBuffer Actual;
		public readonly int Width;
		public readonly int Height;
		public readonly int CommonWidth;
		public readonly int CommonHeight;
		public readonly int Tolerance;
		public readonly int EdgeTolerance;
		public readonly int RegionDistance;
		public readonly bool SameStorage;
		public readonly Rectangle[] Ignored;
		public readonly ushort[]?[] Marks;
		public readonly Run[]?[] Runs;

		private long compared;
		private long common;
		private long different;
		private long harmless;
		private long sum;
		private long squares;
		private int max;

		public Comparison(PixelBuffer expected, PixelBuffer actual, ImageComparerOptions options)
		{
			this.Expected = expected;
			this.Actual = actual;
			this.Width = Math.Max(expected.Width, actual.Width);
			this.Height = Math.Max(expected.Height, actual.Height);
			this.CommonWidth = Math.Min(expected.Width, actual.Width);
			this.CommonHeight = Math.Min(expected.Height, actual.Height);
			this.Tolerance = options.Tolerance;
			this.EdgeTolerance = options.EdgeTolerance;
			this.RegionDistance = options.RegionDistance;
			this.SameStorage = HasSameStorage(expected, actual);
			this.Marks = new ushort[]?[this.Height];
			this.Runs = new Run[]?[this.Height];

			List<Rectangle> ignored = new();
			foreach (Rectangle area in options.IgnoredAreas)
			{
				Rectangle inside = Rectangle.Intersect(area, new Rectangle(0, 0, this.Width, this.Height));
				if (inside.Width > 0 && inside.Height > 0)
				{
					ignored.Add(inside);
				}
			}

			this.Ignored = ignored.ToArray();
		}

		public void Add(long compared, long common, long different, long harmless, long sum, long squares, int max)
		{
			lock (this.Marks)
			{
				this.compared += compared;
				this.common += common;
				this.different += different;
				this.harmless += harmless;
				this.sum += sum;
				this.squares += squares;
				this.max = Math.Max(this.max, max);
			}
		}

		public ImageComparisonResult GetResult()
		{
			double channels = 3.0 * this.common;
			return new ImageComparisonResult(
				new Size(this.Expected.Width, this.Expected.Height),
				new Size(this.Actual.Width, this.Actual.Height),
				this.Marks,
				this.different == 0 ? Array.Empty<ImageDifferenceRegion>() : this.FindRegions())
			{
				ComparedPixels = this.compared,
				DifferentPixels = this.different,
				HarmlessPixels = this.harmless,
				MaxDifference = this.max,
				MeanDifference = this.common == 0 ? 0 : this.sum / channels,
				PeakSignalToNoiseRatio = this.squares == 0 ? double.PositiveInfinity : 10 * Math.Log10(255.0 * 255.0 * channels / this.squares),
			};
		}

		/// <summary>Joins the runs of the rows into regions: a union-find over the runs near each other.</summary>
		private ImageDifferenceRegion[] FindRegions()
		{
			// The runs of all rows in one list; starts[y] is the first of row y.
			int[] starts = new int[this.Height + 1];
			for (int y = 0; y < this.Height; y++)
			{
				starts[y + 1] = starts[y] + (this.Runs[y]?.Length ?? 0);
			}

			Run[] runs = new Run[starts[this.Height]];
			int[] parents = new int[runs.Length];
			for (int i = 0; i < parents.Length; i++)
			{
				parents[i] = i;
			}

			int distance = this.RegionDistance;
			for (int y = 0; y < this.Height; y++)
			{
				if (this.Runs[y] is not { } own)
				{
					continue;
				}

				own.CopyTo(runs, starts[y]);
				for (int above = Math.Max(0, y - distance); above < y; above++)
				{
					// Both rows are in order from left to right: one pass finds every pair that is near enough.
					int i = starts[y], j = starts[above];
					while (i < starts[y + 1] && j < starts[above + 1])
					{
						if ((long)runs[i].Left - runs[j].Right <= distance && (long)runs[j].Left - runs[i].Right <= distance)
						{
							Join(parents, i, j);
						}

						if (runs[i].Right < runs[j].Right)
						{
							i++;
						}
						else
						{
							j++;
						}
					}
				}
			}

			Dictionary<int, (int Left, int Top, int Right, int Bottom, long Count, int Max)> found = new();
			for (int y = 0; y < this.Height; y++)
			{
				for (int i = starts[y]; i < starts[y + 1]; i++)
				{
					int root = Root(parents, i);
					Run run = runs[i];
					found[root] = found.TryGetValue(root, out var r)
						? (Math.Min(r.Left, run.Left), r.Top, Math.Max(r.Right, run.Right), y, r.Count + run.Count, Math.Max(r.Max, run.Max))
						: (run.Left, y, run.Right, y, run.Count, run.Max);
				}
			}

			ImageDifferenceRegion[] regions = new ImageDifferenceRegion[found.Count];
			int n = 0;
			foreach (var r in found.Values)
			{
				regions[n++] = new ImageDifferenceRegion(Rectangle.FromLTRB(r.Left, r.Top, r.Right + 1, r.Bottom + 1), r.Count, r.Max);
			}

			// The largest first; those of the same size from top to bottom and left to right.
			Array.Sort(regions, static (a, b) =>
			{
				int order = b.DifferentPixels.CompareTo(a.DifferentPixels);
				order = order != 0 ? order : a.Bounds.Y.CompareTo(b.Bounds.Y);
				order = order != 0 ? order : a.Bounds.X.CompareTo(b.Bounds.X);
				order = order != 0 ? order : a.Bounds.Height.CompareTo(b.Bounds.Height);
				return order != 0 ? order : a.Bounds.Width.CompareTo(b.Bounds.Width);
			});
			return regions;
		}

		private static int Root(int[] parents, int i)
		{
			while (parents[i] != i)
			{
				parents[i] = parents[parents[i]];
				i = parents[i];
			}

			return i;
		}

		private static void Join(int[] parents, int i, int j)
		{
			int a = Root(parents, i), b = Root(parents, j);
			parents[Math.Max(a, b)] = Math.Min(a, b);
		}
	}
#pragma warning restore SA1401

	/// <summary>The buffers of one thread.</summary>
	private sealed class Worker
	{
		/// <summary>How far around a pixel one move must explain every pixel.</summary>
		private const int Around = 2;

		private readonly Comparison comparison;
		private readonly uint[]?[] expectedRows;
		private readonly uint[]?[] actualRows;
		private readonly uint[]?[] expectedOnWhite;
		private readonly uint[]?[] actualOnWhite;
		private readonly bool[] loaded;
		private readonly bool[] opaque;
		private readonly ulong[]?[] moves;
		private readonly bool[]?[] movesKnown;
		private readonly bool[] movesLoaded;
		private readonly bool[]? ignored;
		private readonly ulong[] found = new ulong[Vector<uint>.Count];
		private readonly List<Run> runs = new();
		private int firstRow;

		public Worker(Comparison comparison)
		{
			this.comparison = comparison;
			int rows = BandHeight + (2 * (comparison.EdgeTolerance + 1 + Around));
			this.expectedRows = new uint[]?[rows];
			this.actualRows = new uint[]?[rows];
			this.expectedOnWhite = new uint[]?[rows];
			this.actualOnWhite = new uint[]?[rows];
			this.loaded = new bool[rows];
			this.opaque = new bool[rows];
			this.moves = new ulong[]?[rows];
			this.movesKnown = new bool[]?[rows];
			this.movesLoaded = new bool[rows];
			this.ignored = comparison.Ignored.Length > 0 ? new bool[comparison.Width] : null;
		}

		public void Compare(int band)
		{
			Comparison c = this.comparison;
			int from = band * BandHeight, to = Math.Min(c.Height, from + BandHeight);
			this.firstRow = from - c.EdgeTolerance - 1 - Around;
			Array.Clear(this.movesLoaded, 0, this.movesLoaded.Length);
			Array.Clear(this.loaded, 0, this.loaded.Length);

			long compared = 0, common = 0, different = 0, harmless = 0, sum = 0, squares = 0;
			int max = 0;
			for (int y = from; y < to; y++)
			{
				bool[]? skip = this.GetIgnored(y);
				int commonWidth = y < c.CommonHeight ? c.CommonWidth : 0;
				ushort[]? marks = null;

				// Where neither image has a pixel, beside the smaller of two images that overlap like a cross, nothing is compared.
				int width = Math.Max(y < c.Expected.Height ? c.Expected.Width : 0, y < c.Actual.Height ? c.Actual.Width : 0);
				if (commonWidth > 0 && !(c.SameStorage && RowBytes(c.Expected, y, commonWidth).SequenceEqual(RowBytes(c.Actual, y, commonWidth))))
				{
					this.Load(y);
					ReadOnlySpan<uint> p = this.expectedRows[y - this.firstRow].AsSpan(0, commonWidth);
					ReadOnlySpan<uint> q = this.actualRows[y - this.firstRow].AsSpan(0, commonWidth);
					bool vectors = SimdMath.UseVector;
					for (int x = 0; x < p.Length; x++)
					{
						if (vectors && x % Vector<uint>.Count == 0)
						{
							x = SkipEqual(this.expectedRows[y - this.firstRow]!, this.actualRows[y - this.firstRow]!, x, p.Length);
							if (x == p.Length)
							{
								break;
							}
						}

						if (p[x] == q[x] || (skip != null && skip[x]))
						{
							continue;
						}

						int difference = Difference(p[x], q[x], out int s, out int sq);
						sum += s;
						squares += sq;
						max = Math.Max(max, difference);
						if (difference <= c.Tolerance)
						{
							continue;
						}

						marks ??= new ushort[c.Width];
						different++;
						marks[x] = (ushort)(ImageComparisonResult.Different | difference);
					}

					if (marks != null && c.EdgeTolerance > 0)
					{
						int moved = this.MarkHarmless(marks, y);
						harmless += moved;
						different -= moved;
					}
				}

				for (int x = commonWidth; x < width; x++)
				{
					if (skip == null || !skip[x])
					{
						marks ??= new ushort[c.Width];
						different++;
						marks[x] = ImageComparisonResult.Different | 255;
					}
				}

				compared += width - (skip == null ? 0 : CountTrue(skip, width));
				common += commonWidth - (skip == null ? 0 : CountTrue(skip, commonWidth));
				if (marks != null)
				{
					c.Marks[y] = marks;
					c.Runs[y] = this.FindRuns(marks);
				}
			}

			c.Add(compared, common, different, harmless, sum, squares, max);
		}

		/// <summary>Returns the start of the first vector from <paramref name="x"/> that is not equal in both rows, or of the rest of the row.</summary>
		private static int SkipEqual(uint[] a, uint[] b, int x, int width)
		{
			while (x <= width - Vector<uint>.Count && Vector.EqualsAll(new Vector<uint>(a, x), new Vector<uint>(b, x)))
			{
				x += Vector<uint>.Count;
			}

			return x;
		}

		private static int CountTrue(bool[] values, int count)
		{
			int n = 0;
			for (int i = 0; i < count; i++)
			{
				n += values[i] ? 1 : 0;
			}

			return n;
		}

		/// <summary>
		/// Returns whether the colors of a pixel lie between the four colors at (<paramref name="left"/>,
		/// <paramref name="top"/>) in the other image, but for the tolerance: for each channel, on black and on white. An
		/// edge that moved by a part of a pixel spreads a thin line over two pixels, neither of which is as dark as the
		/// line was: so the sums of three pixels in a row or in a column, which such a move keeps, may take the place of
		/// the colors.
		/// </summary>
		private bool IsExplained(PixelBuffer image, uint[]?[] rows, PixelBuffer other, uint[]?[] otherRows, int x, int y, int left, int top)
			=> this.IsWithinRange(image, rows, other, otherRows, x, y, left, top, 0, 0)
				|| this.IsWithinRange(image, rows, other, otherRows, x, y, left, top, 1, 0)
				|| this.IsWithinRange(image, rows, other, otherRows, x, y, left, top, 0, 1);

		private bool IsWithinRange(PixelBuffer image, uint[]?[] rows, PixelBuffer other, uint[]?[] otherRows, int x, int y, int left, int top, int stepX, int stepY)
		{
			// Outside the image its border goes on.
			int x0 = Clamp(left, other.Width), x1 = Clamp(left + 1, other.Width), y0 = Clamp(top, other.Height), y1 = Clamp(top + 1, other.Height);
			Channels min = this.Sample(other, otherRows, x0, y0, stepX, stepY), max = min;
			Channels near = this.Sample(other, otherRows, x1, y0, stepX, stepY);
			min.TakeSmaller(near);
			max.TakeLarger(near);
			near = this.Sample(other, otherRows, x0, y1, stepX, stepY);
			min.TakeSmaller(near);
			max.TakeLarger(near);
			near = this.Sample(other, otherRows, x1, y1, stepX, stepY);
			min.TakeSmaller(near);
			max.TakeLarger(near);
			return this.Sample(image, rows, x, y, stepX, stepY).IsBetween(min, max, this.comparison.Tolerance * (stepX + stepY == 0 ? 1 : 3));

			static int Clamp(int value, int size) => Math.Max(0, Math.Min(size - 1, value));
		}

		/// <summary>Returns a pixel, or the sum of it and its two neighbors in a direction. Outside, the border goes on.</summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private Channels Sample(PixelBuffer image, uint[]?[] rows, int x, int y, int stepX, int stepY)
		{
			uint[] row = rows[y - this.firstRow]!;
			Channels sum = new(row[x]);
			if (stepX != 0)
			{
				sum.Add(new Channels(row[Math.Max(0, x - 1)]));
				sum.Add(new Channels(row[Math.Min(image.Width - 1, x + 1)]));
			}
			else if (stepY != 0)
			{
				sum.Add(new Channels(rows[Math.Max(0, y - 1) - this.firstRow]![x]));
				sum.Add(new Channels(rows[Math.Min(image.Height - 1, y + 1) - this.firstRow]![x]));
			}

			return sum;
		}

		/// <summary>Returns which pixels of a row are ignored, or null when none is.</summary>
		private bool[]? GetIgnored(int y)
		{
			if (this.ignored == null)
			{
				return null;
			}

			bool any = false;
			foreach (Rectangle area in this.comparison.Ignored)
			{
				if (y >= area.Top && y < area.Bottom)
				{
					if (!any)
					{
						Array.Clear(this.ignored, 0, this.ignored.Length);
						any = true;
					}

					this.ignored.AsSpan(area.Left, area.Width).Fill(true);
				}
			}

			return any ? this.ignored : null;
		}

		/// <summary>Converts a row of both images to premultiplied pixels, once per band.</summary>
		private void Load(int y)
		{
			int index = y - this.firstRow;
			if (!this.loaded[index])
			{
				this.loaded[index] = true;
				Convert(this.comparison.Expected, y, ref this.expectedRows[index]);
				Convert(this.comparison.Actual, y, ref this.actualRows[index]);
				if (this.comparison.EdgeTolerance > 0)
				{
					this.opaque[index] = IsOpaque(this.expectedRows[index]) && IsOpaque(this.actualRows[index]);
					if (!this.opaque[index])
					{
						PutOnWhite(this.expectedRows[index], ref this.expectedOnWhite[index]);
						PutOnWhite(this.actualRows[index], ref this.actualOnWhite[index]);
					}
				}
			}

			static void Convert(PixelBuffer buffer, int y, ref uint[]? row)
			{
				if (y < 0 || y >= buffer.Height)
				{
					row = null;
					return;
				}

				row ??= new uint[buffer.Width];
				PixelConverter.ToPArgb(buffer.Layout, buffer.Row(y), 0, buffer.PaletteSpan, row);
			}

			static bool IsOpaque(uint[]? row)
			{
				uint all = uint.MaxValue;
				foreach (uint pixel in row ?? Array.Empty<uint>())
				{
					all &= pixel;
				}

				return all >> 24 == 255;
			}

			static void PutOnWhite(uint[]? row, ref uint[]? white)
			{
				if (row == null)
				{
					return;
				}

				white ??= new uint[row.Length];
				for (int x = 0; x < white.Length; x++)
				{
					// The channels of a premultiplied pixel are at most its alpha; if they are not, white is the most that can be seen.
					uint pixel = row[x], rest = 255 - (pixel >> 24);
					white[x] = Math.Min(255, ((pixel >> 16) & 0xFF) + rest) << 16 | Math.Min(255, ((pixel >> 8) & 0xFF) + rest) << 8 | Math.Min(255, (pixel & 0xFF) + rest);
				}
			}
		}

		/// <summary>Marks the different pixels of a row that a move explains as harmless, and returns their number.</summary>
		private int MarkHarmless(ushort[] marks, int y)
		{
			int count = 0, width = this.comparison.CommonWidth;
			ulong[] found = this.found;
			for (int start = 0; start < width; start += found.Length)
			{
				int end = Math.Min(width, start + found.Length), x = start;
				while (x < end && marks[x] == 0)
				{
					x++;
				}

				if (x == end)
				{
					continue;
				}

				bool known = this.FindHarmless(start, y);
				for (; x < end; x++)
				{
					if (marks[x] != 0 && (known ? found[x - start] != 0 : this.IsHarmless(x, y)))
					{
						marks[x] ^= ImageComparisonResult.Different | ImageComparisonResult.Harmless;
						count++;
					}
				}
			}

			return count;
		}

		/// <summary>
		/// Does the work of <see cref="IsHarmless"/> for the pixels from <paramref name="x"/> that fill a vector: the moves that
		/// remain for each go to <see cref="found"/>. Returns false, and does nothing, near the left and right borders.
		/// </summary>
		private bool FindHarmless(int x, int y)
		{
			Comparison c = this.comparison;
			int count = Vector<uint>.Count;
			if (!SimdMath.UseVector || x < Around || x + count + Around > c.CommonWidth)
			{
				return false;
			}

			Vector<ulong> low = ~Vector<ulong>.Zero, high = low;
			for (int i = Math.Max(0, y - Around); i <= Math.Min(c.CommonHeight - 1, y + Around); i++)
			{
				this.LearnMoves(x - Around, x, i);
				this.LearnMoves(x, x + count, i);
				this.LearnMoves(x + count, x + count + Around, i);
				ulong[] moves = this.moves[i - this.firstRow]!;
				for (int j = -Around; j <= Around; j++)
				{
					low &= new Vector<ulong>(moves, x + j);
					high &= new Vector<ulong>(moves, x + j + Vector<ulong>.Count);
				}
			}

			low.CopyTo(this.found);
			high.CopyTo(this.found, Vector<ulong>.Count);
			return true;
		}

		/// <summary>
		/// Returns whether one move explains the pixel and all pixels around it. Asking only for the pixel would let every
		/// stroke of a letter find an explanation of its own, and an 8 pass for a 9.
		/// </summary>
		private bool IsHarmless(int x, int y)
		{
			Comparison c = this.comparison;
			ulong moves = this.GetMoves(x, y);
			for (int i = Math.Max(0, y - Around); i <= Math.Min(c.CommonHeight - 1, y + Around); i++)
			{
				for (int j = Math.Max(0, x - Around); j <= Math.Min(c.CommonWidth - 1, x + Around) && moves != 0; j++)
				{
					moves &= this.GetMoves(j, i);
				}
			}

			return moves != 0;
		}

		/// <summary>
		/// Returns the moves that explain the difference of a pixel, one bit each: bit 0 for a move by -r to -r + 1 pixels
		/// in both directions, where r is the edge tolerance, then one pixel farther to the right for each bit, row by row.
		/// </summary>
		private ulong GetMoves(int x, int y)
		{
			this.LearnMoves(x, x + 1, y);
			return this.moves[y - this.firstRow]![x];
		}

		/// <summary>
		/// Finds the moves of the pixels of a row from <paramref name="from"/> to <paramref name="to"/> (exclusive), which one
		/// vector holds, unless they are known.
		/// </summary>
		private void LearnMoves(int from, int to, int y)
		{
			int row = y - this.firstRow;
			ulong[] cache = this.moves[row] ??= new ulong[this.comparison.CommonWidth];
			bool[] known = this.movesKnown[row] ??= new bool[this.comparison.CommonWidth];
			if (!this.movesLoaded[row])
			{
				this.movesLoaded[row] = true;
				Array.Clear(known, 0, known.Length);
			}

			int start = from - (from % Vector<uint>.Count);
			for (int x = from; x < to; x++)
			{
				if (known[x])
				{
					continue;
				}

				if (this.FindMoves(start, y, cache))
				{
					known.AsSpan(start, Vector<uint>.Count).Fill(true);
					return;
				}

				known[x] = true;
				cache[x] = this.FindMoves(x, y);
			}
		}

		/// <summary>
		/// Does the work of <see cref="FindMoves(int, int)"/> for the pixels from <paramref name="x"/> that fill a vector. Returns
		/// false, and does nothing, near the borders, where the pixels to look at are not in a row.
		/// </summary>
		private bool FindMoves(int x, int y, ulong[] moves)
		{
			Comparison c = this.comparison;
			int radius = c.EdgeTolerance, reach = radius + 1, count = Vector<uint>.Count;
			if (!SimdMath.UseVector || x < reach || x + count + reach > c.CommonWidth || y < reach || y + reach >= c.CommonHeight)
			{
				return false;
			}

			int row = y - this.firstRow;
			bool opaque = true;
			for (int i = -reach; i <= reach; i++)
			{
				this.Load(y + i);
				opaque &= this.opaque[row + i];
			}

			Vector<uint> all = ~Vector<uint>.Zero;
			Vector<uint> equal = Vector.Equals(new Vector<uint>(this.expectedRows[row]!, x), new Vector<uint>(this.actualRows[row]!, x));
			if (radius == 1 && Vector.EqualsAll(equal, all))
			{
				moves.AsSpan(x, count).Fill(ulong.MaxValue);
				return true;
			}

			// The first 32 moves and the others.
			MoveVectors.Rows expected = new(this.expectedRows, opaque ? null : this.expectedOnWhite), actual = new(this.actualRows, opaque ? null : this.actualOnWhite);
			Vector<uint> first = Vector<uint>.Zero, second = Vector<uint>.Zero;
			int bit = 0;
			for (int dy = -radius; dy < radius; dy++)
			{
				for (int dx = -radius; dx < radius; dx++, bit++)
				{
					Vector<uint> known = (dx is -1 or 0) && (dy is -1 or 0) ? equal : Vector<uint>.Zero;
					Vector<uint> explained = MoveVectors.Explain(expected, actual, row, x, dx, dy, c.Tolerance, known) & new Vector<uint>(1u << (bit & 31));
					if (bit < 32)
					{
						first |= explained;
					}
					else
					{
						second |= explained;
					}
				}
			}

			for (int i = 0; i < count; i++)
			{
				moves[x + i] = first[i] | ((ulong)second[i] << 32);
			}

			foreach (Rectangle area in c.Ignored)
			{
				Rectangle inside = Rectangle.Intersect(area, new Rectangle(x, y, count, 1));
				if (inside.Width > 0 && inside.Height > 0)
				{
					moves.AsSpan(inside.X, inside.Width).Fill(ulong.MaxValue);
				}
			}

			return true;
		}

		private ulong FindMoves(int x, int y)
		{
			Comparison c = this.comparison;
			foreach (Rectangle area in c.Ignored)
			{
				if (area.Contains(x, y))
				{
					return ulong.MaxValue;
				}
			}

			int radius = c.EdgeTolerance;
			for (int i = y - radius - 1; i <= y + radius + 1; i++)
			{
				this.Load(i);
			}

			// Every move by less than a pixel takes the pixel's own place into account.
			bool equal = this.expectedRows[y - this.firstRow]![x] == this.actualRows[y - this.firstRow]![x];
			ulong moves = 0, bit = 1;
			for (int dy = -radius; dy < radius; dy++)
			{
				for (int dx = -radius; dx < radius; dx++, bit <<= 1)
				{
					if ((equal && (dx is -1 or 0) && (dy is -1 or 0))
						|| (this.IsExplained(c.Actual, this.actualRows, c.Expected, this.expectedRows, x, y, x + dx, y + dy)
							&& this.IsExplained(c.Expected, this.expectedRows, c.Actual, this.actualRows, x, y, x - dx - 1, y - dy - 1)))
					{
						moves |= bit;
					}
				}
			}

			return moves;
		}

		/// <summary>Returns the runs of different pixels in a row, or null without any.</summary>
		private Run[]? FindRuns(ushort[] marks)
		{
			this.runs.Clear();
			int distance = this.comparison.RegionDistance;
			Run run = default;
			for (int x = 0; x < marks.Length; x++)
			{
				if ((marks[x] & ImageComparisonResult.Different) == 0)
				{
					continue;
				}

				if (run.Count > 0 && x - run.Right > distance)
				{
					this.runs.Add(run);
					run = default;
				}

				if (run.Count == 0)
				{
					run.Left = x;
				}

				run.Right = x;
				run.Count++;
				run.Max = Math.Max(run.Max, marks[x] & 0xFF);
			}

			if (run.Count > 0)
			{
				this.runs.Add(run);
			}

			return this.runs.Count == 0 ? null : this.runs.ToArray();
		}
	}
}
