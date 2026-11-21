// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// One bitmap strike of a face: the bitmaps of its glyphs drawn for one size (pixels per em), from <c>EBLC</c>,
/// <c>CBLC</c> or <c>sbix</c>.
/// </summary>
internal sealed class BitmapStrike
{
	/// <summary>Initializes a new instance of the <see cref="BitmapStrike"/> class.</summary>
	/// <param name="source">The table the strike comes from.</param>
	/// <param name="index">The index of the strike in its table.</param>
	/// <param name="pixelsPerEmX">The horizontal pixels per em.</param>
	/// <param name="pixelsPerEmY">The vertical pixels per em.</param>
	/// <param name="bitDepth">The bits per pixel (1, 2, 4, 8; 32 for color strikes).</param>
	/// <param name="offset">The offset in the file of the strike's data (sbix strike, or the <c>BitmapSize</c> record).</param>
	internal BitmapStrike(BitmapStrikeSource source, int index, int pixelsPerEmX, int pixelsPerEmY, int bitDepth, int offset)
	{
		this.Source = source;
		this.Index = index;
		this.PixelsPerEmX = pixelsPerEmX;
		this.PixelsPerEmY = pixelsPerEmY;
		this.BitDepth = bitDepth;
		this.Offset = offset;
	}

	/// <summary>Gets the table the strike comes from.</summary>
	public BitmapStrikeSource Source { get; }

	/// <summary>Gets the index of the strike in its table.</summary>
	public int Index { get; }

	/// <summary>Gets the horizontal pixels per em.</summary>
	public int PixelsPerEmX { get; }

	/// <summary>Gets the vertical pixels per em (the size the strike is selected by).</summary>
	public int PixelsPerEmY { get; }

	/// <summary>Gets the bits per pixel: 1, 2, 4 or 8 for <c>EBDT</c> strikes, 32 for color strikes.</summary>
	public int BitDepth { get; }

	/// <summary>Gets a value indicating whether the strike holds color images (<c>CBDT</c> or <c>sbix</c>).</summary>
	public bool IsColor => this.Source != BitmapStrikeSource.Ebdt;

	/// <summary>Gets the first glyph of the strike (<c>EBLC</c>/<c>CBLC</c>; 0 for <c>sbix</c>).</summary>
	public int StartGlyph { get; init; }

	/// <summary>Gets the last glyph of the strike (<c>EBLC</c>/<c>CBLC</c>; the last glyph of the face for <c>sbix</c>).</summary>
	public int EndGlyph { get; init; }

	/// <summary>Gets the horizontal ascender of the strike in pixels (<c>EBLC</c>/<c>CBLC</c> line metrics; 0 for <c>sbix</c>).</summary>
	public int Ascender { get; init; }

	/// <summary>Gets the horizontal descender of the strike in pixels (negative below the baseline; 0 for <c>sbix</c>).</summary>
	public int Descender { get; init; }

	/// <summary>Gets the <c>BitmapSize</c> flags (1: horizontal small metrics, 2: vertical small metrics; <c>sbix</c>: 0).</summary>
	public int Flags { get; init; }

	/// <summary>Gets the pixels per inch the strike was designed for (<c>sbix</c>; 0 otherwise).</summary>
	public int PixelsPerInch { get; init; }

	/// <summary>Gets the offset in the file of the strike's data (the <c>sbix</c> strike or the <c>BitmapSize</c> record).</summary>
	internal int Offset { get; }

	/// <summary>Gets the offset in the file of the index subtable list (<c>EBLC</c>/<c>CBLC</c>).</summary>
	internal int IndexSubtableListOffset { get; init; }

	/// <summary>Gets the number of index subtables (<c>EBLC</c>/<c>CBLC</c>).</summary>
	internal int IndexSubtableCount { get; init; }

	/// <inheritdoc/>
	public override string ToString() => $"{this.Source} {this.PixelsPerEmX}x{this.PixelsPerEmY} ppem, {this.BitDepth} bpp";
}
