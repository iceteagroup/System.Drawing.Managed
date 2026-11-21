// Copyright (c) Ice Tea Group LLC.

namespace DrawingCorpus;

/// <summary>
/// The conformance image metric (our own design, shared with the SVG conformance harness).
/// </summary>
/// <remarks>
/// <para>
/// Both images are flattened over white and over black (premultiplied, then composited), so alpha
/// differences count too. The color distance between two pixels is the largest absolute difference
/// of the R, G and B channels of either composite (0–255).
/// </para>
/// <para>
/// A pixel <em>differs</em> when its distance is above <see cref="Threshold"/> and the antialiasing
/// tolerance does not excuse it: the pixel of image A must find a pixel within the threshold in the
/// 3×3 neighbourhood of image B, <em>and</em> the pixel of image B must find one in the neighbourhood
/// of image A. Checking both directions tolerates an edge that moved by one pixel, but still catches
/// a one-pixel line that is present in only one image.
/// </para>
/// <para>
/// The score is the percentage of differing pixels (0–100). The text-free score ignores the bottom
/// <see cref="TextBandHeight"/> rows (0 for the corpus: both scores are the same).
/// </para>
/// </remarks>
internal sealed class ImageComparer
{
	/// <summary>
	/// The default per-channel distance above which two pixels are considered different.
	/// </summary>
	public const int DefaultThreshold = 32;

	/// <summary>
	/// The default height of the bottom band ignored by the text-free score.
	/// </summary>
	public const int DefaultTextBandHeight = 0;

	/// <summary>
	/// Gets the shared instance with the default settings.
	/// </summary>
	public static ImageComparer Default { get; } = new ImageComparer();

	/// <summary>
	/// Gets the per-channel distance above which two pixels are different.
	/// </summary>
	public int Threshold { get; init; } = DefaultThreshold;

	/// <summary>
	/// Gets the neighbourhood radius used by the antialiasing tolerance (1 = 3×3).
	/// </summary>
	public int Radius { get; init; } = 1;

	/// <summary>
	/// Gets the number of bottom rows that the text-free score ignores.
	/// </summary>
	public int TextBandHeight { get; init; } = DefaultTextBandHeight;

	/// <summary>
	/// Flattens a straight-alpha <c>0xAARRGGBB</c> color over white.
	/// </summary>
	/// <param name="argb">The color.</param>
	/// <returns>The opaque color as <c>0x00RRGGBB</c>.</returns>
	public static uint OverWhite(uint argb) => Over(argb, 255);

	/// <summary>
	/// Flattens a straight-alpha <c>0xAARRGGBB</c> color over black.
	/// </summary>
	/// <param name="argb">The color.</param>
	/// <returns>The opaque color as <c>0x00RRGGBB</c>.</returns>
	public static uint OverBlack(uint argb) => Over(argb, 0);

	/// <summary>
	/// Returns the largest channel difference of two packed white/black composites (see <see cref="Flatten"/>).
	/// </summary>
	/// <param name="a">The first pair.</param>
	/// <param name="b">The second pair.</param>
	/// <returns>The distance, 0–255.</returns>
	public static int Distance(ulong a, ulong b)
		=> Math.Max(Distance((uint)(a >> 32), (uint)(b >> 32)), Distance((uint)a, (uint)b));

	private static uint Over(uint argb, uint background)
	{
		uint a = argb >> 24;
		if (a == 255)
		{
			return argb & 0xFFFFFF;
		}

		uint inv = 255 - a;
		uint r = ((((argb >> 16) & 0xFF) * a) + (background * inv) + 127) / 255;
		uint g = ((((argb >> 8) & 0xFF) * a) + (background * inv) + 127) / 255;
		uint b = (((argb & 0xFF) * a) + (background * inv) + 127) / 255;
		return (r << 16) | (g << 8) | b;
	}

	/// <summary>
	/// Returns the largest channel difference of two opaque <c>0x00RRGGBB</c> colors.
	/// </summary>
	/// <param name="a">The first color.</param>
	/// <param name="b">The second color.</param>
	/// <returns>The distance, 0–255.</returns>
	public static int Distance(uint a, uint b)
	{
		int dr = Math.Abs((int)((a >> 16) & 0xFF) - (int)((b >> 16) & 0xFF));
		int dg = Math.Abs((int)((a >> 8) & 0xFF) - (int)((b >> 8) & 0xFF));
		int db = Math.Abs((int)(a & 0xFF) - (int)(b & 0xFF));
		return Math.Max(dr, Math.Max(dg, db));
	}

	/// <summary>
	/// Compares two images.
	/// </summary>
	/// <param name="expected">The reference image.</param>
	/// <param name="actual">The rendered image.</param>
	/// <param name="createHeatMap">Whether to build a heat map of the differences.</param>
	/// <returns>The result.</returns>
	/// <remarks>
	/// Images of different sizes are compared on their common area; every pixel outside it counts as differing.
	/// </remarks>
	public ImageComparison Compare(RgbaImage expected, RgbaImage actual, bool createHeatMap = false)
	{
		int width = Math.Max(expected.Width, actual.Width);
		int height = Math.Max(expected.Height, actual.Height);
		int commonWidth = Math.Min(expected.Width, actual.Width);
		int commonHeight = Math.Min(expected.Height, actual.Height);
		int bandTop = Math.Max(0, height - this.TextBandHeight);

		ulong[] a = Flatten(expected);
		ulong[] b = Flatten(actual);
		RgbaImage? heat = createHeatMap ? new RgbaImage(width, height) : null;

		long differing = 0;
		long differingTextFree = 0;
		long tolerated = 0;
		int maxDistance = 0;
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				bool inside = x < commonWidth && y < commonHeight;
				int distance = 255;
				bool differs = true;
				ulong ca = 0;
				if (inside)
				{
					ca = a[(y * expected.Width) + x];
					ulong cb = b[(y * actual.Width) + x];
					distance = Distance(ca, cb);
					if (distance <= this.Threshold)
					{
						differs = false;
					}
					else if (this.HasMatch(ca, b, actual.Width, x, y, commonWidth, commonHeight)
						&& this.HasMatch(cb, a, expected.Width, x, y, commonWidth, commonHeight))
					{
						differs = false;
						tolerated++;
					}
				}

				if (distance > maxDistance)
				{
					maxDistance = distance;
				}

				if (differs)
				{
					differing++;
					if (y < bandTop)
					{
						differingTextFree++;
					}
				}

				if (heat != null)
				{
					heat[x, y] = HeatColor(inside, (uint)(ca >> 32), distance, differs, this.Threshold);
				}
			}
		}

		long total = (long)width * height;
		long totalTextFree = (long)width * bandTop;
		return new ImageComparison
		{
			Width = width,
			Height = height,
			DifferingPixels = differing,
			ToleratedPixels = tolerated,
			MaxDistance = maxDistance,
			Score = total == 0 ? 0 : 100.0 * differing / total,
			TextFreeScore = totalTextFree == 0 ? 0 : 100.0 * differingTextFree / totalTextFree,
			HeatMap = heat,
		};
	}

	/// <summary>
	/// Flattens every pixel over white (high 32 bits) and over black (low 32 bits).
	/// </summary>
	/// <param name="image">The image.</param>
	/// <returns>The packed composites.</returns>
	private static ulong[] Flatten(RgbaImage image)
	{
		uint[] source = image.Pixels;
		var result = new ulong[source.Length];
		for (int i = 0; i < source.Length; i++)
		{
			result[i] = ((ulong)OverWhite(source[i]) << 32) | OverBlack(source[i]);
		}

		return result;
	}

	private static uint HeatColor(bool inside, uint reference, int distance, bool differs, int threshold)
	{
		if (!inside)
		{
			return 0xFFFF00FF;
		}

		if (differs)
		{
			// Red, purer for larger differences.
			int light = 80 - (80 * (distance - threshold) / Math.Max(1, 255 - threshold));
			return RgbaImage.Pack(255, 255, light, light);
		}

		if (distance > threshold)
		{
			// Excused by the antialiasing tolerance.
			return 0xFFFFC000;
		}

		// Faded grey copy of the reference, tinted yellow by small differences.
		int lum = (int)((((reference >> 16) & 0xFF) * 299 + ((reference >> 8) & 0xFF) * 587 + (reference & 0xFF) * 114) / 1000);
		int grey = 200 + (lum * 55 / 255);
		if (distance > 0)
		{
			return RgbaImage.Pack(255, 255, 240, grey / 2);
		}

		return RgbaImage.Pack(255, grey, grey, grey);
	}

	private bool HasMatch(ulong color, ulong[] other, int otherStride, int x, int y, int width, int height)
	{
		int x0 = Math.Max(0, x - this.Radius);
		int x1 = Math.Min(width - 1, x + this.Radius);
		int y0 = Math.Max(0, y - this.Radius);
		int y1 = Math.Min(height - 1, y + this.Radius);
		for (int ny = y0; ny <= y1; ny++)
		{
			int row = ny * otherStride;
			for (int nx = x0; nx <= x1; nx++)
			{
				if (Distance(color, other[row + nx]) <= this.Threshold)
				{
					return true;
				}
			}
		}

		return false;
	}
}

/// <summary>
/// The result of <see cref="ImageComparer.Compare"/>.
/// </summary>
internal sealed class ImageComparison
{
	/// <summary>
	/// Gets the compared width (the larger of both images).
	/// </summary>
	public int Width { get; init; }

	/// <summary>
	/// Gets the compared height (the larger of both images).
	/// </summary>
	public int Height { get; init; }

	/// <summary>
	/// Gets the number of differing pixels.
	/// </summary>
	public long DifferingPixels { get; init; }

	/// <summary>
	/// Gets the number of pixels above the threshold that the antialiasing tolerance excused.
	/// </summary>
	public long ToleratedPixels { get; init; }

	/// <summary>
	/// Gets the largest per-pixel distance found (0–255).
	/// </summary>
	public int MaxDistance { get; init; }

	/// <summary>
	/// Gets the percentage of differing pixels over the whole image.
	/// </summary>
	public double Score { get; init; }

	/// <summary>
	/// Gets the percentage of differing pixels above the bottom text band.
	/// </summary>
	public double TextFreeScore { get; init; }

	/// <summary>
	/// Gets the heat map, when requested: grey = equal, yellow = small or antialiasing difference, red = differing.
	/// </summary>
	public RgbaImage? HeatMap { get; init; }
}
