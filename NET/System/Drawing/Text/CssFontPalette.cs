// Copyright (c) Ice Tea Group LLC.

using System.Collections.ObjectModel;
using System.Drawing.Engine.Text.OpenType;

namespace System.Drawing.Text;

/// <summary>
/// The CSS <c>font-palette</c> property: the CPAL palette color fonts (COLR) are drawn with, and the colors replaced
/// (<c>@font-palette-values</c> <c>base-palette</c> and <c>override-colors</c>).
/// </summary>
/// <remarks>Immutable; the predefined instances and those of <see cref="FromPalette"/> can be shared.</remarks>
public sealed class CssFontPalette
{
	// Declared first: the predefined palettes below use it.
	private static readonly IReadOnlyDictionary<int, Color> Empty = new ReadOnlyDictionary<int, Color>(new Dictionary<int, Color>());

	private CssFontPalette(FontPaletteKind kind, int index, IReadOnlyDictionary<int, Color> overrides)
	{
		this.Selection = FontPaletteSelection.Create(kind, index, overrides.Select(o => (o.Key, unchecked((uint)o.Value.ToArgb()))));
		this.BasePalette = kind == FontPaletteKind.Index ? index : 0;
		this.OverrideColors = overrides;
	}

	/// <summary>Gets <c>normal</c>: the first palette of the font.</summary>
	public static CssFontPalette Normal { get; } = new(FontPaletteKind.Normal, 0, Empty);

	/// <summary>Gets <c>light</c>: the first palette the font marks for a light background, else the first palette.</summary>
	public static CssFontPalette Light { get; } = new(FontPaletteKind.Light, 0, Empty);

	/// <summary>Gets <c>dark</c>: the first palette the font marks for a dark background, else the first palette.</summary>
	public static CssFontPalette Dark { get; } = new(FontPaletteKind.Dark, 0, Empty);

	/// <summary>Gets the index of the base palette (0 for <see cref="Normal"/>, <see cref="Light"/> and <see cref="Dark"/>).</summary>
	public int BasePalette { get; }

	/// <summary>Gets the palette entries replaced, by entry index.</summary>
	public IReadOnlyDictionary<int, Color> OverrideColors { get; }

	/// <summary>Gets the engine selection.</summary>
	internal FontPaletteSelection Selection { get; }

	/// <summary>
	/// Returns a palette by index (<c>base-palette</c>; an index the font does not have selects its first palette), with
	/// entries replaced (<c>override-colors</c>; entries the palette does not have are ignored).
	/// </summary>
	/// <param name="basePalette">The index of the palette.</param>
	/// <param name="overrideColors">The replaced entries by index, or null.</param>
	/// <returns>The palette.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="basePalette"/> is negative.</exception>
	public static CssFontPalette FromPalette(int basePalette, IReadOnlyDictionary<int, Color>? overrideColors = null)
	{
		Arguments.ThrowIfNegative(basePalette);
		var copy = new Dictionary<int, Color>();
		foreach (KeyValuePair<int, Color> o in overrideColors ?? Empty)
		{
			if (o.Key >= 0)
			{
				copy[o.Key] = o.Value;
			}
		}

		return new CssFontPalette(FontPaletteKind.Index, basePalette, new ReadOnlyDictionary<int, Color>(copy));
	}

	/// <inheritdoc/>
	public override string ToString() => this.Selection.Key;
}
