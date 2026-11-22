// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The <c>fvar</c> table: the axes and named instances of a variable font. An instance (<see cref="FontVariation"/>)
/// varies TrueType outlines with gvar (and hinting with cvar), CFF2 outlines with the blend deltas of the charstrings,
/// advances with HVAR (or gvar's phantom points) and the font metrics with MVAR; the named instances are listed as faces.
/// </summary>
internal sealed class FvarTable
{
	/// <summary>Gets the axes.</summary>
	public IReadOnlyList<VariationAxis> Axes { get; private init; } = [];

	/// <summary>Gets the named instances.</summary>
	public IReadOnlyList<NamedInstance> Instances { get; private init; } = [];

	/// <summary>Parses the table.</summary>
	public static FvarTable Parse(ReadOnlySpan<byte> data)
	{
		int axesOffset = BigEndian.U16(data, 4);
		int axisCount = BigEndian.U16(data, 8);
		int axisSize = BigEndian.U16(data, 10);
		int instanceCount = BigEndian.U16(data, 12);
		int instanceSize = BigEndian.U16(data, 14);
		if (axisSize < 20 || (instanceCount > 0 && instanceSize < 4 + (4 * axisCount)))
		{
			throw BigEndian.Invalid("Invalid fvar record sizes.");
		}

		var axes = new VariationAxis[Math.Min(axisCount, Math.Max(0, (data.Length - axesOffset) / axisSize))];
		for (int i = 0; i < axes.Length; i++)
		{
			int o = axesOffset + (i * axisSize);
			axes[i] = new VariationAxis(
				BigEndian.U32(data, o),
				BigEndian.Fixed(data, o + 4),
				BigEndian.Fixed(data, o + 8),
				BigEndian.Fixed(data, o + 12),
				BigEndian.U16(data, o + 16),
				BigEndian.U16(data, o + 18));
		}

		int instancesOffset = axesOffset + (axisCount * axisSize);
		var instances = new List<NamedInstance>();
		for (int i = 0; i < instanceCount; i++)
		{
			int o = instancesOffset + (i * instanceSize);
			if (!BigEndian.InRange(data, o, instanceSize))
			{
				break;
			}

			var coords = new float[axisCount];
			for (int a = 0; a < axisCount; a++)
			{
				coords[a] = BigEndian.Fixed(data, o + 4 + (4 * a));
			}

			ushort ps = instanceSize >= 6 + (4 * axisCount) ? BigEndian.U16(data, o + 4 + (4 * axisCount)) : (ushort)0xFFFF;
			instances.Add(new NamedInstance(BigEndian.U16(data, o), ps, coords));
		}

		return new FvarTable { Axes = axes, Instances = instances };
	}
}
