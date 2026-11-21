// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Gif;

/// <summary>
/// The GDI+ 256-colour halftone palette (the default palette of a GDI+ 8bpp indexed bitmap) and a fast nearest-colour
/// mapping onto it: the colours of a GIF image without a colour table (the GIF encoder writes true-colour images
/// with <see cref="GifColorCubePalette"/>).
/// </summary>
/// <remarks>
/// Layout: entries 0-15 are the 16 Windows system colours, entries 16-39 are unused (opaque black) and entries
/// 40-255 are the 6 × 6 × 6 colour cube with the levels 0x00, 0x33, 0x66, 0x99, 0xCC, 0xFF.
/// GDI+ parity: unverified (the order of the system colours, the value of entries 16-39 and the cube order, assumed
/// here as 40 + 36 r + 6 g + b with blue varying fastest; compare with <c>new Bitmap(1, 1, Format8bppIndexed).Palette</c>).
/// Stream P owns palettes in general; this private copy keeps the GIF stream independent and should be deduplicated.
/// </remarks>
internal static class GifHalftonePalette
{
	/// <summary>The index of the first colour-cube entry.</summary>
	public const int CubeStart = 40;

	/// <summary>The index of the first unused entry (16-39), which no colour maps to.</summary>
	public const int UnusedStart = 16;

	private static readonly uint[] SystemColors =
	{
		0xFF000000, 0xFF800000, 0xFF008000, 0xFF808000, 0xFF000080, 0xFF800080, 0xFF008080, 0xFF808080,
		0xFFC0C0C0, 0xFFFF0000, 0xFF00FF00, 0xFFFFFF00, 0xFF0000FF, 0xFFFF00FF, 0xFF00FFFF, 0xFFFFFFFF,
	};

	private static readonly uint[] Entries = Create();

	/// <summary>Gets the 256 entries (shared; do not modify).</summary>
	internal static ReadOnlySpan<uint> Colors => Entries;

	/// <summary>Returns a copy of the 256 palette entries (ARGB).</summary>
	public static uint[] CreatePalette() => (uint[])Entries.Clone();

	/// <summary>Returns the index of the palette entry nearest to a colour (Euclidean RGB distance; ties to the lower index).</summary>
	/// <remarks>
	/// The nearest cube entry is found per channel by rounding (the distance is separable), then the 16 system colours
	/// are compared, which have the lower indices and so win ties.
	/// GDI+ parity: unverified (GDI+ may use a different metric or an ordered dither when it converts to halftone).
	/// </remarks>
	public static int Nearest(int r, int g, int b)
	{
		int lr = (r + 25) / 51;
		int lg = (g + 25) / 51;
		int lb = (b + 25) / 51;
		int dr = r - (lr * 51);
		int dg = g - (lg * 51);
		int db = b - (lb * 51);
		int bestDistance = (dr * dr) + (dg * dg) + (db * db);
		int best = CubeStart + (lr * 36) + (lg * 6) + lb;
		if (bestDistance == 0)
		{
			// An exact cube colour; a system colour can only tie, and the system colours that equal cube colours
			// (black, red, lime, yellow, blue, fuchsia, aqua, white) have the lower index.
			for (int i = 0; i < SystemColors.Length; i++)
			{
				if (SystemColors[i] == (0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b))
				{
					return i;
				}
			}

			return best;
		}

		for (int i = 0; i < SystemColors.Length; i++)
		{
			uint c = SystemColors[i];
			int er = r - (int)((c >> 16) & 0xFF);
			int eg = g - (int)((c >> 8) & 0xFF);
			int eb = b - (int)(c & 0xFF);
			int d = (er * er) + (eg * eg) + (eb * eb);
			if (d <= bestDistance && (d < bestDistance || i < best))
			{
				bestDistance = d;
				best = i;
			}
		}

		return best;
	}

	private static uint[] Create()
	{
		uint[] entries = new uint[256];
		SystemColors.CopyTo(entries, 0);
		for (int i = 16; i < CubeStart; i++)
		{
			entries[i] = 0xFF000000;
		}

		int index = CubeStart;
		for (int r = 0; r < 6; r++)
		{
			for (int g = 0; g < 6; g++)
			{
				for (int b = 0; b < 6; b++)
				{
					entries[index++] = 0xFF000000u | ((uint)(r * 51) << 16) | ((uint)(g * 51) << 8) | (uint)(b * 51);
				}
			}
		}

		return entries;
	}
}
