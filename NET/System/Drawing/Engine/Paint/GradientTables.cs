// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Paint;

/// <summary>
/// The colour tables of gradients with interpolation colours, shared by every brush with the same ones: an application
/// that draws many shapes with such gradients makes a brush for each, and would build the same table every time.
/// </summary>
/// <remarks>
/// A table is never written to after it is built. At most <see cref="Count"/> are kept, the last one of each place.
/// Any number of threads may ask at once.
/// </remarks>
internal static class GradientTables
{
	private const int Count = 128;
	private static readonly Entry?[] Known = new Entry?[Count];

	/// <summary>Returns the premultiplied colours at <c>first + i * step</c>.</summary>
	/// <param name="colors">The colours.</param>
	/// <param name="gamma">Whether they are interpolated in linear light.</param>
	/// <param name="length">The number of entries.</param>
	/// <param name="first">The position of the first entry.</param>
	/// <param name="step">The distance between two entries.</param>
	public static uint[] Get(GradientColorBlend colors, bool gamma, int length, float first, float step)
	{
		uint hash = (uint)length * 2 + (gamma ? 1U : 0U);
		for (int i = 0; i < colors.Colors.Length; i++)
		{
			hash = ((hash ^ colors.Colors[i]) * 0x9E3779B1U) ^ (hash >> 15);
			hash = (hash ^ (uint)(int)(colors.Positions[i] * 65536F)) * 0x85EBCA6BU;
		}

		ref Entry? place = ref Known[(hash ^ (hash >> 16)) % Count];
		if (Volatile.Read(ref place) is { } known && known.Matches(colors, gamma, length, first, step))
		{
			return known.Table;
		}

		uint[] table = new uint[length];
		GradientRamp.FromColorBlend(colors, gamma).Fill(table, first, step);
		Volatile.Write(ref place, new Entry(colors, gamma, first, step, table));
		return table;
	}

	private sealed class Entry(GradientColorBlend colors, bool gamma, float first, float step, uint[] table)
	{
		public uint[] Table { get; } = table;

		public bool Matches(GradientColorBlend others, bool linear, int length, float start, float distance)
			=> gamma == linear && table.Length == length && first == start && step == distance
				&& colors.Colors.AsSpan().SequenceEqual(others.Colors) && colors.Positions.AsSpan().SequenceEqual(others.Positions);
	}
}
