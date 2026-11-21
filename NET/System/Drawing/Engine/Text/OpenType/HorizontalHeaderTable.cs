// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>The <c>hhea</c> and <c>vhea</c> tables, which share their layout.</summary>
internal sealed class HorizontalHeaderTable
{
	/// <summary>Gets the ascender (vhea: vertTypoAscender).</summary>
	public short Ascender { get; private set; }

	/// <summary>Gets the descender, usually negative (vhea: vertTypoDescender).</summary>
	public short Descender { get; private set; }

	/// <summary>Gets the line gap.</summary>
	public short LineGap { get; private set; }

	/// <summary>Gets the maximum advance.</summary>
	public ushort AdvanceMax { get; private init; }

	/// <summary>Gets the minimum leading side bearing.</summary>
	public short MinLeadingBearing { get; private init; }

	/// <summary>Gets the minimum trailing side bearing.</summary>
	public short MinTrailingBearing { get; private init; }

	/// <summary>Gets the maximum extent.</summary>
	public short MaxExtent { get; private init; }

	/// <summary>Gets the caret slope rise.</summary>
	public short CaretSlopeRise { get; private init; }

	/// <summary>Gets the caret slope run.</summary>
	public short CaretSlopeRun { get; private init; }

	/// <summary>Gets the caret offset.</summary>
	public short CaretOffset { get; private init; }

	/// <summary>Gets the number of long metrics in <c>hmtx</c>/<c>vmtx</c>.</summary>
	public ushort NumberOfLongMetrics { get; private init; }

	/// <summary>Parses the table.</summary>
	public static HorizontalHeaderTable Parse(ReadOnlySpan<byte> data)
	{
		if (data.Length < 36)
		{
			throw BigEndian.Invalid("The hhea/vhea table is too short.");
		}

		return new HorizontalHeaderTable
		{
			Ascender = BigEndian.I16(data, 4),
			Descender = BigEndian.I16(data, 6),
			LineGap = BigEndian.I16(data, 8),
			AdvanceMax = BigEndian.U16(data, 10),
			MinLeadingBearing = BigEndian.I16(data, 12),
			MinTrailingBearing = BigEndian.I16(data, 14),
			MaxExtent = BigEndian.I16(data, 16),
			CaretSlopeRise = BigEndian.I16(data, 18),
			CaretSlopeRun = BigEndian.I16(data, 20),
			CaretOffset = BigEndian.I16(data, 22),
			NumberOfLongMetrics = BigEndian.U16(data, 34),
		};
	}

	/// <summary>Returns a copy with the deltas of a variable font instance (MVAR hasc, hdsc, hlgp) added.</summary>
	/// <param name="delta">The delta of an MVAR value tag.</param>
	/// <returns>The varied copy.</returns>
	internal HorizontalHeaderTable Vary(Func<string, float> delta)
	{
		var copy = (HorizontalHeaderTable)this.MemberwiseClone();
		copy.Ascender = Add(this.Ascender, delta("hasc"));
		copy.Descender = Add(this.Descender, delta("hdsc"));
		copy.LineGap = Add(this.LineGap, delta("hlgp"));
		return copy;
	}

	private static short Add(short value, float delta) => (short)MathCompat.Clamp(MathF.Round(value + delta), short.MinValue, short.MaxValue);
}
