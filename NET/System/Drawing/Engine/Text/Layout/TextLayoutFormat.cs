// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// The layout settings of one text layout: the engine mirror of a GDI+ <c>StringFormat</c>.
/// </summary>
internal sealed class TextLayoutFormat
{
	/// <summary>The tracking factor GDI+ applies to advances in the default (non-typographic) layout.</summary>
	/// <remarks>
	/// Measured on the GDI+ goldens: MeasureString widths are 1.03 times the nominal advances (plus the padding) for
	/// every font and size of the corpus, and DrawString places the glyphs on the same grid.
	/// </remarks>
	public const float DefaultTracking = 1.03F;

	/// <summary>Gets a shared default (non-typographic) format: GDI+ <c>StringFormat.GenericDefault</c>.</summary>
	public static TextLayoutFormat Default { get; } = new();

	/// <summary>Gets a shared typographic format: GDI+ <c>StringFormat.GenericTypographic</c>.</summary>
	public static TextLayoutFormat Typographic { get; } = new()
	{
		Flags = TextLayoutFlags.FitBlackBox | TextLayoutFlags.LineLimit | TextLayoutFlags.NoClip,
		Trimming = TextTrimming.None,
		IsTypographic = true,
	};

	/// <summary>Gets or sets the layout flags.</summary>
	public TextLayoutFlags Flags { get; set; }

	/// <summary>Gets or sets the alignment of the text along the lines.</summary>
	public TextAlignment Alignment { get; set; }

	/// <summary>Gets or sets the alignment of the lines across the layout rectangle.</summary>
	public TextAlignment LineAlignment { get; set; }

	/// <summary>Gets or sets the trimming of the last visible line.</summary>
	public TextTrimming Trimming { get; set; } = TextTrimming.Character;

	/// <summary>Gets or sets the processing of ampersands.</summary>
	public HotkeyPrefixMode HotkeyPrefix { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether this is the typographic layout (GDI+ <c>GenericTypographic</c> and its
	/// copies): no padding at the ends of the lines, no tracking, and no default tab stops.
	/// </summary>
	public bool IsTypographic { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether pair kerning (GPOS <c>kern</c> or the <c>kern</c> table) is applied.
	/// GDI+ never kerns (the goldens show nominal advances for kerned pairs), so this is off unless a caller opts in.
	/// </summary>
	public bool Kerning { get; set; }

	/// <summary>
	/// Gets or sets the CSS layout settings, or <see langword="null"/> for the GDI+ layout. With them the text is laid
	/// out as a browser lays out a CSS inline formatting context (see <see cref="TextLayout"/>): no padding, tracking or
	/// extra height, fractional font advances with kerning and ligatures, CSS white space and line breaking, CSS line
	/// heights. The other settings (alignment, trimming, flags, tab stops, hotkeys) keep their meaning.
	/// </summary>
	public CssLayoutOptions? Css { get; set; }

	/// <summary>
	/// Gets or sets the font settings of the GDI layout (CSS mode takes them from <see cref="Css"/>): OpenType features,
	/// variation axis values and skip-ink underlines, or null for none.
	/// </summary>
	public TextFontSettings? FontSettings { get; set; }

	/// <summary>Gets or sets the offset of the first tab stop (GDI+ <c>firstTabOffset</c>).</summary>
	public float FirstTabOffset { get; set; }

	/// <summary>Gets or sets the distances between tab stops (GDI+ <c>SetTabStops</c>), or an empty array.</summary>
	public float[] TabStops { get; set; } = [];

	/// <summary>Gets a value indicating whether the given flag is set.</summary>
	/// <param name="flag">The flag.</param>
	/// <returns><see langword="true"/> when <paramref name="flag"/> is set.</returns>
	public bool Has(TextLayoutFlags flag) => (this.Flags & flag) != 0;
}
