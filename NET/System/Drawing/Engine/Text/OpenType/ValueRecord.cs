// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>A GPOS value record (device tables are not applied).</summary>
/// <param name="XPlacement">Horizontal placement adjustment.</param>
/// <param name="YPlacement">Vertical placement adjustment.</param>
/// <param name="XAdvance">Horizontal advance adjustment.</param>
/// <param name="YAdvance">Vertical advance adjustment.</param>
internal readonly record struct ValueRecord(short XPlacement, short YPlacement, short XAdvance, short YAdvance)
{
	/// <summary>Gets a value indicating whether every field is zero.</summary>
	public bool IsZero => this.XPlacement == 0 && this.YPlacement == 0 && this.XAdvance == 0 && this.YAdvance == 0;

	/// <summary>Adds two records field by field.</summary>
	public static ValueRecord operator +(ValueRecord a, ValueRecord b)
		=> new((short)(a.XPlacement + b.XPlacement), (short)(a.YPlacement + b.YPlacement), (short)(a.XAdvance + b.XAdvance), (short)(a.YAdvance + b.YAdvance));
}

/// <summary>The adjustment of a glyph pair: one value record per glyph.</summary>
/// <param name="First">Adjustment of the first glyph.</param>
/// <param name="Second">Adjustment of the second glyph.</param>
internal readonly record struct PairAdjustment(ValueRecord First, ValueRecord Second);
