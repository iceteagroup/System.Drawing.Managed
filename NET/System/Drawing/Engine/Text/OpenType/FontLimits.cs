// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// Hard limits applied while parsing untrusted font data. Fonts outside these limits are rejected with
/// <see cref="InvalidDataException"/> (or the offending glyph is treated as empty), never with an unbounded allocation,
/// a deep recursion or an endless loop.
/// </summary>
internal static class FontLimits
{
	/// <summary>Largest font file accepted (sfnt, collection or the decoded size of a WOFF/WOFF2 file).</summary>
	public const int MaxFontFileSize = 256 * 1024 * 1024;

	/// <summary>Largest number of table records in one sfnt table directory.</summary>
	public const int MaxTables = 1024;

	/// <summary>Largest number of faces in a TrueType/OpenType collection.</summary>
	public const int MaxCollectionFaces = 1024;

	/// <summary>Largest nesting depth of composite (TrueType) glyphs. The deepest real fonts use 3-4 levels.</summary>
	public const int MaxCompositeDepth = 16;

	/// <summary>Largest number of points produced by one glyph, composites included.</summary>
	public const int MaxGlyphPoints = 65536;

	/// <summary>Largest number of components of one composite glyph, all levels together.</summary>
	public const int MaxCompositeComponents = 4096;

	/// <summary>Largest nesting depth of charstring subroutine calls (Type 2 charstrings allow 10).</summary>
	public const int MaxSubrDepth = 10;

	/// <summary>Argument stack size of Type 2 charstrings (CFF).</summary>
	public const int CffStackSize = 48;

	/// <summary>Argument stack size of CFF2 charstrings.</summary>
	public const int Cff2StackSize = 513;

	/// <summary>Largest number of operators and operands interpreted for one charstring, subroutines included.</summary>
	public const int MaxCharstringOperations = 200_000;

	/// <summary>Largest number of path segments produced by one glyph.</summary>
	public const int MaxGlyphSegments = 200_000;

	/// <summary>Largest number of GSUB/GPOS lookups examined for one query.</summary>
	public const int MaxLookups = 4096;

	/// <summary>Largest number of subtables read from one GSUB/GPOS lookup.</summary>
	public const int MaxLookupSubtables = 8192;

	/// <summary>
	/// Largest number of layout table steps (feature lookup indices, subtables, ligatures, components) examined by one
	/// GSUB/GPOS query or feature lookup enumeration.
	/// </summary>
	public const int MaxLayoutOperations = 100_000;

	/// <summary>Largest number of name records parsed from a <c>name</c> table.</summary>
	public const int MaxNameRecords = 65535;

	/// <summary>Largest depth of nested <c>&lt;include&gt;</c> elements followed in fontconfig files.</summary>
	public const int MaxFontConfigIncludeDepth = 8;

	/// <summary>Largest directory depth scanned below a font directory.</summary>
	public const int MaxFontDirectoryDepth = 12;

	/// <summary>Largest number of font files indexed from the system font directories.</summary>
	public const int MaxIndexedFiles = 100_000;
}
