// Copyright (c) Ice Tea Group LLC.

using System.Collections.Concurrent;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.OpenType.Hinting;

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// A font face as the layout uses it: the parsed face plus the styles GDI+ simulates because the family has no
/// face for them.
/// </summary>
internal sealed class LayoutFace
{
	/// <summary>Whether each glyph has an outline (see <see cref="GetBoldUnits"/>), filled in as glyphs are asked for.</summary>
	private byte[]? ink;

	/// <summary>The sizes of the monochrome and grayscale bitmap strikes (see <see cref="HasBitmapStrike"/>).</summary>
	private int[]? strikeSizes;

	/// <summary>The GDI-compatible advances already computed, by size (high 32 bits) and glyph.</summary>
	private ConcurrentDictionary<long, int>? gdiAdvances;

	/// <summary>Initializes a new instance of the <see cref="LayoutFace"/> class.</summary>
	/// <param name="face">The parsed face.</param>
	/// <param name="simulateBold">Whether the glyph outlines are emboldened.</param>
	/// <param name="simulateItalic">Whether the glyph outlines are slanted.</param>
	public LayoutFace(OpenTypeFace face, bool simulateBold, bool simulateItalic)
	{
		Arguments.ThrowIfNull(face);
		this.Face = face;
		this.SimulateBold = simulateBold;
		this.SimulateItalic = simulateItalic;
		this.Metrics = face.Metrics;
		this.UnitsPerEm = Math.Max(1, face.UnitsPerEm);
	}

	/// <summary>Gets the parsed face.</summary>
	public OpenTypeFace Face { get; }

	/// <summary>Gets a value indicating whether bold is simulated.</summary>
	public bool SimulateBold { get; }

	/// <summary>Gets a value indicating whether italic is simulated.</summary>
	public bool SimulateItalic { get; }

	/// <summary>
	/// Returns whether <paramref name="glyph"/> is a color glyph: a layered glyph (<c>COLR</c>) or a color bitmap
	/// (<c>CBDT</c>, <c>sbix</c>). Hosts that place glyphs themselves draw such glyphs with
	/// <see cref="ColorGlyphRenderer.Draw"/> instead of filling their outline.
	/// </summary>
	/// <param name="glyph">The glyph.</param>
	/// <returns>True when it is.</returns>
	public bool IsColorGlyph(int glyph) => ColorGlyphRenderer.IsColorGlyph(this, glyph);

	/// <summary>Gets the GDI metrics of the face.</summary>
	public GdiFontMetrics Metrics { get; }

	/// <summary>Gets the units per em (at least 1).</summary>
	public int UnitsPerEm { get; }

	/// <summary>
	/// Gets a value indicating whether the face is monospaced: post <c>isFixedPitch</c>, or the PANOSE proportion of a
	/// Latin text face is monospaced.
	/// </summary>
	public bool IsFixedPitch => this.Face.Post is { IsFixedPitch: true } || (this.Face.Os2 is { } os2 && os2.Panose[0] == 2 && os2.Panose[3] == 9);

	/// <summary>Returns the glyph of a code point, 0 when the face does not have it.</summary>
	/// <param name="codePoint">The code point.</param>
	/// <returns>The glyph index.</returns>
	public int GetGlyph(int codePoint) => this.Face.GetGlyphIndex(codePoint);

	/// <summary>
	/// Returns the font units simulated bold adds to the advance of <paramref name="glyph"/>: 1/50 em rounded to whole
	/// units for glyphs with an outline, 0 for empty glyphs (the space) and when bold is not simulated.
	/// </summary>
	/// <param name="glyph">The glyph index.</param>
	/// <returns>The extra advance in font units.</returns>
	// GDI+ parity: MeasureString of fonts without a bold face (Windows Server 2025): every character but the space is
	// 41/2048 em wider in Bold (Microsoft Sans Serif, Lucida Console, Franklin Gothic Medium, Sylfaen, Segoe UI Symbol)
	// and 5/256 em wider (MS PGothic, SimSun), under every text rendering hint and size from 8 to 16 pt.
	public int GetBoldUnits(int glyph)
	{
		if (!this.SimulateBold || (uint)glyph >= (uint)this.Face.GlyphCount)
		{
			return 0;
		}

		// 0 = not known yet, 1 = empty, 2 = has an outline.
		byte[] known = this.ink ??= new byte[this.Face.GlyphCount];
		if (known[glyph] == 0)
		{
			known[glyph] = this.Face.GetGlyphBounds(glyph) is { Width: 0, Height: 0 } ? (byte)1 : (byte)2;
		}

		return known[glyph] == 2 ? (int)Math.Round(this.UnitsPerEm / 50.0, MidpointRounding.AwayFromZero) : 0;
	}

	/// <summary>
	/// Returns whether Chromium on Windows takes the face for a bitmap font at <paramref name="pixelsPerEm"/>: it has a
	/// monochrome or grayscale strike (<c>EBLC</c>) of that size, square and of at least four glyphs,
	/// and is not one of the families Chromium never uses the embedded bitmaps of (Calibri and Courier New).
	/// </summary>
	/// <param name="pixelsPerEm">The size in whole pixels per em.</param>
	/// <returns>True when a strike of that size counts.</returns>
	/// <remarks>Monochrome strikes only; color glyphs: <see cref="IsColorGlyph"/>.</remarks>
	// Chromium parity (153, Windows Server 2025): Calibri and Courier New, which have strikes, measure fractional
	// advances at every size (Courier New 12 px digits 72.016, not 70); Cambria at 19 px too, whose strike of that size
	// holds a few glyphs only.
	public bool HasBitmapStrike(int pixelsPerEm)
	{
		int[] sizes = this.strikeSizes ??= this.GetBitmapStrikeSizes();
		return Array.IndexOf(sizes, pixelsPerEm) >= 0;
	}

	/// <summary>Returns the sizes of the strikes <see cref="HasBitmapStrike"/> counts.</summary>
	private int[] GetBitmapStrikeSizes()
	{
		string family = this.Face.FamilyName;
		bool blocked = family.Equals("Calibri", StringComparison.OrdinalIgnoreCase) || family.Equals("Courier New", StringComparison.OrdinalIgnoreCase);
		if (blocked || this.Face.Bitmaps is not { HasMonochrome: true } bitmaps)
		{
			return [];
		}

		var sizes = new List<int>();
		foreach (BitmapStrike strike in bitmaps.Strikes)
		{
			if (!strike.IsColor && strike.PixelsPerEmX == strike.PixelsPerEmY && strike.EndGlyph >= strike.StartGlyph + 3 && !sizes.Contains(strike.PixelsPerEmY))
			{
				sizes.Add(strike.PixelsPerEmY);
			}
		}

		return sizes.ToArray();
	}

	/// <summary>
	/// Returns the advance of <paramref name="glyph"/> in whole pixels as GDI measures it at <paramref name="pixelsPerEm"/>:
	/// the advance of its bitmap in the strike of that size, else its hinted advance, else its rounded linear advance.
	/// </summary>
	/// <param name="glyph">The glyph index.</param>
	/// <param name="pixelsPerEm">The size in whole pixels per em.</param>
	/// <returns>The advance in pixels.</returns>
	public int GetGdiAdvance(int glyph, int pixelsPerEm)
	{
		ConcurrentDictionary<long, int> cache = this.gdiAdvances ??= new ConcurrentDictionary<long, int>();
		long key = ((long)pixelsPerEm << 32) | (uint)glyph;
		if (cache.TryGetValue(key, out int advance))
		{
			return advance;
		}

		advance = -1;
		if (this.Face.Bitmaps is { HasMonochrome: true } bitmaps)
		{
			foreach (BitmapStrike strike in bitmaps.Strikes)
			{
				if (!strike.IsColor && strike.PixelsPerEmY == pixelsPerEm && bitmaps.Contains(glyph, strike)
					&& bitmaps.GetGlyph(glyph, strike) is { } bitmap)
				{
					advance = bitmap.Advance;
					break;
				}
			}
		}

		if (advance < 0 && this.Face.OutlineFormat == OutlineFormat.TrueType)
		{
			float hinted = GlyphOutlineCache.Shared.GetGridFitted(this.Face, glyph, pixelsPerEm, HintingMode.Monochrome).HintedAdvance;
			if (MathCompat.IsFinite(hinted))
			{
				advance = (int)MathF.Round(hinted);
			}
		}

		if (advance < 0)
		{
			advance = (int)MathF.Round(this.Face.GetAdvanceWidth(glyph) * (float)pixelsPerEm / this.UnitsPerEm);
		}

		cache.TryAdd(key, advance);
		return advance;
	}
}
