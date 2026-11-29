// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>Renders the glyphs of OpenType SVG documents (implemented by System.Drawing.Managed with its SVG renderer).</summary>
internal interface ISvgGlyphRenderer
{
	/// <summary>
	/// Prepares a document (plain or gzip-compressed) for rendering its glyphs, or returns null when it cannot be read.
	/// The bytes are those of the font file (mapped): they stay valid while the face is in use.
	/// </summary>
	/// <param name="document">The bytes.</param>
	/// <returns>The prepared document.</returns>
	object? Load(ReadOnlyMemory<byte> document);

	/// <summary>Returns whether the glyph of a prepared document uses the text color (currentColor, context-fill).</summary>
	/// <param name="document">The prepared document.</param>
	/// <param name="glyph">The glyph.</param>
	/// <returns>True when it does.</returns>
	bool UsesForeground(object document, int glyph);

	/// <summary>
	/// Draws the element <c>glyphN</c> of a prepared document into premultiplied ARGB pixels: a font unit (SVG user unit,
	/// or the em over the root's viewBox width) is <paramref name="scale"/> pixels, the glyph origin at
	/// (<paramref name="originX"/>, <paramref name="originY"/>), y down. Returns false when it has no such element.
	/// </summary>
	/// <param name="document">The prepared document.</param>
	/// <param name="glyph">The glyph.</param>
	/// <param name="unitsPerEm">The units per em of the face.</param>
	/// <param name="scale">Pixels per font unit.</param>
	/// <param name="originX">The glyph origin, in pixels.</param>
	/// <param name="originY">The glyph origin (baseline), in pixels.</param>
	/// <param name="foreground">The opaque text color (currentColor).</param>
	/// <param name="pixels">The pixels, width × height, transparent.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns>False when the document has no element for the glyph.</returns>
	bool Render(object document, int glyph, float unitsPerEm, float scale, float originX, float originY, uint foreground, uint[] pixels, int width, int height);
}
