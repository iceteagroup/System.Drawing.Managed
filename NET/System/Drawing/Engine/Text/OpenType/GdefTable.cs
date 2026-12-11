// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The <c>GDEF</c> table (OpenType 1.9 "GDEF - Glyph Definition Table"): glyph classes, mark attachment classes and
/// mark glyph sets, as the lookup flags of GSUB and GPOS use them. Attachment points, ligature carets and the item
/// variation store are not read.
/// </summary>
internal sealed class GdefTable
{
	/// <summary>Glyph class: no class (0).</summary>
	public const int ClassNone = 0;

	/// <summary>Glyph class: base glyph (1).</summary>
	public const int ClassBase = 1;

	/// <summary>Glyph class: ligature glyph (2).</summary>
	public const int ClassLigature = 2;

	/// <summary>Glyph class: mark glyph (3).</summary>
	public const int ClassMark = 3;

	/// <summary>Glyph class: component glyph (4).</summary>
	public const int ClassComponent = 4;

	private readonly FontBytes data;
	private readonly int glyphClassDef;
	private readonly int markAttachClassDef;
	private readonly int markGlyphSets;
	private readonly int markGlyphSetCount;

	/// <summary>Initializes a new instance of the <see cref="GdefTable"/> class.</summary>
	/// <remarks>Parses the header and validates the offsets of the class definitions and the mark glyph sets.</remarks>
	/// <param name="table">The table bytes (copied).</param>
	/// <exception cref="InvalidDataException">The table is malformed.</exception>
	public GdefTable(ReadOnlySpan<byte> table)
		: this(FontBytes.Copy(table))
	{
	}

	/// <summary>Initializes a new instance of the <see cref="GdefTable"/> class.</summary>
	/// <remarks>Parses the header and validates the offsets of the class definitions and the mark glyph sets.</remarks>
	/// <param name="table">The table bytes, which are kept (not copied).</param>
	/// <exception cref="InvalidDataException">The table is malformed.</exception>
	public GdefTable(FontBytes table)
	{
		this.data = table;
		ReadOnlySpan<byte> d = this.data;
		int major = BigEndian.U16(d, 0);
		int minor = BigEndian.U16(d, 2);
		if (major != 1)
		{
			throw BigEndian.Invalid("Unsupported GDEF version.");
		}

		this.glyphClassDef = Checked(d, BigEndian.U16(d, 4));
		this.markAttachClassDef = Checked(d, BigEndian.U16(d, 10));
		if (minor >= 2 && d.Length >= 14)
		{
			int sets = BigEndian.U16(d, 12);
			if (sets != 0 && BigEndian.InRange(d, sets, 4) && BigEndian.U16(d, sets) == 1)
			{
				this.markGlyphSets = sets;
				this.markGlyphSetCount = BigEndian.U16(d, sets + 2);
				if (!BigEndian.InRange(d, sets + 4, 4L * this.markGlyphSetCount))
				{
					this.markGlyphSetCount = 0;
				}
			}
		}
	}

	/// <summary>Gets a value indicating whether the table has a glyph class definition.</summary>
	public bool HasGlyphClasses => this.glyphClassDef != 0;

	/// <summary>Returns the glyph class of <paramref name="glyph"/> (<see cref="ClassNone"/> when unknown).</summary>
	/// <param name="glyph">The glyph.</param>
	/// <returns>The class 0-4.</returns>
	public int GetGlyphClass(int glyph)
	{
		if (this.glyphClassDef == 0)
		{
			return ClassNone;
		}

		try
		{
			int c = LayoutTable.ClassIndex(this.data, this.glyphClassDef, glyph);
			return c is >= 0 and <= 4 ? c : ClassNone;
		}
		catch (InvalidDataException)
		{
			return ClassNone;
		}
	}

	/// <summary>Returns the mark attachment class of <paramref name="glyph"/> (0 when none).</summary>
	/// <param name="glyph">The glyph.</param>
	/// <returns>The class.</returns>
	public int GetMarkAttachClass(int glyph)
	{
		if (this.markAttachClassDef == 0)
		{
			return 0;
		}

		try
		{
			return LayoutTable.ClassIndex(this.data, this.markAttachClassDef, glyph);
		}
		catch (InvalidDataException)
		{
			return 0;
		}
	}

	/// <summary>Returns whether <paramref name="glyph"/> is in mark glyph set <paramref name="set"/>.</summary>
	/// <param name="set">The set index.</param>
	/// <param name="glyph">The glyph.</param>
	/// <returns><see langword="true"/> when covered.</returns>
	public bool IsInMarkGlyphSet(int set, int glyph)
	{
		if ((uint)set >= (uint)this.markGlyphSetCount)
		{
			return false;
		}

		try
		{
			long coverage = this.markGlyphSets + (long)BigEndian.U32(this.data, this.markGlyphSets + 4 + (4 * set));
			return coverage <= int.MaxValue && LayoutTable.CoverageIndex(this.data, (int)coverage, glyph) >= 0;
		}
		catch (InvalidDataException)
		{
			return false;
		}
	}

	private static int Checked(ReadOnlySpan<byte> d, int offset) => offset != 0 && BigEndian.InRange(d, offset, 4) ? offset : 0;
}
