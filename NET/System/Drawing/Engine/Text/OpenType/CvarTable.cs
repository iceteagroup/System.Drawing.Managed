// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The control value variations of a TrueType variable font (cvar): tuples of deltas to the control values (the point
/// numbers are control value indices). Unlike gvar, values a tuple does not list get no delta.
/// </summary>
internal static class CvarTable
{
	/// <summary>Adds the cvar deltas at <paramref name="variation"/> to <paramref name="deltas"/> (one per control value).</summary>
	/// <param name="data">The table data.</param>
	/// <param name="variation">The instance.</param>
	/// <param name="deltas">The deltas in font units to add to.</param>
	/// <returns>Whether the table was read.</returns>
	public static bool AddDeltas(ReadOnlySpan<byte> data, FontVariation variation, Span<float> deltas)
	{
		Arguments.ThrowIfNull(variation);
		if (data.Length < 8 || deltas.IsEmpty)
		{
			return false;
		}

		// Header: version (1.0), tupleVariationCount, dataOffset, then the tuple variation headers (embedded peaks).
		int tupleCount = BigEndian.U16(data, 4);
		int dataOffset = BigEndian.U16(data, 6);
		return GvarTable.AddTupleDeltas(data, tupleCount, 8, dataOffset, variation.Coordinates.Length, [], variation, default, default, default, deltas, default);
	}
}
