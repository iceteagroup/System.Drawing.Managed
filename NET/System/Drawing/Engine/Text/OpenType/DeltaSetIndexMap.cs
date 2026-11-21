// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>A delta-set index map (HVAR, VVAR): glyph to (outer, inner) item.</summary>
internal readonly struct DeltaSetIndexMap
{
	private readonly byte[]? data;
	private readonly int offset;

	/// <summary>Initializes a new instance of the <see cref="DeltaSetIndexMap"/> struct at <paramref name="offset"/>, or an identity map for 0.</summary>
	/// <param name="data">The table.</param>
	/// <param name="offset">The offset of the map, or 0 for none.</param>
	public DeltaSetIndexMap(byte[] data, int offset)
	{
		this.data = offset == 0 ? null : data;
		this.offset = offset;
	}

	/// <summary>Returns the (outer, inner) item of <paramref name="index"/>.</summary>
	/// <param name="index">The glyph index.</param>
	/// <returns>The item.</returns>
	public (int Outer, int Inner) Map(int index)
	{
		if (this.data is null)
		{
			return (0, index);
		}

		ReadOnlySpan<byte> d = this.data;
		int format = d[this.offset];
		int entryFormat = d[this.offset + 1];
		int count = format == 0 ? BigEndian.U16(d, this.offset + 2) : (int)BigEndian.U32(d, this.offset + 2);
		int first = this.offset + (format == 0 ? 4 : 6);
		if (count == 0)
		{
			return (0, index);
		}

		int size = ((entryFormat >> 4) & 3) + 1;
		int innerBits = (entryFormat & 0xF) + 1;
		int at = first + (Math.Min(index, count - 1) * size);
		int entry = 0;
		for (int i = 0; i < size; i++)
		{
			entry = (entry << 8) | d[at + i];
		}

		return (entry >> innerBits, entry & ((1 << innerBits) - 1));
	}
}
