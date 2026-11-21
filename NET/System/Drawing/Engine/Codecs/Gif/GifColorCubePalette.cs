// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Gif;

/// <summary>
/// The 256-entry palette GDI+ writes for a true-colour image saved as GIF: a colour cube of 6 red × 7 green × 6 blue
/// levels (252 entries), then the transparent entry 252 and three unused entries.
/// </summary>
/// <remarks>
/// <para>Derived from the GDI+ golden <c>codecs/gif-encode-argb-transparent</c> (a 32bpp ARGB bitmap saved as GIF and
/// loaded again): the palette starts FF000000, FF000033, FF000066, FF000099, FF0000CC, FF0000FF, FF002B00, FF002B33,
/// so blue varies fastest over 6 levels (0x00, 0x33, ..., 0xFF: k × 255 / 5), then green with the step 0x2B; the
/// transparent entry (alpha 0, IndexTransparent 0xFC) is entry 252, which leaves room for exactly 6 × 7 × 6 colours
/// before it: 7 green levels (k × 255 / 6 rounded half up: 0x00, 0x2B, 0x55, 0x80, 0xAA, 0xD5, 0xFF) and red, the
/// slowest, 6 levels like blue. The decoded pixels confirm the levels: red 0xCC, green 0x2B and blue 0x33 appear.</para>
/// <para>GDI+ parity: unverified (the green levels after 0x2B, the order of red, the colour of the transparent entry
/// and of entries 253-255, here transparent black and opaque black; how GDI+ maps colours to entries: the golden
/// shows an ordered dither that this nearest-colour mapping does not reproduce, so some pixels differ by one level).</para>
/// </remarks>
internal static class GifColorCubePalette
{
	/// <summary>The index of the transparent entry.</summary>
	public const int TransparentIndex = RedLevels * GreenLevels * BlueLevels;

	/// <summary>The number of red levels.</summary>
	private const int RedLevels = 6;

	/// <summary>The number of green levels.</summary>
	private const int GreenLevels = 7;

	/// <summary>The number of blue levels.</summary>
	private const int BlueLevels = 6;

	private static readonly uint[] Entries = Create();

	/// <summary>Returns a copy of the 256 palette entries (ARGB).</summary>
	/// <returns>The entries.</returns>
	public static uint[] CreatePalette() => (uint[])Entries.Clone();

	/// <summary>Returns the index of the cube entry nearest to a colour (per channel, which is the nearest in RGB distance).</summary>
	/// <param name="r">The red component.</param>
	/// <param name="g">The green component.</param>
	/// <param name="b">The blue component.</param>
	/// <returns>The index, 0 to 251.</returns>
	public static int Nearest(int r, int g, int b)
		=> (NearestLevel(r, RedLevels) * GreenLevels * BlueLevels) + (NearestLevel(g, GreenLevels) * BlueLevels) + NearestLevel(b, BlueLevels);

	/// <summary>Returns the value of level <paramref name="k"/> of <paramref name="levels"/> levels from 0 to 255.</summary>
	/// <param name="k">The level.</param>
	/// <param name="levels">The number of levels.</param>
	/// <returns>The value, k × 255 / (levels - 1) rounded half up.</returns>
	private static int Level(int k, int levels) => ((k * 255 * 2) + (levels - 1)) / ((levels - 1) * 2);

	private static int NearestLevel(int value, int levels)
	{
		int k = value * (levels - 1) / 255;
		if (k < levels - 1 && Level(k + 1, levels) - value < value - Level(k, levels))
		{
			k++;
		}

		return k;
	}

	private static uint[] Create()
	{
		uint[] entries = new uint[256];
		int index = 0;
		for (int r = 0; r < RedLevels; r++)
		{
			for (int g = 0; g < GreenLevels; g++)
			{
				for (int b = 0; b < BlueLevels; b++)
				{
					entries[index++] = 0xFF000000u | ((uint)Level(r, RedLevels) << 16) | ((uint)Level(g, GreenLevels) << 8) | (uint)Level(b, BlueLevels);
				}
			}
		}

		entries[TransparentIndex] = 0x00000000;
		for (int i = TransparentIndex + 1; i < entries.Length; i++)
		{
			entries[i] = 0xFF000000;
		}

		return entries;
	}
}
