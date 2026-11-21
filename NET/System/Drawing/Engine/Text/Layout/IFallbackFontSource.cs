// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// Supplies the faces that the layout tries, in order, for characters the font of the text does not have (GDI+
/// font fallback).
/// </summary>
internal interface IFallbackFontSource
{
	/// <summary>
	/// Returns the fallback chain for <paramref name="text"/> drawn with <paramref name="primary"/>. Like GDI+, the
	/// chain depends on the scripts in the text, not on which characters are missing.
	/// </summary>
	/// <param name="text">The whole text being laid out.</param>
	/// <param name="primary">The face of the font, excluded from the chain.</param>
	/// <param name="chromiumWindows">
	/// Whether the fonts Chromium on Windows falls back to come first (the CSS layout with the Windows platform).
	/// </param>
	/// <returns>The faces to try in order.</returns>
	IReadOnlyList<LayoutFace> GetFallbackChain(ReadOnlySpan<char> text, LayoutFace primary, bool chromiumWindows = false);

	/// <summary>
	/// Returns the installed color emoji faces, in order of preference: the CSS layout tries them before the fallback
	/// chain for emoji presentation sequences that <paramref name="primary"/> does not have.
	/// </summary>
	/// <param name="primary">The face of the font, excluded from the list.</param>
	/// <returns>The faces to try in order.</returns>
	IReadOnlyList<LayoutFace> GetEmojiFaces(LayoutFace primary);
}
