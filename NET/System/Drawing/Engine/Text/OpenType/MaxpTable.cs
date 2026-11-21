// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>The <c>maxp</c> table (version 0.5 for CFF, 1.0 for TrueType).</summary>
internal sealed class MaxpTable
{
	/// <summary>Gets the number of glyphs the font claims (never trusted alone; see <see cref="OpenTypeFace.GlyphCount"/>).</summary>
	public ushort NumGlyphs { get; private init; }

	/// <summary>Gets the largest number of points in a simple glyph (version 1.0 only, else 0).</summary>
	public ushort MaxPoints { get; private init; }

	/// <summary>Gets the largest number of contours in a simple glyph (version 1.0 only, else 0).</summary>
	public ushort MaxContours { get; private init; }

	/// <summary>Gets the largest component nesting depth (version 1.0 only, else 0).</summary>
	public ushort MaxComponentDepth { get; private init; }

	/// <summary>Gets the number of twilight zone points (version 1.0 only, else 0).</summary>
	public ushort MaxTwilightPoints { get; private init; }

	/// <summary>Gets the number of storage area locations (version 1.0 only, else 0).</summary>
	public ushort MaxStorage { get; private init; }

	/// <summary>Gets the number of function definitions (version 1.0 only, else 0).</summary>
	public ushort MaxFunctionDefs { get; private init; }

	/// <summary>Gets the number of instruction definitions (version 1.0 only, else 0).</summary>
	public ushort MaxInstructionDefs { get; private init; }

	/// <summary>Gets the largest interpreter stack depth (version 1.0 only, else 0).</summary>
	public ushort MaxStackElements { get; private init; }

	/// <summary>Parses the table.</summary>
	public static MaxpTable Parse(ReadOnlySpan<byte> data)
	{
		if (data.Length < 6)
		{
			throw BigEndian.Invalid("The maxp table is too short.");
		}

		bool v1 = BigEndian.U32(data, 0) == 0x00010000 && data.Length >= 32;
		return new MaxpTable
		{
			NumGlyphs = BigEndian.U16(data, 4),
			MaxPoints = v1 ? BigEndian.U16(data, 6) : (ushort)0,
			MaxContours = v1 ? BigEndian.U16(data, 8) : (ushort)0,
			MaxComponentDepth = v1 ? BigEndian.U16(data, 30) : (ushort)0,
			MaxTwilightPoints = v1 ? BigEndian.U16(data, 16) : (ushort)0,
			MaxStorage = v1 ? BigEndian.U16(data, 18) : (ushort)0,
			MaxFunctionDefs = v1 ? BigEndian.U16(data, 20) : (ushort)0,
			MaxInstructionDefs = v1 ? BigEndian.U16(data, 22) : (ushort)0,
			MaxStackElements = v1 ? BigEndian.U16(data, 24) : (ushort)0,
		};
	}
}
