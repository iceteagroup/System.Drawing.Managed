// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>
/// O(1) lookups of the Unicode character properties used by text layout, from the generated tables
/// (<see cref="UnicodeTables.UnicodeVersion"/>). Every method accepts any <see cref="int"/>: values outside
/// 0..10FFFF get the properties of an unassigned noncharacter. Lone surrogates have their own properties (Cs).
/// </summary>
internal static class UnicodeProperties
{
	/// <summary>Gets the General_Category, as the BCL <see cref="UnicodeCategory"/> (same 30 values).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static UnicodeCategory GetGeneralCategory(int codePoint) => (UnicodeCategory)(UnicodeTables.GetGcEaw(codePoint) & 0x1F);

	/// <summary>Gets the East_Asian_Width (UAX #11).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static EastAsianWidth GetEastAsianWidth(int codePoint) => (EastAsianWidth)(UnicodeTables.GetGcEaw(codePoint) >> 5);

	/// <summary>Gets the Bidi_Class (UAX #9).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static BidiClass GetBidiClass(int codePoint) => (BidiClass)(UnicodeTables.GetBidi(codePoint) & 0x1F);

	/// <summary>Gets the Bidi_Mirrored property (rule L4).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static bool IsBidiMirrored(int codePoint) => (UnicodeTables.GetBidi(codePoint) & 0x20) != 0;

	/// <summary>Gets the Bidi_Paired_Bracket_Type.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static BidiPairedBracketType GetBidiPairedBracketType(int codePoint) => (BidiPairedBracketType)(UnicodeTables.GetBidi(codePoint) >> 6);

	/// <summary>Gets the Bidi_Paired_Bracket (the other bracket of the pair), or the code point itself when it is not a bracket.</summary>
	public static int GetBidiPairedBracket(int codePoint)
	{
		return GetBidiPairedBracketType(codePoint) == BidiPairedBracketType.None ? codePoint : GetBidiMirroringGlyph(codePoint);
	}

	/// <summary>Gets the Bidi_Mirroring_Glyph, or the code point itself when it has none.</summary>
	public static int GetBidiMirroringGlyph(int codePoint)
	{
		return TryGetBidiMirroringGlyph(codePoint, out int glyph) ? glyph : codePoint;
	}

	/// <summary>Gets the Bidi_Mirroring_Glyph (BidiMirroring.txt) when the code point has one.</summary>
	public static bool TryGetBidiMirroringGlyph(int codePoint, out int glyph)
	{
		int index = UnicodeTables.GetMirror(codePoint);
		if (index == 0)
		{
			glyph = codePoint;
			return false;
		}

		glyph = codePoint + BinaryPrimitives.ReadInt32LittleEndian(UnicodeTables.MirrorDeltas.Slice(index * 4, 4));
		return true;
	}

	/// <summary>Gets the Line_Break class (UAX #14), unresolved (AI, SA, XX, ... are returned as such).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static LineBreakClass GetLineBreakClass(int codePoint) => (LineBreakClass)(UnicodeTables.GetLineBreak(codePoint) & 0x3F);

	/// <summary>Gets the Extended_Pictographic property (emoji-data.txt).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static bool IsExtendedPictographic(int codePoint) => (UnicodeTables.GetLineBreak(codePoint) & 0x80) != 0;

	/// <summary>Gets the Emoji_Presentation property (emoji-data.txt): the character is an emoji by default.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static bool IsEmojiPresentation(int codePoint) => (UnicodeTables.GetLineBreak(codePoint) & 0x40) != 0;

	/// <summary>Gets the Grapheme_Cluster_Break property (UAX #29).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static GraphemeClusterBreak GetGraphemeClusterBreak(int codePoint) => (GraphemeClusterBreak)(UnicodeTables.GetGrapheme(codePoint) & 0x0F);

	/// <summary>Gets the Indic_Conjunct_Break property (rule GB9c).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static IndicConjunctBreak GetIndicConjunctBreak(int codePoint) => (IndicConjunctBreak)((UnicodeTables.GetGrapheme(codePoint) >> 4) & 3);

	/// <summary>Gets the Word_Break property (UAX #29).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static WordBreakProperty GetWordBreak(int codePoint) => (WordBreakProperty)UnicodeTables.GetWordBreak(codePoint);

	/// <summary>Gets the Script property (UAX #24).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static UnicodeScript GetScript(int codePoint) => (UnicodeScript)UnicodeTables.GetScript(codePoint);

	/// <summary>
	/// Gets the Script_Extensions property: the scripts the character is used with. For characters without an explicit
	/// value this is the single <see cref="GetScript"/> value, as UAX #24 defines.
	/// </summary>
	public static ReadOnlySpan<UnicodeScript> GetScriptExtensions(int codePoint)
	{
		int set = UnicodeTables.GetScriptExtensionSet(codePoint);
		if (set == 0)
		{
			return MemoryMarshal.Cast<byte, UnicodeScript>(UnicodeTables.ScriptIdentity.Slice((int)GetScript(codePoint), 1));
		}

		ReadOnlySpan<byte> offsets = UnicodeTables.ScriptExtensionOffsets;
		int start = offsets[(set - 1) * 2] | (offsets[((set - 1) * 2) + 1] << 8);
		int end = offsets[set * 2] | (offsets[(set * 2) + 1] << 8);
		return MemoryMarshal.Cast<byte, UnicodeScript>(UnicodeTables.ScriptExtensionData.Slice(start, end - start));
	}

	/// <summary>Gets whether <paramref name="script"/> is in the Script_Extensions of the code point.</summary>
	public static bool HasScriptExtension(int codePoint, UnicodeScript script)
	{
		return MemoryMarshal.Cast<UnicodeScript, byte>(GetScriptExtensions(codePoint)).IndexOf((byte)script) >= 0;
	}

	/// <summary>Gets the ISO 15924 code of a script (for example "Latn"), or "Zzzz" for an unknown value.</summary>
	public static string GetScriptCode(UnicodeScript script)
	{
		int i = (int)script * 4;
		return i + 4 <= UnicodeTables.ScriptCodes.Length ? UnicodeTables.ScriptCodes.Substring(i, 4) : "Zzzz";
	}

	/// <summary>Gets the script with the given ISO 15924 code (case-insensitive), or <see cref="UnicodeScript.Unknown"/>.</summary>
	public static UnicodeScript GetScriptFromCode(ReadOnlySpan<char> code)
	{
		if (code.Length == 4)
		{
			string codes = UnicodeTables.ScriptCodes;
			for (int i = 0; i + 4 <= codes.Length; i += 4)
			{
				if (codes.AsSpan(i, 4).Equals(code, StringComparison.OrdinalIgnoreCase))
				{
					return (UnicodeScript)(i / 4);
				}
			}
		}

		return UnicodeScript.Unknown;
	}

	/// <summary>
	/// Decodes the code point that starts at <paramref name="index"/> in UTF-16 text. A lone surrogate is returned as
	/// its own value (General_Category Cs), with length 1.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static int DecodeAt(ReadOnlySpan<char> text, int index, out int length)
	{
		char c = text[index];
		if (char.IsHighSurrogate(c) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
		{
			length = 2;
			return char.ConvertToUtf32(c, text[index + 1]);
		}

		length = 1;
		return c;
	}

	/// <summary>Decodes the code point that ends just before <paramref name="index"/> in UTF-16 text.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static int DecodeBefore(ReadOnlySpan<char> text, int index, out int length)
	{
		char c = text[index - 1];
		if (char.IsLowSurrogate(c) && index >= 2 && char.IsHighSurrogate(text[index - 2]))
		{
			length = 2;
			return char.ConvertToUtf32(text[index - 2], c);
		}

		length = 1;
		return c;
	}
}
