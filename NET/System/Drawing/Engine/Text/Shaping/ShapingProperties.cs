// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Unicode;
using System.Globalization;

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>The character properties the shapers use (generated range tables plus derivation rules of the UCD).</summary>
internal static class ShapingProperties
{
	/// <summary>The dotted circle inserted as the base of broken clusters.</summary>
	public const int DottedCircle = 0x25CC;

	/// <summary>Zero width non-joiner.</summary>
	public const int Zwnj = 0x200C;

	/// <summary>Zero width joiner.</summary>
	public const int Zwj = 0x200D;

	/// <summary>
	/// Returns the Joining_Type of <paramref name="cp"/>: the explicit value of ArabicShaping.txt; else Transparent for
	/// the general categories Mn, Me and Cf; else Non_Joining (the derivation rule stated in ArabicShaping.txt).
	/// </summary>
	public static JoiningType GetJoiningType(int cp)
	{
		int v = Find(ShapingTables.Joining, cp);
		if (v >= 0)
		{
			return (JoiningType)v;
		}

		if (cp < 0x300)
		{
			return JoiningType.NonJoining;
		}

		UnicodeCategory gc = UnicodeProperties.GetGeneralCategory(cp);
		return gc is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format
			? JoiningType.Transparent
			: JoiningType.NonJoining;
	}

	/// <summary>Returns the Indic_Syllabic_Category of <paramref name="cp"/>.</summary>
	public static IndicSyllabicCategory GetSyllabicCategory(int cp)
	{
		int v = Find(ShapingTables.Syllabic, cp);
		return v < 0 ? IndicSyllabicCategory.Other : (IndicSyllabicCategory)v;
	}

	/// <summary>Returns the Indic_Positional_Category of <paramref name="cp"/>.</summary>
	public static IndicPositionalCategory GetPositionalCategory(int cp)
	{
		int v = Find(ShapingTables.Positional, cp);
		return v < 0 ? IndicPositionalCategory.None : (IndicPositionalCategory)v;
	}

	/// <summary>Returns whether <paramref name="cp"/> is a nonspacing or enclosing mark.</summary>
	public static bool IsMark(int cp)
	{
		if (cp < 0x300)
		{
			return false;
		}

		UnicodeCategory gc = UnicodeProperties.GetGeneralCategory(cp);
		return gc is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark;
	}

	/// <summary>
	/// Returns whether <paramref name="cp"/> is a default ignorable character that the layout does not draw (format
	/// controls such as ZWJ, ZWNJ, the bidi controls, variation selectors), as the shapers keep them in the buffer.
	/// </summary>
	public static bool IsDefaultIgnorable(int cp)
		=> cp is 0xAD or 0x34F or 0x61C or 0x180E or (>= 0x200B and <= 0x200F) or (>= 0x202A and <= 0x202E)
			or (>= 0x2060 and <= 0x206F) or 0xFEFF or (>= 0xFE00 and <= 0xFE0F) or (>= 0x180B and <= 0x180F)
			or (>= 0xE0000 and <= 0xE0FFF) or (>= 0x1BCA0 and <= 0x1BCA3);

	private static int Find(ReadOnlySpan<uint> ranges, int cp)
	{
		int lo = 0, hi = (ranges.Length / 2) - 1;
		while (lo <= hi)
		{
			int mid = (lo + hi) >> 1;
			uint first = ranges[2 * mid] >> 8;
			if ((uint)cp < first)
			{
				hi = mid - 1;
			}
			else if ((uint)cp > ranges[(2 * mid) + 1])
			{
				lo = mid + 1;
			}
			else
			{
				return (int)(ranges[2 * mid] & 0xFF);
			}
		}

		return -1;
	}
}
