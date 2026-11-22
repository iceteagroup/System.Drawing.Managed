// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Pixels;

/// <summary>The GDI+ <c>PaletteFlags</c> values (same numeric values).</summary>
[Flags]
internal enum PaletteFlagsKind
{
	/// <summary>No flag.</summary>
	None = 0,

	/// <summary>The palette has alpha values other than 255.</summary>
	HasAlpha = 0x0001,

	/// <summary>The palette holds only grey levels.</summary>
	GrayScale = 0x0002,

	/// <summary>The palette is the Windows halftone palette.</summary>
	Halftone = 0x0004,
}

/// <summary>The palettes GDI+ gives new indexed bitmaps, and palette helpers.</summary>
internal static class Palettes
{
	/// <summary>
	/// The 16 Windows system colours in the order GDI+ puts them at the start of its 4bpp and 8bpp palettes: black,
	/// the eight half-intensity colours (with 0x80 grey), silver, and the full-intensity colours ending with white.
	/// </summary>
	/// <remarks>GDI+ parity: unverified (exact order of the 16 system colours in the default 4bpp/8bpp palettes).</remarks>
	private static readonly uint[] SystemColors =
	{
		0xFF000000, 0xFF800000, 0xFF008000, 0xFF808000, 0xFF000080, 0xFF800080, 0xFF008080, 0xFF808080,
		0xFFC0C0C0, 0xFFFF0000, 0xFF00FF00, 0xFFFFFF00, 0xFF0000FF, 0xFFFF00FF, 0xFF00FFFF, 0xFFFFFFFF,
	};

	/// <summary>Gets the 16 Windows system colours, in the order of the GDI+ palettes.</summary>
	public static ReadOnlySpan<uint> System16 => SystemColors;

	/// <summary>Creates the palette GDI+ gives a new bitmap of an indexed <paramref name="layout"/>.</summary>
	/// <param name="layout">1bpp, 4bpp or 8bpp indexed.</param>
	/// <param name="flags">Receives the GDI+ <c>ColorPalette.Flags</c> value.</param>
	/// <returns>2, 16 or 256 entries (0xAARRGGBB).</returns>
	/// <remarks>
	/// 1bpp: black and white. 4bpp: the 16 system colours. 8bpp: the halftone palette: the 16 system colours, 24
	/// unused entries (0), then the 216-colour cube (levels 0, 0x33, ..., 0xFF; blue varies fastest).
	/// GDI+ parity: unverified (flags of each default palette, value of the 24 unused 8bpp entries, order of the cube).
	/// </remarks>
	public static uint[] CreateDefault(PixelLayout layout, out PaletteFlagsKind flags)
	{
		switch (layout)
		{
			case PixelLayout.Format1bppIndexed:
				flags = PaletteFlagsKind.GrayScale;
				return new uint[] { 0xFF000000, 0xFFFFFFFF };

			case PixelLayout.Format4bppIndexed:
				flags = PaletteFlagsKind.None;
				return (uint[])SystemColors.Clone();

			case PixelLayout.Format8bppIndexed:
			{
				flags = PaletteFlagsKind.Halftone;
				uint[] p = new uint[256];
				SystemColors.CopyTo(p, 0);
				int i = 40;
				for (uint r = 0; r < 6; r++)
				{
					for (uint g = 0; g < 6; g++)
					{
						for (uint b = 0; b < 6; b++)
						{
							p[i++] = 0xFF000000u | ((r * 0x33) << 16) | ((g * 0x33) << 8) | (b * 0x33);
						}
					}
				}

				return p;
			}

			default:
				throw new ArgumentOutOfRangeException(nameof(layout));
		}
	}

	/// <summary>Creates the default palette for <paramref name="layout"/> without its flags.</summary>
	public static uint[] CreateDefault(PixelLayout layout) => CreateDefault(layout, out _);

	/// <summary>Computes the GDI+ flags that describe <paramref name="palette"/> (HasAlpha and GrayScale).</summary>
	public static PaletteFlagsKind DescribeFlags(ReadOnlySpan<uint> palette)
	{
		bool alpha = false;
		bool gray = true;
		foreach (uint c in palette)
		{
			alpha |= (c >> 24) != 255;
			uint r = (c >> 16) & 0xFF;
			gray &= r == ((c >> 8) & 0xFF) && r == (c & 0xFF);
		}

		return (alpha ? PaletteFlagsKind.HasAlpha : 0) | (gray ? PaletteFlagsKind.GrayScale : 0);
	}
}

/// <summary>
/// Maps colours to the nearest entry of a palette (squared Euclidean distance over A, R, G, B; ties go to the lowest
/// index), with a direct-mapped cache so repeated colours cost one lookup.
/// </summary>
/// <remarks>
/// GDI+ parity: unverified (GDI+ conversion to indexed formats may dither or weight channels; plain nearest colour
/// without dithering assumed).
/// Not thread-safe (the cache is mutable); create one per conversion.
/// </remarks>
internal sealed class PaletteMapper
{
	private const int CacheBits = 12;
	private const int CellBits = 4;
	private const int CellCount = 1 << CellBits;
	private const int CellSize = 256 / CellCount;

	private readonly uint[] palette;
	private readonly uint[] cacheKeys = new uint[1 << CacheBits];
	private readonly short[] cacheValues = new short[1 << CacheBits];

	// Distinct entries grouped by alpha; each group sorted by green for a pruned exact search.
	private readonly int[] groupAlpha;
	private readonly int[][] groupGreens;
	private readonly int[][] groupIndices;

	// Opaque queries: per 16 × 16 × 16 colour cell, the entries that can be nearest to some colour of the cell.
	private readonly int[]?[] cells = new int[]?[CellCount * CellCount * CellCount];
	private readonly int[] distinct;

	/// <summary>
	/// Initializes a new instance of the <see cref="PaletteMapper"/> class for <paramref name="palette"/> (at most 256
	/// entries are used).
	/// </summary>
	public PaletteMapper(ReadOnlySpan<uint> palette)
	{
		if (palette.Length == 0)
		{
			throw new ArgumentException("The palette is empty.", nameof(palette));
		}

		this.palette = palette.Slice(0, Math.Min(palette.Length, 256)).ToArray();
		this.cacheValues.AsSpan().Fill(-1);

		// Duplicates keep their lowest index (it wins every tie anyway).
		Dictionary<uint, int> first = new Dictionary<uint, int>();
		for (int i = 0; i < this.palette.Length; i++)
		{
			first.TryAdd(this.palette[i], i);
		}

		this.distinct = first.Values.OrderBy(i => i).ToArray();
		IGrouping<int, int>[] groups = first.Values.GroupBy(i => (int)(this.palette[i] >> 24)).ToArray();
		this.groupAlpha = new int[groups.Length];
		this.groupGreens = new int[groups.Length][];
		this.groupIndices = new int[groups.Length][];
		for (int k = 0; k < groups.Length; k++)
		{
			int[] idx = groups[k].ToArray();
			int[] greens = idx.Select(i => (int)((this.palette[i] >> 8) & 0xFF)).ToArray();
			Array.Sort(greens, idx);
			this.groupAlpha[k] = groups[k].Key;
			this.groupGreens[k] = greens;
			this.groupIndices[k] = idx;
		}
	}

	/// <summary>Gets the palette entries this mapper chooses from.</summary>
	public ReadOnlySpan<uint> Palette => this.palette;

	/// <summary>Returns the index of the palette entry nearest to <paramref name="argb"/>.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public int Map(uint argb)
	{
		uint h = (argb * 0x9E3779B1u) >> (32 - CacheBits);
		short v = this.cacheValues[h];
		if (v >= 0 && this.cacheKeys[h] == argb)
		{
			return v;
		}

		int index = (argb >> 24) == 255 ? this.SearchOpaque(argb) : this.Search(argb);
		this.cacheKeys[h] = argb;
		this.cacheValues[h] = (short)index;
		return index;
	}

	private int SearchOpaque(uint c)
	{
		int r = (int)((c >> 16) & 0xFF);
		int g = (int)((c >> 8) & 0xFF);
		int b = (int)(c & 0xFF);
		int cell = ((r >> (8 - CellBits)) << (2 * CellBits)) | ((g >> (8 - CellBits)) << CellBits) | (b >> (8 - CellBits));
		int[] candidates = this.cells[cell] ??= this.BuildCell(r & ~(CellSize - 1), g & ~(CellSize - 1), b & ~(CellSize - 1));
		uint[] p = this.palette;
		int best = 0;
		int bestDistance = int.MaxValue;
		foreach (int i in candidates)
		{
			uint e = p[i];
			int da = (int)(e >> 24) - 255;
			int dr = (int)((e >> 16) & 0xFF) - r;
			int dg = (int)((e >> 8) & 0xFF) - g;
			int db = (int)(e & 0xFF) - b;
			int d = (da * da) + (dr * dr) + (dg * dg) + (db * db);
			if (d < bestDistance)
			{
				// Candidates are in index order, so the first of equal distances is the lowest index.
				bestDistance = d;
				best = i;
			}
		}

		return best;
	}

	/// <summary>Collects the entries whose smallest distance to the cell does not exceed the best largest distance.</summary>
	private int[] BuildCell(int r0, int g0, int b0)
	{
		int[] min = new int[this.distinct.Length];
		int bound = int.MaxValue;
		for (int k = 0; k < this.distinct.Length; k++)
		{
			uint e = this.palette[this.distinct[k]];
			int da = (int)(e >> 24) - 255;
			int lo = da * da;
			int hi = da * da;
			Accumulate((int)((e >> 16) & 0xFF), r0, ref lo, ref hi);
			Accumulate((int)((e >> 8) & 0xFF), g0, ref lo, ref hi);
			Accumulate((int)(e & 0xFF), b0, ref lo, ref hi);
			min[k] = lo;
			bound = Math.Min(bound, hi);
		}

		List<int> result = new List<int>();
		for (int k = 0; k < this.distinct.Length; k++)
		{
			if (min[k] <= bound)
			{
				result.Add(this.distinct[k]);
			}
		}

		return result.ToArray();

		static void Accumulate(int v, int c0, ref int lo, ref int hi)
		{
			int c1 = c0 + CellSize - 1;
			int near = v < c0 ? c0 - v : v > c1 ? v - c1 : 0;
			int far = Math.Max(Math.Abs(v - c0), Math.Abs(v - c1));
			lo += near * near;
			hi += far * far;
		}
	}

	private int Search(uint c)
	{
		int a = (int)(c >> 24);
		int r = (int)((c >> 16) & 0xFF);
		int g = (int)((c >> 8) & 0xFF);
		int b = (int)(c & 0xFF);
		int best = int.MaxValue;
		int bestDistance = int.MaxValue;
		uint[] p = this.palette;

		for (int k = 0; k < this.groupAlpha.Length; k++)
		{
			int da = this.groupAlpha[k] - a;
			int alphaDistance = da * da;
			if (alphaDistance > bestDistance)
			{
				continue;
			}

			// Walk outwards from the closest green; stop in a direction once alpha + green distance alone is worse.
			int[] greens = this.groupGreens[k];
			int[] order = this.groupIndices[k];
			int hi = Array.BinarySearch(greens, g);
			if (hi < 0)
			{
				hi = ~hi;
			}

			int lo = hi - 1;
			while (lo >= 0 || hi < order.Length)
			{
				if (hi < order.Length)
				{
					int dg = greens[hi] - g;
					if ((dg * dg) + alphaDistance > bestDistance)
					{
						hi = order.Length;
					}
					else
					{
						Consider(order[hi], alphaDistance);
						hi++;
					}
				}

				if (lo >= 0)
				{
					int dg = g - greens[lo];
					if ((dg * dg) + alphaDistance > bestDistance)
					{
						lo = -1;
					}
					else
					{
						Consider(order[lo], alphaDistance);
						lo--;
					}
				}
			}
		}

		return best;

		void Consider(int i, int alphaDistance)
		{
			uint e = p[i];
			int dr = (int)((e >> 16) & 0xFF) - r;
			int dg = (int)((e >> 8) & 0xFF) - g;
			int db = (int)(e & 0xFF) - b;
			int d = alphaDistance + (dr * dr) + (dg * dg) + (db * db);
			if (d < bestDistance || (d == bestDistance && i < best))
			{
				bestDistance = d;
				best = i;
			}
		}
	}
}
