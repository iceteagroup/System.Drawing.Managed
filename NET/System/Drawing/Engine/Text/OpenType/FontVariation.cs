// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// One instance of a variable font: its design coordinates (fvar axis values) and the normalized coordinates the
/// variation tables use (OpenType "Algorithm for interpolation of instance values": default 0, minimum -1, maximum 1,
/// mapped through avar, in 2.14 fixed point).
/// </summary>
internal sealed class FontVariation
{
	private FontVariation(float[] design, float[] coordinates)
	{
		this.DesignCoordinates = design;
		this.Coordinates = coordinates;
	}

	/// <summary>Gets the design coordinates, one per fvar axis.</summary>
	public float[] DesignCoordinates { get; }

	/// <summary>Gets the normalized coordinates, one per fvar axis (-1 to 1).</summary>
	public float[] Coordinates { get; }

	/// <summary>Gets a value indicating whether every normalized coordinate is 0 (the default instance).</summary>
	public bool IsDefault => Array.TrueForAll(this.Coordinates, c => c == 0F);

	/// <summary>Gets a key of the design coordinates (caches of instances).</summary>
	public string Key => string.Join(",", this.DesignCoordinates);

	/// <summary>Creates the instance of <paramref name="design"/> (missing axes take their default).</summary>
	/// <param name="fvar">The axes.</param>
	/// <param name="avar">The axis variations, or null.</param>
	/// <param name="design">The design coordinates.</param>
	/// <returns>The instance.</returns>
	public static FontVariation Create(FvarTable fvar, AvarTable? avar, ReadOnlySpan<float> design)
	{
		int n = fvar.Axes.Count;
		var values = new float[n];
		var normalized = new float[n];
		for (int i = 0; i < n; i++)
		{
			VariationAxis axis = fvar.Axes[i];
			float v = i < design.Length ? design[i] : axis.Default;
			v = Math.Min(Math.Max(v, Math.Min(axis.Min, axis.Default)), Math.Max(axis.Max, axis.Default));
			values[i] = v;
			float c = v < axis.Default ? (axis.Default == axis.Min ? 0F : (v - axis.Default) / (axis.Default - axis.Min))
				: v > axis.Default ? (axis.Max == axis.Default ? 0F : (v - axis.Default) / (axis.Max - axis.Default))
				: 0F;
			c = Quantize(c);
			normalized[i] = avar is null ? c : Quantize(avar.Map(i, c));
		}

		return new FontVariation(values, normalized);
	}

	/// <summary>
	/// Returns the scalar of a tuple (gvar, cvar) or a region (item variation stores) at these coordinates: per axis 1
	/// where the peak is 0, else the position of the coordinate between start, peak and end (0 outside).
	/// </summary>
	/// <param name="peak">The peak per axis.</param>
	/// <param name="start">The start per axis (intermediate regions), or empty for the implied region.</param>
	/// <param name="end">The end per axis (intermediate regions), or empty for the implied region.</param>
	/// <returns>The scalar (0 to 1).</returns>
	public float Scalar(ReadOnlySpan<float> peak, ReadOnlySpan<float> start, ReadOnlySpan<float> end)
	{
		float scalar = 1F;
		int n = Math.Min(peak.Length, this.Coordinates.Length);
		for (int i = 0; i < n; i++)
		{
			float p = peak[i];
			if (p == 0F)
			{
				continue;
			}

			float v = this.Coordinates[i];
			if (v == p)
			{
				continue;
			}

			float s = start.IsEmpty ? Math.Min(p, 0F) : start[i];
			float e = end.IsEmpty ? Math.Max(p, 0F) : end[i];

			// A malformed intermediate region applies everywhere on that axis (HarfBuzz, FreeType).
			if (!start.IsEmpty && (s > p || p > e || (s < 0F && e > 0F)))
			{
				continue;
			}

			if (v <= s || v >= e)
			{
				return 0F;
			}

			scalar *= v < p ? (v - s) / (p - s) : (e - v) / (e - p);
		}

		return scalar;
	}

	private static float Quantize(float v) => MathF.Round(v * 16384F) / 16384F;
}

/// <summary>The axis variations of a variable font (avar version 1: one piecewise linear map per axis).</summary>
internal sealed class AvarTable
{
	private readonly float[][] from;
	private readonly float[][] to;

	private AvarTable(float[][] from, float[][] to)
	{
		this.from = from;
		this.to = to;
	}

	/// <summary>Parses the table.</summary>
	/// <param name="data">The table data.</param>
	/// <returns>The table.</returns>
	public static AvarTable Parse(ReadOnlySpan<byte> data)
	{
		int axisCount = BigEndian.U16(data, 6);
		var from = new float[axisCount][];
		var to = new float[axisCount][];
		int o = 8;
		for (int a = 0; a < axisCount; a++)
		{
			int count = BigEndian.U16(data, o);
			o += 2;
			from[a] = new float[count];
			to[a] = new float[count];
			for (int k = 0; k < count; k++, o += 4)
			{
				from[a][k] = BigEndian.F2Dot14(data, o);
				to[a][k] = BigEndian.F2Dot14(data, o + 2);
			}
		}

		return new AvarTable(from, to);
	}

	/// <summary>Maps a normalized coordinate of axis <paramref name="axis"/>.</summary>
	/// <param name="axis">The axis.</param>
	/// <param name="v">The coordinate.</param>
	/// <returns>The mapped coordinate.</returns>
	public float Map(int axis, float v)
	{
		if (axis >= this.from.Length || this.from[axis].Length < 2)
		{
			return v;
		}

		float[] f = this.from[axis], t = this.to[axis];
		if (v <= f[0])
		{
			return t[0] + (v - f[0]);
		}

		for (int k = 1; k < f.Length; k++)
		{
			if (v <= f[k])
			{
				float span = f[k] - f[k - 1];
				return span == 0F ? t[k] : t[k - 1] + ((v - f[k - 1]) * (t[k] - t[k - 1]) / span);
			}
		}

		return t[^1] + (v - f[^1]);
	}
}

/// <summary>An item variation store (HVAR, MVAR): deltas per item, as a sum over variation regions.</summary>
internal sealed class ItemVariationStore
{
	private readonly byte[] data;
	private readonly int axisCount;
	private readonly int regionCount;
	private readonly int regionsOffset;
	private readonly int[] dataOffsets;

	private ItemVariationStore(byte[] data, int axisCount, int regionCount, int regionsOffset, int[] dataOffsets)
	{
		this.data = data;
		this.axisCount = axisCount;
		this.regionCount = regionCount;
		this.regionsOffset = regionsOffset;
		this.dataOffsets = dataOffsets;
	}

	/// <summary>Parses the store at <paramref name="offset"/> of <paramref name="table"/>.</summary>
	/// <param name="table">The table that holds it.</param>
	/// <param name="offset">Its offset.</param>
	/// <returns>The store.</returns>
	public static ItemVariationStore Parse(byte[] table, int offset)
	{
		ReadOnlySpan<byte> d = table;
		int regionList = offset + (int)BigEndian.U32(d, offset + 2);
		int count = BigEndian.U16(d, offset + 6);
		var offsets = new int[count];
		for (int i = 0; i < count; i++)
		{
			offsets[i] = offset + (int)BigEndian.U32(d, offset + 8 + (4 * i));
		}

		return new ItemVariationStore(table, BigEndian.U16(d, regionList), BigEndian.U16(d, regionList + 2), regionList + 4, offsets);
	}

	/// <summary>Returns the delta of item (<paramref name="outer"/>, <paramref name="inner"/>) at <paramref name="variation"/>.</summary>
	/// <param name="outer">The item variation data index.</param>
	/// <param name="inner">The item (row) index.</param>
	/// <param name="variation">The instance.</param>
	/// <returns>The delta in font units.</returns>
	public float GetDelta(int outer, int inner, FontVariation variation)
	{
		if ((uint)outer >= (uint)this.dataOffsets.Length)
		{
			return 0F;
		}

		ReadOnlySpan<byte> d = this.data;
		int o = this.dataOffsets[outer];
		int itemCount = BigEndian.U16(d, o);
		int wordField = BigEndian.U16(d, o + 2);
		int regionIndexCount = BigEndian.U16(d, o + 4);
		if ((uint)inner >= (uint)itemCount)
		{
			return 0F;
		}

		bool longWords = (wordField & 0x8000) != 0;
		int words = wordField & 0x7FFF;
		int wide = longWords ? 4 : 2, narrow = longWords ? 2 : 1;
		int rowSize = (words * wide) + ((regionIndexCount - words) * narrow);
		int row = o + 6 + (2 * regionIndexCount) + (inner * rowSize);
		float delta = 0F;
		Span<float> peak = stackalloc float[this.axisCount];
		Span<float> start = stackalloc float[this.axisCount];
		Span<float> end = stackalloc float[this.axisCount];
		for (int k = 0, p = row; k < regionIndexCount; k++)
		{
			int value;
			if (k < words)
			{
				value = longWords ? BigEndian.I32(d, p) : BigEndian.I16(d, p);
				p += wide;
			}
			else
			{
				value = longWords ? BigEndian.I16(d, p) : (sbyte)d[p];
				p += narrow;
			}

			int region = BigEndian.U16(d, o + 6 + (2 * k));
			if (value == 0 || region >= this.regionCount)
			{
				continue;
			}

			int r = this.regionsOffset + (region * this.axisCount * 6);
			for (int a = 0; a < this.axisCount; a++)
			{
				start[a] = BigEndian.F2Dot14(d, r + (6 * a));
				peak[a] = BigEndian.F2Dot14(d, r + (6 * a) + 2);
				end[a] = BigEndian.F2Dot14(d, r + (6 * a) + 4);
			}

			delta += value * variation.Scalar(peak, start, end);
		}

		return delta;
	}
}

/// <summary>The horizontal metrics variations (HVAR): advance width deltas.</summary>
internal sealed class HvarTable
{
	private readonly ItemVariationStore store;
	private readonly DeltaSetIndexMap advances;

	private HvarTable(ItemVariationStore store, DeltaSetIndexMap advances)
	{
		this.store = store;
		this.advances = advances;
	}

	/// <summary>Parses the table.</summary>
	/// <param name="data">The table data.</param>
	/// <returns>The table.</returns>
	public static HvarTable Parse(byte[] data)
		=> new(ItemVariationStore.Parse(data, (int)BigEndian.U32(data, 4)), new DeltaSetIndexMap(data, (int)BigEndian.U32(data, 8)));

	/// <summary>Returns the advance width delta of <paramref name="glyph"/>.</summary>
	/// <param name="glyph">The glyph.</param>
	/// <param name="variation">The instance.</param>
	/// <returns>The delta in font units.</returns>
	public float GetAdvanceDelta(int glyph, FontVariation variation)
	{
		(int outer, int inner) = this.advances.Map(glyph);
		return this.store.GetDelta(outer, inner, variation);
	}
}

/// <summary>The metrics variations (MVAR): deltas of the font-wide metrics by tag (hasc, hdsc, hlgp, hcla, ...).</summary>
internal sealed class MvarTable
{
	private readonly ItemVariationStore? store;
	private readonly Dictionary<uint, (int Outer, int Inner)> records = new();

	private MvarTable(ItemVariationStore? store)
	{
		this.store = store;
	}

	/// <summary>Parses the table.</summary>
	/// <param name="data">The table data.</param>
	/// <returns>The table.</returns>
	public static MvarTable Parse(byte[] data)
	{
		ReadOnlySpan<byte> d = data;
		int recordSize = BigEndian.U16(d, 6);
		int count = BigEndian.U16(d, 8);
		int storeOffset = BigEndian.U16(d, 10);
		var table = new MvarTable(storeOffset == 0 ? null : ItemVariationStore.Parse(data, storeOffset));
		for (int i = 0; i < count; i++)
		{
			int o = 12 + (i * recordSize);
			table.records[BigEndian.U32(d, o)] = (BigEndian.U16(d, o + 4), BigEndian.U16(d, o + 6));
		}

		return table;
	}

	/// <summary>Returns the delta of the metric <paramref name="tag"/> (0 when the table does not vary it).</summary>
	/// <param name="tag">The value tag.</param>
	/// <param name="variation">The instance.</param>
	/// <returns>The delta in font units.</returns>
	public float GetDelta(uint tag, FontVariation variation)
		=> this.store is not null && this.records.TryGetValue(tag, out (int Outer, int Inner) item) ? this.store.GetDelta(item.Outer, item.Inner, variation) : 0F;
}
