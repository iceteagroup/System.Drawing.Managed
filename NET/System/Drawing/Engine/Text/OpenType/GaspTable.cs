// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>The <c>gasp</c> table (grid-fitting and scan-conversion procedure).</summary>
internal sealed class GaspTable
{
	private readonly (ushort MaxPpem, ushort Behavior)[] ranges;

	private GaspTable((ushort, ushort)[] ranges)
	{
		this.ranges = ranges;
	}

	/// <summary>Gets the ranges (upper ppem limit and behaviour flags), sorted as stored.</summary>
	public IReadOnlyList<(ushort MaxPpem, ushort Behavior)> Ranges => this.ranges;

	/// <summary>Parses the table.</summary>
	public static GaspTable Parse(ReadOnlySpan<byte> data)
	{
		int count = BigEndian.U16(data, 2);
		count = Math.Min(count, Math.Max(0, (data.Length - 4) / 4));
		var ranges = new (ushort, ushort)[count];
		for (int i = 0; i < count; i++)
		{
			ranges[i] = (BigEndian.U16(data, 4 + (4 * i)), BigEndian.U16(data, 6 + (4 * i)));
		}

		return new GaspTable(ranges);
	}

	/// <summary>
	/// Returns the behaviour flags for <paramref name="ppem"/> (bit 0 gridfit, 1 grayscale, 2 symmetric gridfit,
	/// 3 symmetric smoothing), or 0 when no range applies.
	/// </summary>
	public int GetBehavior(int ppem)
	{
		foreach ((ushort max, ushort behavior) in this.ranges)
		{
			if (ppem <= max)
			{
				return behavior;
			}
		}

		return 0;
	}
}
