// Copyright (c) Ice Tea Group LLC.

using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The CPAL palette the color glyphs are drawn with (CSS <c>font-palette</c>): the first palette (<c>normal</c>), the
/// first palette for a light or a dark background (<c>light</c>, <c>dark</c>: the CPAL version 1 palette types, else
/// the first palette), or a palette by index, with entries replaced (<c>@font-palette-values</c>
/// <c>base-palette</c> and <c>override-colors</c>).
/// </summary>
/// <remarks>Instances are interned by value (<see cref="Create"/>); the resolved palettes are cached per face.</remarks>
internal sealed class FontPaletteSelection
{
	private static readonly ConcurrentDictionary<string, FontPaletteSelection> Interned = new(StringComparer.Ordinal);
	private static readonly ConditionalWeakTable<OpenTypeFace, ConcurrentDictionary<FontPaletteSelection, uint[]>> Palettes = new();
	private static int nextId;

	private FontPaletteSelection(FontPaletteKind kind, int index, (int Index, uint Color)[] overrides, string key)
	{
		this.Kind = kind;
		this.Index = index;
		this.Overrides = overrides;
		this.Key = key;
		this.Id = Interlocked.Increment(ref nextId);
	}

	/// <summary>Gets how the base palette is chosen.</summary>
	public FontPaletteKind Kind { get; }

	/// <summary>Gets the index of the base palette (<see cref="FontPaletteKind.Index"/>).</summary>
	public int Index { get; }

	/// <summary>Gets the entries replaced (palette entry, straight ARGB color), in entry order.</summary>
	public (int Index, uint Color)[] Overrides { get; }

	/// <summary>Gets the identity of the selection (equal selections have the same id).</summary>
	public int Id { get; }

	/// <summary>Gets the normalized text of the selection.</summary>
	public string Key { get; }

	/// <summary>Gets a value indicating whether the selection is the default (the first palette, no overrides).</summary>
	public bool IsDefault => this.Kind == FontPaletteKind.Normal && this.Overrides.Length == 0;

	/// <summary>Returns the interned selection.</summary>
	/// <param name="kind">How the base palette is chosen.</param>
	/// <param name="index">The base palette (<see cref="FontPaletteKind.Index"/>).</param>
	/// <param name="overrides">The entries replaced, or null.</param>
	/// <returns>The selection.</returns>
	public static FontPaletteSelection Create(FontPaletteKind kind, int index, IEnumerable<(int Index, uint Color)>? overrides)
	{
		(int, uint)[] o = (overrides ?? []).GroupBy(x => x.Index).Select(g => g.Last()).Where(x => x.Index >= 0).OrderBy(x => x.Index).ToArray();
		string key = kind + ":" + (kind == FontPaletteKind.Index ? index : 0).ToString(CultureInfo.InvariantCulture) + ":"
			+ string.Join(",", o.Select(x => x.Item1.ToString(CultureInfo.InvariantCulture) + "=" + x.Item2.ToString("X8", CultureInfo.InvariantCulture)));
		return Interned.GetOrAdd(key, k => new FontPaletteSelection(kind, kind == FontPaletteKind.Index ? index : 0, o, k));
	}

	/// <summary>
	/// Returns the palette of <paramref name="face"/> for this selection (straight ARGB), or null when it is the face's
	/// first palette unchanged (the default tables apply).
	/// </summary>
	/// <param name="face">The face.</param>
	/// <returns>The palette, or null.</returns>
	public uint[]? Resolve(OpenTypeFace face)
	{
		if (this.IsDefault)
		{
			return null;
		}

		uint[] palette = Palettes.GetValue(face, static _ => new ConcurrentDictionary<FontPaletteSelection, uint[]>()).GetOrAdd(this, s => s.Build(face));
		return palette.Length == 0 ? null : palette;
	}

	/// <inheritdoc/>
	public override string ToString() => this.Key;

	private uint[] Build(OpenTypeFace face)
	{
		ReadOnlySpan<byte> cpal = face.GetTable(Tags.Cpal);
		int count = ColorLayerTable.PaletteCount(cpal);
		int index = 0;
		switch (this.Kind)
		{
			case FontPaletteKind.Index:
				// An index past the palettes: the first palette (CSS font-palette-values base-palette).
				index = this.Index < count ? this.Index : 0;
				break;
			case FontPaletteKind.Light:
			case FontPaletteKind.Dark:
				uint flag = this.Kind == FontPaletteKind.Light ? 1u : 2u;
				for (int i = 0; i < count; i++)
				{
					if ((ColorLayerTable.PaletteType(cpal, i) & flag) != 0)
					{
						index = i;
						break;
					}
				}

				break;
		}

		uint[] palette = ColorLayerTable.ReadPalette(cpal, index);
		if (index == 0 && this.Overrides.Length == 0)
		{
			return [];
		}

		foreach ((int entry, uint color) in this.Overrides)
		{
			if (entry < palette.Length)
			{
				palette[entry] = color;
			}
		}

		return palette;
	}
}
