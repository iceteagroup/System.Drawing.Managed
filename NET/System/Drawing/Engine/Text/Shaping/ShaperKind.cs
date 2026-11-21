// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>The shaping model of a script.</summary>
internal enum ShaperKind : byte
{
	/// <summary>No shaping: the nominal glyphs (simple scripts without marks; GDI+ applies no optional features).</summary>
	None,

	/// <summary>The default shaper: <c>ccmp</c>, <c>locl</c>, <c>rlig</c>, GPOS mark attachment.</summary>
	Default,

	/// <summary>Cursive joining scripts (Arabic, Syriac, NKo, Mongolian, ...): joining forms from ArabicShaping.txt.</summary>
	Arabic,

	/// <summary>Hebrew: default shaping plus composition to presentation forms when the font has no mark positioning.</summary>
	Hebrew,

	/// <summary>The Indic scripts of the Microsoft Indic specification (Devanagari ... Malayalam) and Sinhala.</summary>
	Indic,

	/// <summary>The Universal Shaping Engine (other Brahmi-derived and complex scripts, Khmer and Myanmar).</summary>
	Universal,
}
