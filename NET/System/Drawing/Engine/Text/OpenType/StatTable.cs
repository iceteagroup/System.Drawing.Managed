// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The <c>STAT</c> table (style attributes): the design axes in the order their names are composed, and the name of
/// each axis value. Used to name the named instances of a variable font as Windows names them.
/// </summary>
internal sealed class StatTable
{
	/// <summary>The <c>ELIDABLE_AXIS_VALUE_NAME</c> flag: the name is left out of composed names ("Regular").</summary>
	public const int Elidable = 0x0002;

	/// <summary>Gets the design axes: tag and ordering (the order of the names in a composed name).</summary>
	public IReadOnlyList<(uint Tag, int Ordering)> Axes { get; private init; } = [];

	/// <summary>Gets the axis values (formats 1, 2 and 3: one axis; format 4 values are not used).</summary>
	public IReadOnlyList<StatAxisValue> Values { get; private init; } = [];

	/// <summary>Parses the table.</summary>
	/// <param name="data">The table data.</param>
	/// <returns>The table.</returns>
	/// <exception cref="InvalidDataException">The data is malformed.</exception>
	public static StatTable Parse(ReadOnlySpan<byte> data)
	{
		int axisSize = BigEndian.U16(data, 4);
		int axisCount = BigEndian.U16(data, 6);
		int axesOffset = BigEndian.Offset32(data, 8);
		int valueCount = BigEndian.U16(data, 12);
		int valuesOffset = BigEndian.Offset32(data, 14);
		if (axisSize < 8)
		{
			throw BigEndian.Invalid("Invalid STAT design axis size.");
		}

		var axes = new (uint, int)[axisCount];
		for (int i = 0; i < axisCount; i++)
		{
			int o = axesOffset + (i * axisSize);
			axes[i] = (BigEndian.U32(data, o), BigEndian.U16(data, o + 6));
		}

		var values = new List<StatAxisValue>(valueCount);
		for (int i = 0; i < valueCount; i++)
		{
			int o = valuesOffset + BigEndian.U16(data, valuesOffset + (2 * i));
			int format = BigEndian.U16(data, o);
			if (format is < 1 or > 3)
			{
				continue;
			}

			int axis = BigEndian.U16(data, o + 2);
			int flags = BigEndian.U16(data, o + 4);
			int name = BigEndian.U16(data, o + 6);
			float value = BigEndian.Fixed(data, o + 8);
			(float min, float max) = format == 2 ? (BigEndian.Fixed(data, o + 12), BigEndian.Fixed(data, o + 16)) : (value, value);
			values.Add(new StatAxisValue(axis, flags, name, value, min, max));
		}

		return new StatTable { Axes = axes, Values = values };
	}

	/// <summary>
	/// Returns the name IDs of the axis values of the instance at <paramref name="coordinates"/>, in the design axes'
	/// ordering, without the elidable ones; null when an axis has no value for the instance.
	/// </summary>
	/// <param name="fvarAxes">The tags of the fvar axes, in fvar order (the order of <paramref name="coordinates"/>).</param>
	/// <param name="coordinates">The user coordinates of the instance.</param>
	/// <returns>The name IDs, or null.</returns>
	public List<(int NameId, uint Tag)>? GetInstanceNames(IReadOnlyList<uint> fvarAxes, IReadOnlyList<float> coordinates)
	{
		var result = new List<(int Ordering, int NameId, uint Tag)>();
		for (int f = 0; f < fvarAxes.Count; f++)
		{
			int axis = -1;
			for (int a = 0; a < this.Axes.Count; a++)
			{
				if (this.Axes[a].Tag == fvarAxes[f])
				{
					axis = a;
					break;
				}
			}

			if (axis < 0)
			{
				continue;
			}

			float v = f < coordinates.Count ? coordinates[f] : 0F;
			StatAxisValue? match = null;
			foreach (StatAxisValue value in this.Values)
			{
				if (value.AxisIndex == axis && (value.Value == v || (value.Min != value.Max && v >= value.Min && v <= value.Max)))
				{
					match = value;
					if (value.Value == v)
					{
						break;
					}
				}
			}

			if (match is not { } m)
			{
				return null;
			}

			if ((m.Flags & Elidable) == 0)
			{
				result.Add((this.Axes[axis].Ordering, m.NameId, this.Axes[axis].Tag));
			}
		}

		// The axes the font does not vary (the ital axis of an italic font) have one position: their values that are
		// not elidable are part of every instance's name ("Italic").
		for (int a = 0; a < this.Axes.Count; a++)
		{
			bool varied = false;
			foreach (uint tag in fvarAxes)
			{
				varied |= tag == this.Axes[a].Tag;
			}

			if (varied)
			{
				continue;
			}

			foreach (StatAxisValue value in this.Values)
			{
				if (value.AxisIndex == a && (value.Flags & Elidable) == 0)
				{
					result.Add((this.Axes[a].Ordering, value.NameId, this.Axes[a].Tag));
				}
			}
		}

		// Stable: equal orderings keep the fvar order.
		return result.Select((r, i) => (r, i)).OrderBy(x => x.r.Ordering).ThenBy(x => x.i).Select(x => (x.r.NameId, x.r.Tag)).ToList();
	}
}
