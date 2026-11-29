// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>One layer of a color glyph: an outline glyph filled with a color.</summary>
/// <param name="Glyph">The glyph whose outline the layer fills.</param>
/// <param name="Color">The straight ARGB color (0xAARRGGBB); not used for a foreground layer.</param>
/// <param name="IsForeground">True when the layer takes the text color (palette index 0xFFFF).</param>
internal readonly record struct ColorLayer(int Glyph, uint Color, bool IsForeground);

/// <summary>
/// The layered color glyphs of a face: the <c>COLR</c> table (version 0 records: base glyphs and their layers) with
/// the first palette of the <c>CPAL</c> table.
/// </summary>
/// <remarks>
/// <para>Written from the OpenType specification (COLR, CPAL). A base glyph is drawn as its layers in order, each
/// layer glyph's outline filled with its palette entry; palette index 0xFFFF is the text color. The version 0 records
/// of a version 1 table are read; the version 1 paint graphs (gradients, transforms, compositing) are not, so a glyph
/// that only has a paint graph keeps its own outline.</para>
/// <para>Layers whose color is fully transparent, whose palette index is out of range, or whose glyph is not in the
/// font are left out. Malformed tables give no layers (null), never an exception.</para>
/// </remarks>
internal sealed class ColorLayerTable
{
	private const int ForegroundIndex = 0xFFFF;

	private readonly int[] baseGlyphs;
	private readonly int[] firstLayers;
	private readonly int[] layerCounts;
	private readonly ColorLayer[] layers;

	private ColorLayerTable(int[] baseGlyphs, int[] firstLayers, int[] layerCounts, ColorLayer[] layers)
	{
		this.baseGlyphs = baseGlyphs;
		this.firstLayers = firstLayers;
		this.layerCounts = layerCounts;
		this.layers = layers;
	}

	/// <summary>Gets the number of base glyphs with layers.</summary>
	public int Count => this.baseGlyphs.Length;

	/// <summary>Reads the layered glyphs of a face, or returns null when it has none (or the tables are malformed).</summary>
	/// <param name="colr">The <c>COLR</c> table.</param>
	/// <param name="cpal">The <c>CPAL</c> table (empty when the face has none: only foreground layers are kept).</param>
	/// <param name="glyphCount">The number of glyphs of the face.</param>
	/// <returns>The layered glyphs, or null.</returns>
	public static ColorLayerTable? Create(ReadOnlySpan<byte> colr, ReadOnlySpan<byte> cpal, int glyphCount)
		=> CreateWithPalette(colr, ReadPalette(cpal), glyphCount);

	/// <summary>Reads the layered glyphs of a face with the colors of <paramref name="palette"/>, or returns null.</summary>
	/// <param name="colr">The <c>COLR</c> table.</param>
	/// <param name="palette">The palette (straight ARGB): a CPAL palette, with overrides.</param>
	/// <param name="glyphCount">The number of glyphs of the face.</param>
	/// <returns>The layered glyphs, or null.</returns>
	public static ColorLayerTable? CreateWithPalette(ReadOnlySpan<byte> colr, uint[] palette, int glyphCount)
	{
		try
		{
			return Parse(colr, palette, glyphCount);
		}
		catch (Exception ex) when (ex is InvalidDataException or IndexOutOfRangeException or ArgumentOutOfRangeException or OverflowException)
		{
			return null;
		}
	}

	/// <summary>Returns whether <paramref name="glyph"/> is a base glyph with at least one layer.</summary>
	/// <param name="glyph">The glyph.</param>
	/// <returns>True when it is.</returns>
	public bool Contains(int glyph) => Array.BinarySearch(this.baseGlyphs, glyph) >= 0;

	/// <summary>Returns the layers of <paramref name="glyph"/>, bottom first.</summary>
	/// <param name="glyph">The glyph.</param>
	/// <param name="result">The layers, or empty.</param>
	/// <returns>True when the glyph has layers.</returns>
	public bool TryGetLayers(int glyph, out ReadOnlySpan<ColorLayer> result)
	{
		int i = Array.BinarySearch(this.baseGlyphs, glyph);
		if (i < 0)
		{
			result = default;
			return false;
		}

		result = new ReadOnlySpan<ColorLayer>(this.layers, this.firstLayers[i], this.layerCounts[i]);
		return true;
	}

	private static ColorLayerTable? Parse(ReadOnlySpan<byte> colr, uint[] palette, int glyphCount)
	{
		if (colr.Length < 14)
		{
			return null;
		}

		int baseCount = BigEndian.U16(colr, 2);
		int baseOffset = BigEndian.Offset32(colr, 4);
		int layerOffset = BigEndian.Offset32(colr, 8);
		int layerCount = BigEndian.U16(colr, 12);
		if (baseCount == 0 || layerCount == 0 || !BigEndian.InRange(colr, baseOffset, baseCount * 6L) || !BigEndian.InRange(colr, layerOffset, layerCount * 4L))
		{
			return null;
		}

		// The layer records, with their colors resolved (null: left out).
		var resolved = new ColorLayer?[layerCount];
		for (int i = 0; i < layerCount; i++)
		{
			int glyph = BigEndian.U16(colr, layerOffset + (4 * i));
			int index = BigEndian.U16(colr, layerOffset + (4 * i) + 2);
			if (glyph >= glyphCount)
			{
				continue;
			}

			if (index == ForegroundIndex)
			{
				resolved[i] = new ColorLayer(glyph, 0, true);
			}
			else if (index < palette.Length && (palette[index] >> 24) != 0)
			{
				resolved[i] = new ColorLayer(glyph, palette[index], false);
			}
		}

		// Base glyph records are sorted by glyph id; out-of-order or duplicate records are skipped.
		var bases = new List<int>(baseCount);
		var firsts = new List<int>(baseCount);
		var counts = new List<int>(baseCount);
		var layers = new List<ColorLayer>(layerCount);
		int previous = -1;
		for (int i = 0; i < baseCount; i++)
		{
			int r = baseOffset + (6 * i);
			int glyph = BigEndian.U16(colr, r);
			int first = BigEndian.U16(colr, r + 2);
			int count = BigEndian.U16(colr, r + 4);
			if (glyph <= previous || glyph >= glyphCount || count == 0 || first + count > layerCount)
			{
				continue;
			}

			int start = layers.Count;
			for (int k = first; k < first + count; k++)
			{
				if (resolved[k] is ColorLayer layer)
				{
					layers.Add(layer);
				}
			}

			if (layers.Count > start)
			{
				previous = glyph;
				bases.Add(glyph);
				firsts.Add(start);
				counts.Add(layers.Count - start);
			}
		}

		return bases.Count == 0 ? null : new ColorLayerTable(bases.ToArray(), firsts.ToArray(), counts.ToArray(), layers.ToArray());
	}

	/// <summary>Reads the first palette of a <c>CPAL</c> table as straight ARGB colors (empty when there is none).</summary>
	internal static uint[] ReadPalette(ReadOnlySpan<byte> cpal) => ReadPalette(cpal, 0);

	/// <summary>Returns the number of palettes of a CPAL table.</summary>
	internal static int PaletteCount(ReadOnlySpan<byte> cpal) => cpal.Length < 14 ? 0 : BigEndian.U16(cpal, 4);

	/// <summary>
	/// Returns the type flags of palette <paramref name="index"/> (CPAL version 1: bit 0 usable with a light background,
	/// bit 1 with a dark background), or 0.
	/// </summary>
	internal static uint PaletteType(ReadOnlySpan<byte> cpal, int index)
	{
		int palettes = PaletteCount(cpal);
		if (cpal.Length < 14 || BigEndian.U16(cpal, 0) < 1 || (uint)index >= (uint)palettes)
		{
			return 0;
		}

		int types = BigEndian.Offset32(cpal, 12 + (2 * palettes));
		return types != 0 && BigEndian.InRange(cpal, types + (4 * index), 4) ? BigEndian.U32(cpal, types + (4 * index)) : 0;
	}

	/// <summary>Returns palette <paramref name="index"/> of a CPAL table (straight ARGB), or an empty palette.</summary>
	internal static uint[] ReadPalette(ReadOnlySpan<byte> cpal, int index)
	{
		if (cpal.Length < 14)
		{
			return [];
		}

		int entries = BigEndian.U16(cpal, 2);
		int palettes = BigEndian.U16(cpal, 4);
		int records = BigEndian.U16(cpal, 6);
		int recordsOffset = BigEndian.Offset32(cpal, 8);
		if (entries == 0 || palettes == 0 || !BigEndian.InRange(cpal, recordsOffset, records * 4L))
		{
			return [];
		}

		if ((uint)index >= (uint)palettes || !BigEndian.InRange(cpal, 12 + (2 * index), 2))
		{
			return [];
		}

		int first = BigEndian.U16(cpal, 12 + (2 * index));
		int usable = Math.Max(0, Math.Min(entries, records - first));
		uint[] colors = new uint[usable];
		for (int i = 0; i < usable; i++)
		{
			// ColorRecord: blue, green, red, alpha (sRGB, alpha not premultiplied).
			int c = recordsOffset + (4 * (first + i));
			colors[i] = ((uint)cpal[c + 3] << 24) | ((uint)cpal[c + 2] << 16) | ((uint)cpal[c + 1] << 8) | cpal[c];
		}

		return colors;
	}
}
