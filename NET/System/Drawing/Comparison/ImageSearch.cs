// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Drawing.Engine.Pixels;
using System.Numerics;

namespace System.Drawing.Comparison;

/// <summary>
/// Finds a picture in a larger one (see <see cref="ImageComparer.Find(Image, Image, ImageSearchOptions?)"/>).
/// </summary>
/// <remarks>
/// Every position is judged, none is skipped by looking at reduced images. For each channel the sums of a window and of
/// its squares give the mean and the variance, and with them the best index that the window can reach (the covariance is
/// at most the product of the standard deviations). Only where that is enough are the pixels compared, row by row, until
/// the squared differences are over what the index allows.
/// </remarks>
internal sealed class ImageSearch
{
	private const double C1 = 6.5025;

	private const double C2 = 58.5225;

	/// <summary>What single precision may cost the estimate of the best index.</summary>
	private const float Slack = 0.002f;

	private readonly byte[][] image;
	private readonly byte[][] pattern;
	private readonly byte[]? mask;
	private readonly int imageWidth;
	private readonly int width;
	private readonly int height;
	private readonly int columns;
	private readonly int positions;
	private readonly double limit;
	private readonly double[] means = new double[3];
	private readonly double[] variances = new double[3];

	/// <summary>The channels, the one with the most contrast first, and the pattern's rows, likewise.</summary>
	private readonly int[] channelOrder = { 0, 1, 2 };

	private readonly int[] rowOrder;

	/// <summary>The spans of opaque pixels: row, start and end.</summary>
	private readonly List<(int Row, int Start, int End)> spans = new();
	private readonly int count;

	private ImageSearch(PixelBuffer image, PixelBuffer pattern, double limit)
	{
		this.imageWidth = image.Width;
		this.width = pattern.Width;
		this.height = pattern.Height;
		this.columns = image.Width - pattern.Width + 1;
		this.positions = image.Height - pattern.Height + 1;
		this.limit = limit;
		this.image = Split(image, out _);
		this.pattern = Split(pattern, out this.mask);
		for (int y = 0; y < this.height; y++)
		{
			for (int x = 0; x < this.width; x++)
			{
				if (!this.IsOpaque(x, y))
				{
					continue;
				}

				int start = x;
				while (x < this.width && this.IsOpaque(x, y))
				{
					x++;
				}

				this.spans.Add((y, start, x));
				this.count += x - start;
			}
		}

		if (this.count == 0)
		{
			throw new ArgumentException("The picture to find has no opaque pixel.", nameof(pattern));
		}

		double[] contrast = new double[this.height];
		for (int c = 0; c < 3; c++)
		{
			long sum = 0, squares = 0;
			foreach ((int row, int start, int end) in this.spans)
			{
				foreach (byte v in this.pattern[c].AsSpan((row * this.width) + start, end - start))
				{
					sum += v;
					squares += v * v;
				}
			}

			this.means[c] = (double)sum / this.count;
			this.variances[c] = Math.Max(0, ((double)squares / this.count) - (this.means[c] * this.means[c]));
			foreach ((int row, int start, int end) in this.spans)
			{
				foreach (byte v in this.pattern[c].AsSpan((row * this.width) + start, end - start))
				{
					contrast[row] -= (v - this.means[c]) * (v - this.means[c]);
				}
			}
		}

		Array.Sort(new[] { -this.variances[0], -this.variances[1], -this.variances[2] }, this.channelOrder);
		this.rowOrder = new int[this.height];
		for (int y = 0; y < this.height; y++)
		{
			this.rowOrder[y] = y;
		}

		Array.Sort(contrast, this.rowOrder);
	}

	public static ImageMatch[] Find(PixelBuffer image, PixelBuffer pattern, ImageSearchOptions options)
	{
		if (pattern.Width > image.Width || pattern.Height > image.Height)
		{
			return Array.Empty<ImageMatch>();
		}

		ImageSearch search = new(image, pattern, options.MinSimilarity);

		// Tall enough for the rows that the windows of a band share, small enough for the cache.
		int bandHeight = Math.Max(1, Math.Min(search.height, 32));
		int bands = (search.positions + bandHeight - 1) / bandHeight;
		List<Candidate>[] found = new List<Candidate>[bands];
		ParallelRows.For(
			0,
			bands,
			(long)search.columns * bandHeight * 16,
			() => new Worker(search, bandHeight),
			(band, worker) => found[band] = worker.Search(band * bandHeight, Math.Min(search.positions, (band + 1) * bandHeight)));
		return search.Choose(found, options.MaxMatches);
	}

	/// <summary>Splits an image into its red, green and blue bytes, on white, and says which pixels are opaque (null: all).</summary>
	private static byte[][] Split(PixelBuffer buffer, out byte[]? opaque)
	{
		int width = buffer.Width;
		int size = checked(width * buffer.Height);
		byte[] r = new byte[size], g = new byte[size], b = new byte[size], a = new byte[size];
		bool[] rowOpaque = new bool[buffer.Height];
		ParallelRows.For(0, buffer.Height, width * 4L, () => new uint[width], (y, row) =>
		{
			PixelConverter.ToPArgb(buffer.Layout, buffer.Row(y), 0, buffer.PaletteSpan, row);
			uint all = 0xFF000000;
			for (int x = 0, i = y * width; x < row.Length; x++, i++)
			{
				uint c = row[x];
				all &= c;
				uint white = 255 - (c >> 24);
				r[i] = (byte)(((c >> 16) & 0xFF) + white);
				g[i] = (byte)(((c >> 8) & 0xFF) + white);
				b[i] = (byte)((c & 0xFF) + white);
				a[i] = white == 0 ? (byte)0xFF : (byte)0;
			}

			rowOpaque[y] = all == 0xFF000000;
		});
		opaque = Array.IndexOf(rowOpaque, false) < 0 ? null : a;
		return new[] { r, g, b };
	}

	private bool IsOpaque(int x, int y) => this.mask == null || this.mask[(y * this.width) + x] != 0;

	/// <summary>Takes the best candidates that do not overlap a better one.</summary>
	private ImageMatch[] Choose(List<Candidate>[] found, int maxMatches)
	{
		List<Candidate> all = new();
		foreach (List<Candidate> band in found)
		{
			all.AddRange(band);
		}

		all.Sort(static (p, q) =>
		{
			int order = q.Similarity.CompareTo(p.Similarity);
			order = order != 0 ? order : p.Y.CompareTo(q.Y);
			return order != 0 ? order : p.X.CompareTo(q.X);
		});

		// A cell as large as the picture holds the corner of at most one match, so only the cells around it matter.
		Dictionary<(int X, int Y), Candidate> cells = new();
		List<ImageMatch> matches = new();
		foreach (Candidate c in all)
		{
			if (matches.Count >= maxMatches)
			{
				break;
			}

			int cellX = c.X / this.width, cellY = c.Y / this.height;
			bool overlaps = false;
			for (int i = 0; i < 9 && !overlaps; i++)
			{
				overlaps = cells.TryGetValue((cellX + (i % 3) - 1, cellY + (i / 3) - 1), out Candidate other)
					&& Math.Abs(other.X - c.X) < this.width && Math.Abs(other.Y - c.Y) < this.height;
			}

			if (!overlaps)
			{
				cells.Add((cellX, cellY), c);
				matches.Add(new ImageMatch(new Rectangle(c.X, c.Y, this.width, this.height), c.Similarity));
			}
		}

		return matches.ToArray();
	}

	private readonly struct Candidate
	{
		public Candidate(int x, int y, double similarity)
		{
			this.X = x;
			this.Y = y;
			this.Similarity = similarity;
		}

		public int X { get; }

		public int Y { get; }

		public double Similarity { get; }
	}

	/// <summary>The buffers of one thread.</summary>
	private sealed class Worker
	{
		private readonly ImageSearch search;

		/// <summary>For each row of the band and each channel the sums of the windows, then those of the squares.</summary>
		private readonly float[][] sums;
		private readonly uint[] prefix;
		private readonly uint[] squarePrefix;

		/// <summary>The best index that each window can reach.</summary>
		private readonly float[] best;

		public Worker(ImageSearch search, int bandHeight)
		{
			this.search = search;
			this.sums = new float[bandHeight * 6][];
			for (int i = 0; i < this.sums.Length; i++)
			{
				this.sums[i] = new float[search.columns];
			}

			this.prefix = new uint[search.imageWidth + 1];
			this.squarePrefix = new uint[search.imageWidth + 1];
			this.best = new float[search.columns];
		}

		public List<Candidate> Search(int from, int to)
		{
			ImageSearch s = this.search;
			List<Candidate> found = new();
			this.Sum(from, to);
			for (int y = from; y < to; y++)
			{
				this.best.AsSpan().Fill(1);
				for (int c = 0; c < 3; c++)
				{
					this.Bound(c, this.sums[((y - from) * 6) + c], this.sums[((y - from) * 6) + 3 + c]);
				}

				float limit = (float)s.limit - Slack;
				for (int x = 0; x < this.best.Length; x++)
				{
					if (this.best[x] >= limit)
					{
						double similarity = this.Measure(x, y, (y - from) * 6);
						if (similarity >= s.limit)
						{
							found.Add(new Candidate(x, y, similarity));
						}
					}
				}
			}

			return found;
		}

		/// <summary>Adds the sums of a span of a row, as differences of prefix sums (which may wrap around), to the windows.</summary>
		private static void Add(uint[] prefix, int start, int end, float[] target)
		{
			int x = 0;
			if (SimdMath.UseVector)
			{
				for (; x <= target.Length - Vector<float>.Count; x += Vector<float>.Count)
				{
					Vector<uint> sum = new Vector<uint>(prefix, x + end) - new Vector<uint>(prefix, x + start);
					(new Vector<float>(target, x) + Vector.ConvertToSingle(sum)).CopyTo(target, x);
				}
			}

			for (; x < target.Length; x++)
			{
				target[x] += prefix[x + end] - prefix[x + start];
			}
		}

		/// <summary>Computes the sums of the windows of the rows <paramref name="from"/> to <paramref name="to"/>.</summary>
		private void Sum(int from, int to)
		{
			ImageSearch s = this.search;
			foreach (float[] row in this.sums)
			{
				Array.Clear(row, 0, row.Length);
			}

			for (int c = 0; c < 3; c++)
			{
				if (s.mask != null)
				{
					for (int y = from; y < to + s.height - 1; y++)
					{
						this.LoadPrefixes(c, y);
						foreach ((int row, int start, int end) in s.spans)
						{
							int target = y - row - from;
							if (target >= 0 && target < to - from)
							{
								Add(this.prefix, start, end, this.sums[(target * 6) + c]);
								Add(this.squarePrefix, start, end, this.sums[(target * 6) + 3 + c]);
							}
						}
					}

					continue;
				}

				// The windows of a band share the rows from its last one to the end of its first window; the first windows
				// have rows above them, the last ones rows below.
				int last = to - 1, sharedEnd = from + s.height;
				float[] shared = this.sums[((last - from) * 6) + c], sharedSquares = this.sums[((last - from) * 6) + 3 + c];
				for (int y = last; y < sharedEnd; y++)
				{
					this.LoadPrefixes(c, y);
					Add(this.prefix, 0, s.width, shared);
					Add(this.squarePrefix, 0, s.width, sharedSquares);
				}

				for (int y = from; y < last; y++)
				{
					Array.Copy(shared, this.sums[((y - from) * 6) + c], shared.Length);
					Array.Copy(sharedSquares, this.sums[((y - from) * 6) + 3 + c], shared.Length);
				}

				for (int y = from; y < last; y++)
				{
					this.LoadPrefixes(c, y);
					for (int target = from; target <= y; target++)
					{
						Add(this.prefix, 0, s.width, this.sums[((target - from) * 6) + c]);
						Add(this.squarePrefix, 0, s.width, this.sums[((target - from) * 6) + 3 + c]);
					}
				}

				for (int y = sharedEnd; y < last + s.height; y++)
				{
					this.LoadPrefixes(c, y);
					for (int target = y - s.height + 1; target <= last; target++)
					{
						Add(this.prefix, 0, s.width, this.sums[((target - from) * 6) + c]);
						Add(this.squarePrefix, 0, s.width, this.sums[((target - from) * 6) + 3 + c]);
					}
				}
			}
		}

		private void LoadPrefixes(int channel, int y)
		{
			uint sum = 0, squares = 0;
			uint[] prefix = this.prefix, squarePrefix = this.squarePrefix;
			ReadOnlySpan<byte> row = this.search.image[channel].AsSpan(y * this.search.imageWidth, this.search.imageWidth);
			for (int x = 0; x < row.Length; x++)
			{
				uint v = row[x];
				sum += v;
				squares += v * v;
				prefix[x + 1] = sum;
				squarePrefix[x + 1] = squares;
			}
		}

		/// <summary>Lowers the best index of each window to what a channel allows.</summary>
		private void Bound(int channel, float[] sums, float[] squares)
		{
			ImageSearch s = this.search;
			float[] best = this.best;
			float mean = (float)s.means[channel], variance = (float)s.variances[channel], scale = 1f / s.count;
			float deviation2 = 2 * (float)Math.Sqrt(s.variances[channel]);
			int x = 0;
			if (SimdMath.UseVector)
			{
				Vector<float> c1 = new((float)C1), c2 = new((float)C2), mean2 = new(2 * mean), luma = new((mean * mean) + (float)C1), contrast = new(variance + (float)C2);
				Vector<float> factor = new(scale), twice = new(deviation2);
				for (; x <= best.Length - Vector<float>.Count; x += Vector<float>.Count)
				{
					Vector<float> m = new Vector<float>(sums, x) * factor, square = m * m;
					Vector<float> v = Vector.Max(Vector<float>.Zero, (new Vector<float>(squares, x) * factor) - square);
					Vector<float> bound = ((mean2 * m) + c1) * ((twice * Vector.SquareRoot(v)) + c2) / ((luma + square) * (contrast + v));
					Vector.Min(new Vector<float>(best, x), bound).CopyTo(best, x);
				}
			}

			for (; x < best.Length; x++)
			{
				float m = sums[x] * scale;
				float v = Math.Max(0, (squares[x] * scale) - (m * m));
				float bound = ((2 * mean * m) + (float)C1) * ((deviation2 * (float)Math.Sqrt(v)) + (float)C2) / (((mean * mean) + (float)C1 + (m * m)) * (variance + (float)C2 + v));
				best[x] = Math.Min(best[x], bound);
			}
		}

		/// <summary>Returns the index of a window: that of its worst channel, or 0 when it is under the limit.</summary>
		private double Measure(int x, int y, int sums)
		{
			ImageSearch s = this.search;
			double similarity = 1;
			foreach (int c in s.channelOrder)
			{
				double mean = this.sums[sums + c][x] / (double)s.count, own = s.means[c], variance = s.variances[c];
				double other = Math.Max(0, (this.sums[sums + 3 + c][x] / (double)s.count) - (mean * mean));
				double luminance = ((2 * own * mean) + C1) / ((own * own) + (mean * mean) + C1);
				double contrast = variance + other + C2, offset = (own - mean) * (own - mean);

				// index = luminance * (2 cov + C2) / contrast, and the mean squared difference is
				// variance + other + offset - 2 cov: how large may it be?
				double allowed = contrast + offset - ((s.limit - Slack) * contrast / luminance);
				if (allowed < 0)
				{
					return 0;
				}

				long difference = this.Difference(c, x, y, (long)(allowed * s.count) + 1);
				if (difference < 0)
				{
					return 0;
				}

				if (difference > 0)
				{
					similarity = Math.Min(similarity, luminance * (contrast + offset - ((double)difference / s.count)) / contrast);
				}
			}

			return similarity;
		}

		/// <summary>Returns the sum of the squared differences of a window, or -1 as soon as it is over <paramref name="allowed"/>.</summary>
		private long Difference(int channel, int left, int top, long allowed)
		{
			ImageSearch s = this.search;
			byte[] image = s.image[channel], pattern = s.pattern[channel];
			byte[]? mask = s.mask;
			long total = 0;
			foreach (int row in s.rowOrder)
			{
				int p = row * s.width, q = ((top + row) * s.imageWidth) + left, x = 0;
				if (SimdMath.UseVector)
				{
					Vector<uint> sum = Vector<uint>.Zero;
					for (; x <= s.width - Vector<byte>.Count; x += Vector<byte>.Count)
					{
						Vector<byte> a = new(pattern, p + x), b = new(image, q + x);
						Vector<byte> d = Vector.Max(a, b) - Vector.Min(a, b);
						if (mask != null)
						{
							d &= new Vector<byte>(mask, p + x);
						}

						// 255 x 255 still fits 16 bits without a sign.
						Vector.Widen(d, out Vector<ushort> low, out Vector<ushort> high);
						Vector.Widen(low * low, out Vector<uint> s0, out Vector<uint> s1);
						Vector.Widen(high * high, out Vector<uint> s2, out Vector<uint> s3);
						sum += s0 + s1 + s2 + s3;
					}

					for (int i = 0; i < Vector<uint>.Count; i++)
					{
						total += sum[i];
					}
				}

				for (; x < s.width; x++)
				{
					if (mask == null || mask[p + x] != 0)
					{
						int d = pattern[p + x] - image[q + x];
						total += d * d;
					}
				}

				if (total > allowed)
				{
					return -1;
				}
			}

			return total;
		}
	}
}
