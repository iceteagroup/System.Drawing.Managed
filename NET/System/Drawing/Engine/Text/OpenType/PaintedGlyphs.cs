// Copyright (c) Ice Tea Group LLC.

using System.Collections.Concurrent;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The color glyphs of a face that are drawn rather than stored as images: <c>COLR</c> version 1 paint graphs
/// (<see cref="ColorPaintRenderer"/>) and <c>SVG</c> documents (<see cref="SvgGlyphTable"/>). A glyph is drawn into a
/// premultiplied ARGB image at the requested size, which the text pipeline places like a color bitmap glyph
/// (<see cref="BitmapGlyph"/>): as a color mask for upright text, else resampled.
/// </summary>
/// <remarks>
/// <para>A glyph with a paint graph is drawn from it, else from its SVG document; the version 0 layers
/// (<see cref="ColorLayerTable"/>) and the bitmaps (<see cref="BitmapStrikes"/>) of the face are used for the other
/// glyphs. GDI+ parity: GDI+ draws neither format (it fills the glyph's outline with the brush); browsers and
/// DirectWrite draw the colors, as here.</para>
/// <para>The images are cached per glyph and size (and text color, for the glyphs that take it), up to
/// <see cref="CacheBudget"/> bytes per face.</para>
/// </remarks>
internal sealed class PaintedGlyphs
{
	/// <summary>The bytes of images cached per face before the cache is emptied.</summary>
	internal const long CacheBudget = 8L << 20;

	/// <summary>The largest side of an image: larger glyphs are drawn smaller and scaled (the size of a glyph mask).</summary>
	internal const int MaxSide = 256;

	private readonly OpenTypeFace face;
	private readonly ConcurrentDictionary<(int Glyph, int Size, uint Foreground, int Palette), BitmapGlyph?> cache = new();
	private long cached;

	private PaintedGlyphs(OpenTypeFace face, ColorPaintTable? paints, SvgGlyphTable? svg)
	{
		this.face = face;
		this.Paints = paints;
		this.Svg = svg;
	}

	/// <summary>Gets the COLR version 1 paint graphs, or null.</summary>
	public ColorPaintTable? Paints { get; }

	/// <summary>Gets the SVG documents, or null.</summary>
	public SvgGlyphTable? Svg { get; }

	/// <summary>Returns the painted glyphs of a face, or null when it has no COLR version 1 graphs and no SVG documents.</summary>
	/// <param name="face">The face.</param>
	/// <param name="colr">The COLR table, or empty.</param>
	/// <param name="cpal">The CPAL table, or empty.</param>
	/// <param name="svg">The SVG table, or empty.</param>
	/// <returns>The painted glyphs, or null.</returns>
	public static PaintedGlyphs? Create(OpenTypeFace face, ReadOnlyMemory<byte> colr, ReadOnlySpan<byte> cpal, ReadOnlyMemory<byte> svg)
	{
		ColorPaintTable? paints = colr.IsEmpty ? null : ColorPaintTable.Create(colr, cpal, face.GlyphCount);
		SvgGlyphTable? documents = null;
		if (!svg.IsEmpty)
		{
			try
			{
				documents = SvgGlyphTable.Create(svg, face.GlyphCount);
			}
			catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentOutOfRangeException)
			{
				documents = null;
			}
		}

		return paints is null && documents is null ? null : new PaintedGlyphs(face, paints, documents);
	}

	/// <summary>Returns whether <paramref name="glyph"/> has a paint graph or an SVG document.</summary>
	/// <param name="glyph">The glyph.</param>
	/// <returns>True when it has.</returns>
	public bool Contains(int glyph) => this.Paints?.Contains(glyph) == true || this.Svg?.Contains(glyph) == true;

	/// <summary>Returns whether the image of <paramref name="glyph"/> depends on the text color.</summary>
	/// <param name="glyph">The glyph.</param>
	/// <returns>True when it does.</returns>
	public bool UsesForeground(int glyph)
		=> this.Paints?.Contains(glyph) == true ? this.Paints.UsesForeground(glyph) : this.Svg?.UsesForeground(glyph) == true;

	/// <summary>
	/// Returns the image of <paramref name="glyph"/> drawn at <paramref name="pixelsPerEm"/> (cached), or null when it
	/// has none or draws nothing (the glyph is then drawn from its outline).
	/// </summary>
	/// <param name="glyph">The glyph.</param>
	/// <param name="pixelsPerEm">The size.</param>
	/// <param name="foreground">The straight ARGB text color (its alpha is ignored: the text pipeline applies it).</param>
	/// <returns>The image, or null.</returns>
	public BitmapGlyph? GetGlyph(int glyph, float pixelsPerEm, uint foreground) => this.GetGlyph(glyph, pixelsPerEm, foreground, null);

	/// <summary>
	/// Returns the image of <paramref name="glyph"/> drawn at <paramref name="pixelsPerEm"/> with the colors of a
	/// palette selection (COLR version 1 graphs; SVG documents have their own colors), cached, or null.
	/// </summary>
	/// <param name="glyph">The glyph.</param>
	/// <param name="pixelsPerEm">The size.</param>
	/// <param name="foreground">The straight ARGB text color.</param>
	/// <param name="palette">The palette selection (CSS <c>font-palette</c>), or null for the default.</param>
	/// <returns>The image, or null.</returns>
	public BitmapGlyph? GetGlyph(int glyph, float pixelsPerEm, uint foreground, FontPaletteSelection? palette)
	{
		if (!(pixelsPerEm > 0) || !MathCompat.IsFinite(pixelsPerEm) || !this.Contains(glyph))
		{
			return null;
		}

		// Sizes in 1/64 pixel; the text color only for the glyphs that take it.
		int size = (int)Math.Min(MathF.Round(pixelsPerEm * 64F), int.MaxValue);
		uint color = this.UsesForeground(glyph) ? foreground | 0xFF000000u : 0u;
		uint[]? colors = this.Paints?.Contains(glyph) == true ? palette?.Resolve(this.face) : null;
		var key = (glyph, size, color, colors is null ? 0 : palette!.Id);
		if (this.cache.TryGetValue(key, out BitmapGlyph? image))
		{
			return image;
		}

		image = this.Render(glyph, size / 64F, color == 0 ? 0xFF000000u : color, colors);
		if (Interlocked.Add(ref this.cached, image?.EstimatedSize ?? 64) > CacheBudget)
		{
			this.cache.Clear();
			Interlocked.Exchange(ref this.cached, image?.EstimatedSize ?? 64);
		}

		return this.cache.GetOrAdd(key, image);
	}

	private BitmapGlyph? Render(int glyph, float pixelsPerEm, uint foreground, uint[]? palette)
	{
		if (this.Paints is { } paints && paints.Contains(glyph))
		{
			return ColorPaintRenderer.Render(this.face, paints, glyph, pixelsPerEm, foreground, MaxSide, palette);
		}

		return this.Svg?.Render(this.face, glyph, pixelsPerEm, foreground, MaxSide);
	}
}
