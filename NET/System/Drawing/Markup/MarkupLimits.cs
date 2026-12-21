// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Markup;

/// <summary>
/// The limits that keep the time, memory and stack a hostile text can take in proportion to its length. What goes over
/// a limit is still shown, with less structure.
/// </summary>
internal static class MarkupLimits
{
	/// <summary>The most nested HTML elements: the content of deeper ones goes in the deepest one allowed.</summary>
	public const int MaxDepth = 100;

	/// <summary>The most HTML elements: the tags after them are ignored.</summary>
	public const int MaxElements = 200_000;

	/// <summary>The most columns of a table: the cells after them are not shown.</summary>
	public const int MaxColumns = 500;

	/// <summary>The largest length in CSS pixels (margins, widths, font sizes and others).</summary>
	public const float MaxLength = 1_000_000F;

	/// <summary>The largest font size in CSS pixels.</summary>
	public const float MaxFontSize = 2_000F;

	/// <summary>The most measured texts a font keeps.</summary>
	public const int MaxCachedWidths = 50_000;
}
