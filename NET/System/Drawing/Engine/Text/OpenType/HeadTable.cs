// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>The <c>head</c> table (OpenType 1.9 "head — Font Header Table").</summary>
internal sealed class HeadTable
{
	/// <summary>The value of <c>magicNumber</c>.</summary>
	public const uint Magic = 0x5F0F3CF5;

	/// <summary>Gets the font revision.</summary>
	public float FontRevision { get; private init; }

	/// <summary>Gets a value indicating whether the magic number is correct (not enforced, like GDI).</summary>
	public bool HasValidMagic { get; private init; }

	/// <summary>Gets the flags.</summary>
	public ushort Flags { get; private init; }

	/// <summary>Gets the units per em (validated to 16..16384, the OpenType range, widened to 1..16384).</summary>
	public int UnitsPerEm { get; private init; }

	/// <summary>Gets the font bounding box minimum x.</summary>
	public short XMin { get; private init; }

	/// <summary>Gets the font bounding box minimum y.</summary>
	public short YMin { get; private init; }

	/// <summary>Gets the font bounding box maximum x.</summary>
	public short XMax { get; private init; }

	/// <summary>Gets the font bounding box maximum y.</summary>
	public short YMax { get; private init; }

	/// <summary>Gets <c>macStyle</c> (bit 0 bold, bit 1 italic, ...).</summary>
	public ushort MacStyle { get; private init; }

	/// <summary>Gets the smallest readable size in pixels.</summary>
	public ushort LowestRecPpem { get; private init; }

	/// <summary>Gets <c>indexToLocFormat</c> (0 short offsets, 1 long offsets).</summary>
	public short IndexToLocFormat { get; private init; }

	/// <summary>Parses the table.</summary>
	public static HeadTable Parse(ReadOnlySpan<byte> data)
	{
		if (data.Length < 54)
		{
			throw BigEndian.Invalid("The head table is too short.");
		}

		int upem = BigEndian.U16(data, 18);
		if (upem is < 1 or > 16384)
		{
			throw BigEndian.Invalid("Invalid unitsPerEm.");
		}

		return new HeadTable
		{
			FontRevision = BigEndian.Fixed(data, 4),
			HasValidMagic = BigEndian.U32(data, 12) == Magic,
			Flags = BigEndian.U16(data, 16),
			UnitsPerEm = upem,
			XMin = BigEndian.I16(data, 36),
			YMin = BigEndian.I16(data, 38),
			XMax = BigEndian.I16(data, 40),
			YMax = BigEndian.I16(data, 42),
			MacStyle = BigEndian.U16(data, 44),
			LowestRecPpem = BigEndian.U16(data, 46),
			IndexToLocFormat = BigEndian.I16(data, 50),
		};
	}
}
