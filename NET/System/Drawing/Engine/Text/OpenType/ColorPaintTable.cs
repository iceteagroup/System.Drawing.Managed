// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The paint graphs of a <c>COLR</c> version 1 table: the base glyphs drawn by a graph of paints (layers, solid
/// colors, linear, radial and sweep gradients, glyph clips, transforms, compositing), their clip boxes, and the
/// variations of the variable paints. <see cref="ColorPaintRenderer"/> draws them.
/// </summary>
/// <remarks>
/// <para>Written from the OpenType specification (COLR version 1, CPAL). Colors come from the first CPAL palette;
/// palette index 0xFFFF is the text color. The version 0 records of the table are read by
/// <see cref="ColorLayerTable"/>; a glyph with a paint graph is drawn from the graph.</para>
/// <para>Malformed tables give no graphs (null), never an exception; a malformed paint draws nothing.</para>
/// </remarks>
internal sealed class ColorPaintTable
{
	/// <summary>The palette index of the text color.</summary>
	internal const int ForegroundIndex = 0xFFFF;

	/// <summary>The deepest nesting of paints the renderer follows.</summary>
	internal const int MaxDepth = 64;

	// The variation index of a paint without variations.
	private const uint NoVariation = 0xFFFFFFFF;

	private readonly int[] baseGlyphs;
	private readonly int[] paintOffsets;
	private readonly int[] clipStarts;
	private readonly int[] clipEnds;
	private readonly int[] clipOffsets;
	private readonly int layerList;
	private readonly int layerCount;
	private readonly ItemVariationStore? store;
	private readonly DeltaSetIndexMap? indexMap;

	// Per base glyph: 0 unknown, 1 uses the text color, 2 does not.
	private readonly byte[] foreground;

	private ColorPaintTable(ReadOnlyMemory<byte> data, uint[] palette, int[] baseGlyphs, int[] paintOffsets, int layerList, int layerCount, int[] clipStarts, int[] clipEnds, int[] clipOffsets, ItemVariationStore? store, DeltaSetIndexMap? indexMap, int glyphCount)
	{
		this.Data = data;
		this.Palette = palette;
		this.baseGlyphs = baseGlyphs;
		this.paintOffsets = paintOffsets;
		this.layerList = layerList;
		this.layerCount = layerCount;
		this.clipStarts = clipStarts;
		this.clipEnds = clipEnds;
		this.clipOffsets = clipOffsets;
		this.store = store;
		this.indexMap = indexMap;
		this.GlyphCount = glyphCount;
		this.foreground = new byte[baseGlyphs.Length];
	}

	/// <summary>Gets the table.</summary>
	public ReadOnlyMemory<byte> Data { get; }

	/// <summary>Gets the first palette (straight ARGB).</summary>
	public uint[] Palette { get; }

	/// <summary>Gets the number of glyphs of the face.</summary>
	public int GlyphCount { get; }

	/// <summary>Gets the number of base glyphs with a paint graph.</summary>
	public int Count => this.baseGlyphs.Length;

	/// <summary>Reads the version 1 part of a COLR table, or returns null when it has none or is malformed.</summary>
	/// <param name="colr">The COLR table.</param>
	/// <param name="cpal">The CPAL table, or empty.</param>
	/// <param name="glyphCount">The number of glyphs of the face.</param>
	/// <returns>The table, or null.</returns>
	public static ColorPaintTable? Create(ReadOnlyMemory<byte> colr, ReadOnlySpan<byte> cpal, int glyphCount)
	{
		try
		{
			return Parse(colr, cpal, glyphCount);
		}
		catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentOutOfRangeException or InvalidDataException)
		{
			return null;
		}
	}

	/// <summary>Returns whether <paramref name="glyph"/> has a paint graph.</summary>
	/// <param name="glyph">The glyph.</param>
	/// <returns>True when it has.</returns>
	public bool Contains(int glyph) => Array.BinarySearch(this.baseGlyphs, glyph) >= 0;

	/// <summary>Returns the offset (in <see cref="Data"/>) of the root paint of <paramref name="glyph"/>.</summary>
	/// <param name="glyph">The glyph.</param>
	/// <param name="offset">The offset.</param>
	/// <returns>False when the glyph has no paint graph.</returns>
	public bool TryGetPaint(int glyph, out int offset)
	{
		int i = Array.BinarySearch(this.baseGlyphs, glyph);
		offset = i >= 0 ? this.paintOffsets[i] : 0;
		return i >= 0;
	}

	/// <summary>Returns the offset of layer <paramref name="index"/> of the layer list, or -1.</summary>
	/// <param name="index">The layer.</param>
	/// <returns>The offset of its paint.</returns>
	public int GetLayer(long index)
	{
		if (index < 0 || index >= this.layerCount)
		{
			return -1;
		}

		ReadOnlySpan<byte> d = this.Data.Span;
		int o = this.layerList + 4 + (int)(4 * index);
		return BigEndian.InRange(d, o, 4) ? this.Off32(d, this.layerList, o) : -1;
	}

	/// <summary>
	/// Returns the clip box of <paramref name="glyph"/> in font units (y up), with the variations of
	/// <paramref name="variation"/>; false when it has none (its graph is bounded by its glyph clips).
	/// </summary>
	/// <param name="glyph">The glyph.</param>
	/// <param name="variation">The variation instance, or null.</param>
	/// <param name="box">The box (left, bottom, right, top as x, y, right, bottom).</param>
	/// <returns>True when the glyph has a clip box.</returns>
	public bool TryGetClipBox(int glyph, FontVariation? variation, out RectangleF box)
	{
		box = default;
		int lo = 0, hi = this.clipStarts.Length - 1;
		while (lo <= hi)
		{
			int mid = (lo + hi) >> 1;
			if (glyph < this.clipStarts[mid])
			{
				hi = mid - 1;
			}
			else if (glyph > this.clipEnds[mid])
			{
				lo = mid + 1;
			}
			else
			{
				ReadOnlySpan<byte> d = this.Data.Span;
				int o = this.clipOffsets[mid];
				if (!BigEndian.InRange(d, o, 9))
				{
					return false;
				}

				int format = d[o];
				float xMin = BigEndian.I16(d, o + 1), yMin = BigEndian.I16(d, o + 3), xMax = BigEndian.I16(d, o + 5), yMax = BigEndian.I16(d, o + 7);
				if (format == 2 && BigEndian.InRange(d, o, 13))
				{
					uint varBase = BigEndian.U32(d, o + 9);
					xMin += this.Delta(varBase, 0, variation);
					yMin += this.Delta(varBase, 1, variation);
					xMax += this.Delta(varBase, 2, variation);
					yMax += this.Delta(varBase, 3, variation);
				}
				else if (format != 1)
				{
					return false;
				}

				box = RectangleF.FromLTRB(Math.Min(xMin, xMax), Math.Min(yMin, yMax), Math.Max(xMin, xMax), Math.Max(yMin, yMax));
				return true;
			}
		}

		return false;
	}

	/// <summary>Returns whether the graph of <paramref name="glyph"/> takes the text color (palette index 0xFFFF).</summary>
	/// <param name="glyph">The glyph.</param>
	/// <returns>True when it does (its image depends on the text color).</returns>
	public bool UsesForeground(int glyph)
	{
		int i = Array.BinarySearch(this.baseGlyphs, glyph);
		if (i < 0)
		{
			return false;
		}

		byte state = Volatile.Read(ref this.foreground[i]);
		if (state == 0)
		{
			var visited = new HashSet<int>();
			bool uses;
			try
			{
				uses = this.PaintUsesForeground(this.paintOffsets[i], visited, 0);
			}
			catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentOutOfRangeException)
			{
				uses = false;
			}

			state = uses ? (byte)1 : (byte)2;
			Volatile.Write(ref this.foreground[i], state);
		}

		return state == 1;
	}

	/// <summary>
	/// Returns the delta of field <paramref name="field"/> of a variable paint whose first variation index is
	/// <paramref name="varIndexBase"/>, in the units of the field's stored value (0 without variations).
	/// </summary>
	/// <param name="varIndexBase">The variation index of the first variable field.</param>
	/// <param name="field">The field.</param>
	/// <param name="variation">The variation instance, or null.</param>
	/// <returns>The delta.</returns>
	public float Delta(uint varIndexBase, int field, FontVariation? variation)
	{
		if (variation is null || this.store is null || varIndexBase == NoVariation)
		{
			return 0F;
		}

		uint index = varIndexBase + (uint)field;
		int outer, inner;
		if (this.indexMap is { } map)
		{
			(outer, inner) = map.Map((int)Math.Min(index, int.MaxValue));
		}
		else
		{
			outer = (int)(index >> 16);
			inner = (int)(index & 0xFFFF);
		}

		return this.store.GetDelta(outer, inner, variation);
	}

	/// <summary>Reads an Offset24 at <paramref name="at"/>, relative to <paramref name="from"/>, or -1 for none.</summary>
	internal int Off24(ReadOnlySpan<byte> d, int from, int at)
	{
		int v = BigEndian.U24(d, at);
		return v == 0 ? -1 : from + v;
	}

	/// <summary>Reads an Offset32 at <paramref name="at"/>, relative to <paramref name="from"/>, or -1 for none.</summary>
	internal int Off32(ReadOnlySpan<byte> d, int from, int at)
	{
		uint v = BigEndian.U32(d, at);
		return v == 0 || from + (long)v >= d.Length ? -1 : from + (int)v;
	}

	private static ColorPaintTable? Parse(ReadOnlyMemory<byte> memory, ReadOnlySpan<byte> cpal, int glyphCount)
	{
		ReadOnlySpan<byte> d = memory.Span;
		if (d.Length < 34 || BigEndian.U16(d, 0) != 1)
		{
			return null;
		}

		int baseList = (int)BigEndian.U32(d, 14);
		int layerList = (int)BigEndian.U32(d, 18);
		int clipList = (int)BigEndian.U32(d, 22);
		int indexMap = (int)BigEndian.U32(d, 26);
		int varStore = (int)BigEndian.U32(d, 30);
		if (baseList == 0 || !BigEndian.InRange(d, baseList, 4))
		{
			return null;
		}

		int count = (int)Math.Min(BigEndian.U32(d, baseList), (uint)((d.Length - baseList - 4) / 6));
		var glyphs = new int[count];
		var paints = new int[count];
		int used = 0;
		for (int i = 0; i < count; i++)
		{
			int r = baseList + 4 + (6 * i);
			int glyph = BigEndian.U16(d, r);
			long paint = baseList + (long)BigEndian.U32(d, r + 2);
			if (glyph < glyphCount && paint < d.Length && (used == 0 || glyph > glyphs[used - 1]))
			{
				glyphs[used] = glyph;
				paints[used] = (int)paint;
				used++;
			}
		}

		if (used == 0)
		{
			return null;
		}

		Array.Resize(ref glyphs, used);
		Array.Resize(ref paints, used);

		int layers = layerList != 0 && BigEndian.InRange(d, layerList, 4) ? (int)Math.Min(BigEndian.U32(d, layerList), (uint)((d.Length - layerList - 4) / 4)) : 0;

		var starts = new List<int>();
		var ends = new List<int>();
		var boxes = new List<int>();
		if (clipList != 0 && BigEndian.InRange(d, clipList, 5) && d[clipList] == 1)
		{
			int clips = (int)Math.Min(BigEndian.U32(d, clipList + 1), (uint)((d.Length - clipList - 5) / 7));
			for (int i = 0; i < clips; i++)
			{
				int r = clipList + 5 + (7 * i);
				int start = BigEndian.U16(d, r), end = BigEndian.U16(d, r + 2);
				int box = clipList + BigEndian.U24(d, r + 4);
				if (start <= end && (starts.Count == 0 || start > ends[^1]))
				{
					starts.Add(start);
					ends.Add(end);
					boxes.Add(box);
				}
			}
		}

		ItemVariationStore? store = null;
		DeltaSetIndexMap? map = null;
		if (varStore != 0 && varStore < d.Length)
		{
			// The variation store reads a copy of the table (only variable color fonts have one).
			byte[] copy = d.ToArray();
			store = ItemVariationStore.Parse(copy, varStore);
			if (indexMap != 0 && indexMap < d.Length)
			{
				map = new DeltaSetIndexMap(copy, indexMap);
			}
		}

		return new ColorPaintTable(memory, ColorLayerTable.ReadPalette(cpal), glyphs, paints, layerList, layers, starts.ToArray(), ends.ToArray(), boxes.ToArray(), store, map, glyphCount);
	}

	private bool ColorLineUsesForeground(ReadOnlySpan<byte> d, int line, bool variable)
	{
		if (line < 0 || !BigEndian.InRange(d, line, 3))
		{
			return false;
		}

		int stops = BigEndian.U16(d, line + 1);
		int size = variable ? 10 : 6;
		for (int i = 0; i < stops && BigEndian.InRange(d, line + 3 + (size * i), size); i++)
		{
			if (BigEndian.U16(d, line + 3 + (size * i) + 2) == ForegroundIndex)
			{
				return true;
			}
		}

		return false;
	}

	private bool PaintUsesForeground(int paint, HashSet<int> visited, int depth)
	{
		ReadOnlySpan<byte> d = this.Data.Span;
		if (paint < 0 || paint >= d.Length || depth > MaxDepth || !visited.Add(paint))
		{
			return false;
		}

		int format = d[paint];
		switch (format)
		{
			case 1:
			{
				int n = d[paint + 1];
				uint first = BigEndian.U32(d, paint + 2);
				for (int i = 0; i < n; i++)
				{
					if (this.PaintUsesForeground(this.GetLayer(first + (long)i), visited, depth + 1))
					{
						return true;
					}
				}

				return false;
			}

			case 2:
			case 3:
				return BigEndian.U16(d, paint + 1) == ForegroundIndex;
			case 4:
			case 5:
			case 6:
			case 7:
			case 8:
			case 9:
				return this.ColorLineUsesForeground(d, this.Off24(d, paint, paint + 1), (format & 1) != 0);
			case 10:
				return this.PaintUsesForeground(this.Off24(d, paint, paint + 1), visited, depth + 1);
			case 11:
				return this.TryGetPaint(BigEndian.U16(d, paint + 1), out int other) && this.PaintUsesForeground(other, visited, depth + 1);
			case 32:
				return this.PaintUsesForeground(this.Off24(d, paint, paint + 1), visited, depth + 1)
					|| this.PaintUsesForeground(this.Off24(d, paint, paint + 5), visited, depth + 1);
			default:
				// The transforms (12-31): their child paint.
				return format is >= 12 and <= 31 && this.PaintUsesForeground(this.Off24(d, paint, paint + 1), visited, depth + 1);
		}
	}
}
