// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.OpenType.Hinting;
using System.Drawing.Engine.Text.Shaping;
using System.Drawing.Engine.Text.Unicode;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// GDI+ <c>StringFormat</c> text layout: hotkey prefixes, font fallback, line breaking (UAX #14), bidi (UAX #9),
/// tab stops, trimming, alignment and the GDI+ measuring rules (padding, tracking, line limits).
/// </summary>
/// <remarks>
/// <para>
/// A layout object is reusable: <see cref="Run"/> replaces the previous result. <see cref="Rent"/> returns a
/// per-thread instance so that drawing and measuring do not allocate their work arrays per call.
/// </para>
/// <para>
/// Layout space: x runs along the lines (from the layout origin), y across them (down), in the units of the em
/// size. <see cref="LayoutToWorld"/> maps it to the caller's (world) space, which rotates vertical text.
/// </para>
/// <para>GDI+ rules measured on the goldens (corpus area <c>text</c>):</para>
/// <list type="bullet">
/// <item>The default (non-typographic) layout pads each line with 1/6 em at both ends and multiplies the advances
/// by <see cref="TextLayoutFormat.DefaultTracking"/>; lines wrap in the layout width minus the padding.</item>
/// <item>MeasureString height: the number of lines times the line spacing, plus 1/8 em in the default layout; a
/// single simple line (no tab, hotkey, right-to-left, vertical or trimming processing) measures ascent + descent
/// instead of the line spacing.</item>
/// <item>Default tab stops are every 4 em from the start of the line (default layout only).</item>
/// <item>Without <c>LineLimit</c>, a partially visible last line is laid out when a quarter of it is inside the
/// layout rectangle and the format trims; with <c>Trimming.None</c> the layout continues to the end of the text; with
/// <c>LineLimit</c> only whole lines are laid out. The last line laid out is trimmed when the text continues.</item>
/// <item>The measured size is clipped to the layout rectangle unless <c>NoClip</c> is set.</item>
/// </list>
/// </remarks>
internal sealed partial class TextLayout
{
	/// <summary>The GDI+ padding at each end of a line in the default layout, per em.</summary>
	public const float PaddingPerEm = 1F / 6F;

	/// <summary>The extra height of a measured text block in the default layout, per em.</summary>
	public const float ExtraHeightPerEm = 1F / 8F;

	/// <summary>The default distance between tab stops in the default layout, per em.</summary>
	public const float DefaultTabStopPerEm = 4F;

	/// <summary>The maximum number of lines laid out (protects against degenerate layouts of huge texts).</summary>
	public const int MaxLines = 1 << 20;

	private const float Epsilon = 1E-3F;
	private const char Ellipsis = '\u2026';

	/// <summary>The longest text (code units, glyphs or lines) whose buffers the per-thread cache keeps.</summary>
	private const int MaxCachedLength = 4096;

	[ThreadStatic]
	private static TextLayout? cached;

	private readonly List<LayoutFace> faces = new();
	private readonly List<RectangleF> decorations = new();
	private char[] chars = new char[64];
	private int[] source = new int[64];
	private int[] glyphs = new int[64];
	private byte[] faceOf = new byte[64];
	private float[] advances = new float[64];

	// CSS: the code units whose space character no font has, with the width the browser synthesizes (set again after
	// shaping, which measures the space glyph that stands in for them).
	private readonly List<(int Index, float Advance)> synthesizedSpaces = new();
	private float[] fittedAdvances = new float[64];

	// CSS text-align: justify: the space added after each code unit of a justified line (null: no justification).
	private float[]? justify;
	private float[] justifyBuffer = new float[64];

	// The extra advance of each space on the line being placed (grid-fitted text only).
	private float spaceExtra;

	// The device pixels per layout unit the placed advances are rounded to: GridFitScale, else IndicFitScale for
	// shaped text, else 0.
	private float fitScale;

	// Whether the font's face has a VDMX table (grid-fitted baselines, see Place).
	private bool hasVdmx;

	private CharKind[] kinds = new CharKind[64];
	private float[] posStart = new float[64];
	private float[] posEnd = new float[64];
	private int[] lineOf = new int[64];
	private LineBreakKind[] breaks = new LineBreakKind[65];
	private int[] hotkeys = new int[8];
	private Line[] lines = new Line[8];
	private PlacedGlyph[] placed = new PlacedGlyph[64];

	// The code units each placed glyph shows (start, count), for text extraction (PDF ToUnicode).
	private (int Start, int Count)[] placedSource = new (int Start, int Count)[64];
	private byte[] levels = Array.Empty<byte>();
	private int[] order = Array.Empty<int>();
	private string text = string.Empty;
	private int length;
	private int hotkeyCount;
	private int lineCount;
	private int placedCount;
	private bool inUse;
	private bool hasTabs;
	private bool trimmed;

	/// <summary>The height of the one simple line GDI+ measures as ascent + descent (see <see cref="Measure"/>), else 0.</summary>
	private float simpleLineHeight;
	private BidiText? bidi;
	private TextLayoutFormat format = TextLayoutFormat.Default;
	private LayoutFont font;
	private float scale;
	private float tracking;
	private float padding;
	private float lineHeight;

	// The space after each character: of the CSS settings, else of the font.
	private float letterSpacing;
	private float ascent;
	private float avail;
	private float alongLength;
	private float crossLength;
	private bool alongBounded;
	private bool crossBounded;
	private bool vertical;
	private bool rightToLeft;
	private float blockTop;
	private float originY;
	private bool placing;

	/// <summary>The kind of a code unit.</summary>
	private enum CharKind : byte
	{
		/// <summary>A character drawn with a glyph.</summary>
		Glyph,

		/// <summary>A white space character (trailing white space is not measured).</summary>
		Space,

		/// <summary>A tab.</summary>
		Tab,

		/// <summary>A hard line break (CR, LF, NEL, LS, PS).</summary>
		Break,

		/// <summary>A character that is not drawn and has no advance (controls, format characters).</summary>
		Invisible,

		/// <summary>The second code unit of a surrogate pair.</summary>
		Trail,
	}

	/// <summary>
	/// Gets or sets the device pixels per layout unit used to grid-fit the glyph advances when drawing (GDI+ grid-fit
	/// text rendering hints place the glyphs on whole device pixels), or 0 for the nominal advances. Reset by
	/// <see cref="Return"/>.
	/// </summary>
	public float GridFitScale { get; set; }

	/// <summary>
	/// Gets or sets the device pixels per layout unit used to round the advances of Indic clusters when the text is
	/// drawn without grid fitting (<see cref="GridFitScale"/> is 0), or 0 to keep their nominal advances. Reset by
	/// <see cref="Return"/>.
	/// </summary>
	/// <remarks>
	/// GDI+ parity: GDI+ draws Indic text with the advances of the font realized on the device, in whole pixels and
	/// without the tracking of the default layout, also when the rendering hint does not grid-fit (AntiAlias). Verified
	/// on text/complex-devanagari-antialias (24 px: the clusters start at 0, 13, 27, 56, 73, 92, 112, 127 and 147 px,
	/// the sums of the rounded advances; the nominal tracked positions run up to 7 px further right). Arabic and Hebrew
	/// keep the tracked nominal positions (text/complex-arabic-antialias, text/complex-hebrew-antialias), and so does
	/// GraphicsPath.AddString (text/complex-devanagari-path). MeasureString keeps the nominal advances.
	/// </remarks>
	public float IndicFitScale { get; set; }

	/// <summary>
	/// Gets or sets the grid fitting of the glyphs when <see cref="GridFitScale"/> is set: hinted TrueType faces are
	/// placed with their hinted advance widths (as GDI+ does), other faces with their rounded advances. Reset by
	/// <see cref="Return"/>.
	/// </summary>
	public GridFitMode GridFit { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether grid-fitted text (<see cref="GridFitScale"/> set) keeps its nominal,
	/// fractional advances and positions, as text without grid fitting: the glyphs are still hinted
	/// (<see cref="GridFit"/>) and the baselines still on whole device pixels, but the advances are not rounded to whole
	/// pixels. Reset by <see cref="Return"/>.
	/// </summary>
	public bool FractionalAdvances { get; set; }

	/// <summary>Gets the faces used by the glyphs: the font's face first, then the fallback faces.</summary>
	public IReadOnlyList<LayoutFace> Faces => this.faces;

	/// <summary>Gets the placed glyphs of the visible lines.</summary>
	public ReadOnlySpan<PlacedGlyph> Glyphs => new(this.placed, 0, this.placedCount);

	/// <summary>
	/// Gets the code units of <see cref="Text"/> each glyph of <see cref="Glyphs"/> shows: the first glyph of a cluster
	/// shows the whole cluster, the other glyphs of the cluster and the inserted glyphs (ellipsis, hyphen) show none.
	/// </summary>
	public ReadOnlySpan<(int Start, int Count)> GlyphSources => new(this.placedSource, 0, this.placedCount);

	/// <summary>Gets the text laid out (after hotkey prefix processing).</summary>
	public ReadOnlySpan<char> Text => new(this.chars, 0, this.length);

	/// <summary>Gets the underline, strikeout and hotkey rectangles in layout space.</summary>
	public IReadOnlyList<RectangleF> Decorations => this.decorations;

	/// <summary>Gets the em size of the layout.</summary>
	public float EmSize => this.font.EmSize;

	/// <summary>Gets the transform from layout space to the caller's space.</summary>
	public Matrix3x2 LayoutToWorld { get; private set; }

	/// <summary>Gets the measured size (GDI+ <c>MeasureString</c>), in the caller's space (width along x).</summary>
	public SizeF Size { get; private set; }

	/// <summary>Gets the number of characters of the source text laid out (GDI+ <c>charactersFitted</c>).</summary>
	public int CharactersFitted { get; private set; }

	/// <summary>Gets the number of lines laid out (GDI+ <c>linesFilled</c>).</summary>
	public int LinesFilled { get; private set; }

	/// <summary>Gets the bounds of the glyph ink of the placed glyphs in layout space (no style simulation).</summary>
	public RectangleF InkBounds { get; private set; }

	/// <summary>
	/// Gets a value indicating whether the placed advances are rounded to whole device pixels: grid-fitted text without
	/// <see cref="FractionalAdvances"/>.
	/// </summary>
	private bool SnapsAdvances => this.GridFitScale > 0 && !this.FractionalAdvances;

	/// <summary>
	/// Returns whether grid-fitted text of <paramref name="face"/> keeps the layout advances: GDI+ does not grid fit the
	/// advances of monospaced faces.
	/// </summary>
	// GDI+ parity: MeasureCharacterRanges of "Hello World, measure me" (Windows Server 2025) in Courier New, Consolas,
	// Lucida Console and SimSun at 9 and 12 pt steps by the linear advance (7.2 px for Courier New 9 pt: 0, 8, 15, 22, 29,
	// 36, 44) with every TextRenderingHint, the grid-fitting ones included; proportional faces step by hinted advances.
	private bool KeepsLinearAdvances(LayoutFace face) => this.SnapsAdvances && this.css is null && face.IsFixedPitch;

	/// <summary>Returns the per-thread layout object, or a new one when it is in use.</summary>
	/// <returns>A layout object; give it back with <see cref="Return"/>.</returns>
	/// <summary>
	/// Returns whether <paramref name="face"/> has the parts of the canonical decomposition of a character. Its own
	/// method: the lambda's closure is then made only for the rare character that needs it, not for every run.
	/// </summary>
	private static bool CanDecomposeWith(LayoutFace face, int character)
		=> UnicodeComposition.CanDecompose(character, c => face.GetGlyph(c) != 0);

	public static TextLayout Rent()
	{
		TextLayout? layout = cached;
		if (layout is null || layout.inUse)
		{
			layout = new TextLayout();
			cached ??= layout;
		}

		layout.inUse = true;
		return layout;
	}

	/// <summary>Gives back a layout object obtained from <see cref="Rent"/>.</summary>
	/// <param name="layout">The layout.</param>
	public static void Return(TextLayout layout)
	{
		layout.inUse = false;
		layout.font = default;
		layout.bidi = null;
		layout.text = string.Empty;
		layout.faces.Clear();
		layout.GridFitScale = 0;
		layout.IndicFitScale = 0;
		layout.GridFit = GridFitMode.None;
		layout.FractionalAdvances = false;

		// The cache is per thread (a server can run hundreds): the buffers of a long text are not kept.
		if (ReferenceEquals(cached, layout) && (layout.chars.Length > MaxCachedLength || layout.placed.Length > MaxCachedLength || layout.lines.Length > MaxCachedLength
			|| layout.clusterGlyphs.Length > MaxCachedLength))
		{
			cached = null;
		}
	}

	/// <summary>
	/// Returns the advance of code unit <paramref name="i"/> as placed: while placing grid-fitted text, the hinted
	/// advance in whole device pixels (without tracking), plus <see cref="spaceExtra"/> for spaces; else the layout
	/// advance.
	/// </summary>
	private float PlacedAdvance(int i)
	{
		if (this.placing && this.justify is { } justify && justify[i] != 0)
		{
			return this.advances[i] + justify[i];
		}

		if (!this.placing || this.vertical || !(this.SnapsAdvances || this.IsIndicFitted(i)))
		{
			return this.advances[i];
		}

		float fitted = this.fittedAdvances[i];
		if (float.IsNaN(fitted))
		{
			fitted = this.FitAdvance(i);
			this.fittedAdvances[i] = fitted;
		}

		return this.kinds[i] == CharKind.Space ? fitted + this.spaceExtra : fitted;
	}

	/// <summary>
	/// Sets <see cref="spaceExtra"/> for one line of grid-fitted text: when the grid-fitted glyphs make the line
	/// narrower than its nominal (tracked) width less one em, GDI+ spreads the difference evenly over the spaces
	/// between the words (never narrowing them; trailing spaces and lines with tabs or an ellipsis are left alone).
	/// </summary>
	// GDI+ parity: calibrated against the goldens (Arial 13 and 16 ppem, single and wrapped lines: pixel-identical
	// word positions and MeasureCharacterRanges values); the rule itself is not documented.
	private void SetSpaceExtra(in Line line)
	{
		this.spaceExtra = 0;
		if (!this.SnapsAdvances || this.vertical || line.HasEllipsis)
		{
			return;
		}

		int end = line.End;
		while (end > line.Start && this.kinds[end - 1] is CharKind.Space or CharKind.Break or CharKind.Invisible)
		{
			end--;
		}

		float nominal = 0, fitted = 0;
		int spaces = 0;
		for (int i = line.Start; i < end; i++)
		{
			switch (this.kinds[i])
			{
				case CharKind.Tab:
					return;
				case CharKind.Space:
					spaces++;
					goto case CharKind.Glyph;
				case CharKind.Glyph:
					nominal += this.advances[i];
					fitted += this.PlacedAdvance(i);
					break;
			}
		}

		float target = nominal - this.font.EmSize;
		if (spaces > 0 && fitted < target)
		{
			this.spaceExtra = (target - fitted) / spaces;
		}
	}

	/// <summary>
	/// Returns the grid-fitted advance of code unit <paramref name="i"/>: the hinted advance of its glyph when the
	/// face is hinted at this size, else the layout advance (without tracking) rounded to whole device pixels.
	/// </summary>
	private float FitAdvance(int i)
	{
		// The letter spacing is added as it is: the text drawn is as wide as the text measured.
		float spacing = this.letterSpacing != 0 && this.TakesSpacing(i) ? this.letterSpacing : 0F;
		if (this.shaped && this.clusterRole[i] is RoleHead or RoleHeadRtl)
		{
			// A shaped cluster: the sum of the grid-fitted advances of its glyphs.
			return this.FitCluster(i) + spacing;
		}

		if (this.KeepsLinearAdvances(this.faces[this.faceOf[i]]))
		{
			return this.advances[i];
		}

		float pixels = (this.advances[i] - spacing) / this.tracking * this.fitScale;
		int glyph = this.glyphs[i];
		if (glyph >= 0 && pixels != 0 && this.kinds[i] is CharKind.Glyph or CharKind.Space)
		{
			pixels = this.HintedPixels(this.faces[this.faceOf[i]], glyph, pixels);
		}

		return (MathF.Round(pixels) / this.fitScale) + spacing;
	}

	/// <summary>
	/// Returns the font units simulated bold adds to the advance of <paramref name="glyph"/> of
	/// <paramref name="face"/> in this layout (see <see cref="LayoutFace.GetBoldUnits"/>).
	/// </summary>
	// GDI+ widens every glyph with an outline. Chromium on Windows widens those of monospaced faces only, by 1/50 of the
	// font size (Lucida Console and SimSun, 8 to 16 pt: the advance is ceil(64 * (nominal + px / 50)) / 64 px), and
	// keeps the advances of proportional faces (Microsoft Sans Serif, Franklin Gothic Medium, Sylfaen, Segoe UI Symbol).
	// The Firefox advances add their own offset (FirefoxAdvanceUnits); Chromium on Linux is not measured.
	private int BoldUnits(LayoutFace face, int glyph) => this.WidensBold(face) ? face.GetBoldUnits(glyph) : 0;

	/// <summary>Returns whether simulated bold widens the glyphs of <paramref name="face"/> in this layout (see <see cref="BoldUnits"/>).</summary>
	private bool WidensBold(LayoutFace face)
		=> face.SimulateBold && (this.css is not { } css || (!css.Firefox && css.FontScaling == CssFontScaling.Exact && face.IsFixedPitch && this.GdiClassicPixels(face) is null));

	/// <summary>Returns the advance of <paramref name="glyph"/> in font units, widened by simulated bold (see <see cref="BoldUnits"/>).</summary>
	private int AdvanceUnits(LayoutFace face, int glyph) => face.Face.GetAdvanceWidth(glyph) + this.BoldUnits(face, glyph);

	/// <summary>
	/// Returns the advance of <paramref name="glyph"/> in device pixels when grid fitting hints the face at this size
	/// (the hinted advance width, as GDI+ places it), else <paramref name="pixels"/> (the nominal advance).
	/// </summary>
	private float HintedPixels(LayoutFace layoutFace, int glyph, float pixels)
	{
		OpenTypeFace face = layoutFace.Face;
		if (this.GridFit == GridFitMode.None || this.FractionalAdvances)
		{
			return pixels;
		}

		float pixelsPerEm = this.font.EmSize * this.fitScale;
		HintingMode mode = HintingPolicy.GetHintingMode(face, pixelsPerEm, this.GridFit);
		if (mode != HintingMode.None)
		{
			float hinted = GlyphOutlineCache.Shared.GetGridFitted(face, glyph, HintingPolicy.GetHintedPixelsPerEm(pixelsPerEm), mode).HintedAdvance;
			if (MathCompat.IsFinite(hinted))
			{
				// Simulated bold widens the hinted advance as it does the nominal one.
				int bold = this.BoldUnits(layoutFace, glyph);
				return bold == 0 ? hinted : hinted + (bold * pixelsPerEm / face.UnitsPerEm);
			}
		}

		return pixels;
	}

	/// <summary>Returns the position of a line in the block (vertical lines are laid out in reverse order).</summary>
	private int Slot(int line) => this.vertical ? this.lineCount - 1 - line : line;

	/// <summary>Returns the top of line <paramref name="line"/> in layout units (per-line boxes of the CSS layout, else uniform).</summary>
	private float LineTop(int line) => this.blockTop + (this.lineTops is { } tops ? tops[line] : this.Slot(line) * this.lineHeight);

	/// <summary>Returns the height of the box of line <paramref name="line"/>.</summary>
	private float LineBoxHeight(int line) => this.lineHeights is { } heights ? heights[line] : this.lineHeight;

	/// <summary>Returns the distance from the top of line <paramref name="line"/> to its baseline.</summary>
	private float LineAscent(int line) => this.lineAscents is { } ascents ? ascents[line] : this.ascent;

	/// <summary>Returns the height of the first <paramref name="lines"/> lines.</summary>
	private float LinesHeight(int lines)
	{
		if (this.lineHeights is not { } heights)
		{
			return lines * this.lineHeight;
		}

		float sum = 0F;
		for (int k = 0; k < lines; k++)
		{
			sum += heights[k];
		}

		return sum;
	}

	/// <summary>Lays out <paramref name="text"/>.</summary>
	/// <param name="text">The text (not empty).</param>
	/// <param name="font">The font.</param>
	/// <param name="layoutRectangle">
	/// The layout rectangle in world units; a width or height of 0 or less means unbounded on that axis.
	/// </param>
	/// <param name="format">The format.</param>
	public void Run(string text, in LayoutFont font, RectangleF layoutRectangle, TextLayoutFormat format)
	{
		Arguments.ThrowIfNull(text);
		Arguments.ThrowIfNull(format);
		this.text = text;
		this.format = format;
		this.css = format.Css;

		// CSS font-variation-settings: the faces of the text at the axis values set.
		this.font = this.Variations is { } variations
			? new LayoutFont(variations.Apply(font.Face), font.EmSize, font.Underline, font.Strikeout, font.Fallback, font.LetterSpacing, font.LineHeight)
			: font;
		this.letterSpacing = this.css is { LetterSpacing: not 0F } spaced ? spaced.LetterSpacing : font.LetterSpacing;
		this.lineTops = this.lineHeights = this.lineAscents = null;
		this.faces.Clear();
		this.faces.Add(this.font.Face);
		this.decorations.Clear();
		this.placedCount = 0;
		this.lineCount = 0;
		this.hasTabs = false;
		this.trimmed = false;
		this.bidi = null;

		// Only the GDI measurement of a simple line sets it (Measure): the layout object is reused by the thread.
		this.simpleLineHeight = 0F;

		LayoutFace face = this.font.Face;
		float em = this.font.EmSize;
		this.scale = em / face.UnitsPerEm;
		this.tracking = format.IsTypographic || this.css is not null ? 1F : TextLayoutFormat.DefaultTracking;
		this.padding = format.IsTypographic || this.css is not null ? 0F : em * PaddingPerEm;
		this.lineHeight = face.Metrics.LineSpacing * this.scale;
		this.ascent = face.Metrics.CellAscent * this.scale;
		if (this.css is not null)
		{
			this.SetCssMetrics();
		}
		else if (this.font.LineHeight > 0)
		{
			// The ascent + descent box is centred in the line, as in CSS.
			this.lineHeight = this.font.LineHeight * em;
			this.ascent += (this.lineHeight - ((face.Metrics.CellAscent + face.Metrics.CellDescent) * this.scale)) / 2F;
		}

		// The metric-compatible clones of Arial (Liberation Sans, embedded in the library as the stand-in for Arial, and
		// Arimo) have no VDMX table but are placed like Arial, whose VDMX table gives the rule of the GDI+ goldens: with
		// the other rule the text of "Arial" moved a pixel up where the system has no Arial
		// (misc/scenario-label-ellipsis-grid, text/drawstring-arial-20).
		this.hasVdmx = !face.Face.GetTable(Tags.Vdmx).IsEmpty || face.Face.FamilyName is "Liberation Sans" or "Arimo";
		this.vertical = format.Has(TextLayoutFlags.DirectionVertical);
		this.rightToLeft = format.Has(TextLayoutFlags.DirectionRightToLeft);

		float width = layoutRectangle.Width;
		float height = layoutRectangle.Height;
		bool widthBounded = width > 0 && MathCompat.IsFinite(width);
		bool heightBounded = height > 0 && MathCompat.IsFinite(height);
		this.alongLength = this.vertical ? height : width;
		this.crossLength = this.vertical ? width : height;
		this.alongBounded = this.vertical ? heightBounded : widthBounded;
		this.crossBounded = this.vertical ? widthBounded : heightBounded;
		this.avail = this.alongBounded ? this.alongLength - (2 * this.padding) : float.PositiveInfinity;

		this.originY = layoutRectangle.Y;
		this.PrepareText();
		this.Analyze();
		this.BreakLines();
		this.fitScale = this.SnapsAdvances ? this.GridFitScale : this.shaped && !this.vertical && this.css is null ? this.IndicFitScale : 0F;
		if (this.fitScale > 0)
		{
			Grow(ref this.fittedAdvances, this.length);
			this.fittedAdvances.AsSpan(0, this.length).Fill(float.NaN);
		}

		if (this.css is { Justify: true } && this.alongBounded && !this.vertical)
		{
			Grow(ref this.justifyBuffer, this.length);
			this.justify = this.justifyBuffer;
			this.justify.AsSpan(0, this.length).Clear();
		}
		else
		{
			this.justify = null;
		}

		this.placing = true;
		this.Place();
		this.placing = false;
		if (this.css is not null)
		{
			this.MeasureCss();
		}
		else
		{
			this.Measure();
		}

		// Layout space to world: rotate vertical text 90 degrees clockwise; its first line is at the right.
		if (this.vertical)
		{
			// GDI+ lays vertical lines out from left to right (line alignment Near is the left edge).
			float right = layoutRectangle.X + (this.crossBounded ? this.crossLength : 0F);
			this.LayoutToWorld = new Matrix3x2(0, 1, -1, 0, right, layoutRectangle.Y);
		}
		else
		{
			this.LayoutToWorld = Matrix3x2.CreateTranslation(layoutRectangle.X, layoutRectangle.Y);
		}
	}

	/// <summary>
	/// Adds the bounds, in world space, of the parts of the visible lines that show the source characters
	/// [<paramref name="first"/>, <paramref name="first"/> + <paramref name="count"/>) (GDI+
	/// <c>MeasureCharacterRanges</c>): one rectangle per line, the line height high.
	/// </summary>
	/// <param name="first">The first source character.</param>
	/// <param name="count">The number of source characters.</param>
	/// <param name="output">Receives the rectangles.</param>
	public void GetRangeBounds(int first, int count, List<RectangleF> output)
	{
		Arguments.ThrowIfNull(output);
		int end = first + count;
		int visible = this.LinesFilled;
		for (int line = 0; line < visible; line++)
		{
			float min = float.PositiveInfinity;
			float max = float.NegativeInfinity;
			for (int i = 0; i < this.length; i++)
			{
				if (this.lineOf[i] != line || this.kinds[i] == CharKind.Trail)
				{
					continue;
				}

				int s = this.source[i];
				if (s < first || s >= end || this.posEnd[i] < this.posStart[i])
				{
					continue;
				}

				min = MathF.Min(min, this.posStart[i]);
				max = MathF.Max(max, this.posEnd[i]);
			}

			if (min <= max)
			{
				// GDI+ parity: the ranges of one simple line are as high as MeasureString measures it (ascent + descent):
				// Arial 9 pt 13.41, not the line spacing 13.80 (MeasureCharacterRanges, Windows Server 2025).
				float top = this.LineTop(line);
				float height = this.simpleLineHeight > 0 ? this.simpleLineHeight : this.LineBoxHeight(line);
				output.Add(TransformRect(this.LayoutToWorld, RectangleF.FromLTRB(min, top, max, top + height)));
			}
		}
	}

	/// <summary>Maps an axis-aligned rectangle through a transform that keeps rectangles axis aligned.</summary>
	/// <param name="m">The transform.</param>
	/// <param name="r">The rectangle.</param>
	/// <returns>The bounds of the transformed rectangle.</returns>
	public static RectangleF TransformRect(in Matrix3x2 m, RectangleF r)
	{
		Vector2 a = Vector2.Transform(new Vector2(r.Left, r.Top), m);
		Vector2 b = Vector2.Transform(new Vector2(r.Right, r.Bottom), m);
		return RectangleF.FromLTRB(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Max(a.X, b.X), MathF.Max(a.Y, b.Y));
	}

	private static void Grow<T>(ref T[] array, int size)
	{
		if (array.Length < size)
		{
			Array.Resize(ref array, Math.Max(size, array.Length * 2));
		}
	}

	/// <summary>
	/// Returns the advance, in units of <paramref name="face"/>, that HarfBuzz gives a space character the font does not
	/// have (hb-ot-shape-fallback: en, em and the other fractions of an em; figure space, the width of a digit;
	/// punctuation space, of a full stop; narrow no-break space, half a space), or <see langword="null"/>.
	/// </summary>
	private static int? FallbackSpaceUnits(LayoutFace face, int cp)
	{
		int em = face.UnitsPerEm;
		int Fraction(int n) => (em + (n / 2)) / n;
		int? AdvanceOf(char c) => face.GetGlyph(c) is var g and not 0 ? face.Face.GetAdvanceWidth(g) : null;
		return cp switch
		{
			0x2000 or 0x2002 => Fraction(2),
			0x2001 or 0x2003 or 0x3000 => em,
			0x2004 => Fraction(3),
			0x2005 => Fraction(4),
			0x2006 => Fraction(6),
			0x2009 => Fraction(5),
			0x200A => Fraction(16),
			0x205F => ((em * 4) + 9) / 18,
			0x2007 => AdvanceOf('0'),
			0x2008 => AdvanceOf('.') ?? AdvanceOf(','),
			0x00A0 or 0x1680 => AdvanceOf(' '),
			0x202F => AdvanceOf(' ') / 2,
			_ => null,
		};
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static bool IsBreakChar(char c) => c is '\n' or '\r' or '\u0085' or '\u2028' or '\u2029';

	/// <summary>Returns whether <paramref name="cp"/> is a private-use character (U+E000-F8FF, planes 15 and 16).</summary>
	private static bool IsPrivateUse(int cp) => cp is (>= 0xE000 and <= 0xF8FF) or >= 0xF0000;

	/// <summary>
	/// Returns whether Chromium on Windows draws <paramref name="cp"/> as the missing glyph of the font (a box as wide as
	/// the font's <c>.notdef</c>): the C0 controls other than tab, line feed, form feed and carriage return, and the C1
	/// controls (U+0085 included, which does not break the line there).
	/// </summary>
	private static bool IsCssControlBox(int cp) => (cp < 0x20 && cp is not ('\t' or '\n' or '\f' or '\r')) || cp is >= 0x80 and <= 0x9F;

	/// <summary>Returns whether <paramref name="face"/> is a font Chromium on Windows draws control characters with.</summary>
	private static bool IsCssControlFont(LayoutFace face) => face.Face.FamilyName is "Gulim" or "PMingLiU";

	/// <summary>Writes <paramref name="cp"/> as UTF-16 into <paramref name="buffer"/> (two code units); returns the count.</summary>
	private static int EncodeUtf16(int cp, Span<char> buffer)
	{
		if (cp < 0x10000)
		{
			buffer[0] = (char)cp;
			return 1;
		}

		cp -= 0x10000;
		buffer[0] = (char)(0xD800 + (cp >> 10));
		buffer[1] = (char)(0xDC00 + (cp & 0x3FF));
		return 2;
	}

	/// <summary>
	/// Moves the characters [<paramref name="start"/>, <paramref name="end"/>) of a cluster, already analyzed, to
	/// <paramref name="face"/> when it has a glyph for each; returns false (nothing changed) otherwise.
	/// </summary>
	private bool MoveClusterToFace(ReadOnlySpan<char> text, int start, int end, LayoutFace face, int faceIndex)
	{
		for (int k = start; k < end;)
		{
			int cp = UnicodeProperties.DecodeAt(text, k, out int n);
			if (face.GetGlyph(cp) == 0)
			{
				return false;
			}

			k += n;
		}

		for (int k = start; k < end;)
		{
			int cp = UnicodeProperties.DecodeAt(text, k, out int n);
			int glyph = face.GetGlyph(cp);
			this.glyphs[k] = glyph;
			this.faceOf[k] = (byte)faceIndex;
			this.advances[k] = cp >= 0x300 && IsMark(cp) ? 0 : this.CssAdvance(face, glyph);
			k += n;
		}

		return true;
	}

	/// <summary>Copies the text for display, removing hotkey prefixes, and maps display to source indices.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void PrepareText()
	{
		string s = this.text;
		int n = s.Length;
		Grow(ref this.chars, n);
		Grow(ref this.source, n);
		this.hotkeyCount = 0;
		int count = 0;
		HotkeyPrefixMode mode = this.format.HotkeyPrefix;
		for (int i = 0; i < n; i++)
		{
			char c = s[i];
			if (c == '&' && mode != HotkeyPrefixMode.None)
			{
				// "&&" displays one ampersand; "&x" removes the ampersand and marks x (Show underlines it).
				if (i + 1 < n && s[i + 1] == '&')
				{
					this.chars[count] = '&';
					this.source[count++] = i + 1;
					i++;
					continue;
				}

				if (i + 1 < n && mode == HotkeyPrefixMode.Show)
				{
					Grow(ref this.hotkeys, this.hotkeyCount + 1);
					this.hotkeys[this.hotkeyCount++] = count;
				}

				continue;
			}

			this.chars[count] = c;
			this.source[count++] = i;
		}

		this.length = count;
		if (this.css is not null)
		{
			this.CollapseCssWhiteSpace();
		}
	}

	/// <summary>Classifies the code units, resolves bidi levels, glyphs, faces and advances.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void Analyze()
	{
		int n = this.length;
		Grow(ref this.glyphs, n);
		Grow(ref this.faceOf, n);
		Grow(ref this.advances, n);
		Grow(ref this.kinds, n);
		Grow(ref this.posStart, n);
		Grow(ref this.posEnd, n);
		Grow(ref this.lineOf, n);
		ReadOnlySpan<char> text = new(this.chars, 0, n);

		bool needBidi = this.rightToLeft;
		foreach (char c in text)
		{
			if (c >= '\u0590')
			{
				needBidi |= IsRightToLeftTrigger(c);
			}
		}

		if (needBidi)
		{
			this.bidi = BidiText.Create(text, this.rightToLeft ? BidiParagraphDirection.RightToLeft : BidiParagraphDirection.LeftToRight);
		}

		LayoutFace primary = this.font.Face;
		bool allowFallback = this.font.Fallback is not null && !this.format.Has(TextLayoutFlags.NoFontFallback);
		bool displayControls = this.format.Has(TextLayoutFlags.DisplayFormatControl);
		IReadOnlyList<LayoutFace>? chain = null;
		int clusterFace = 0;
		int clusterCp = 0;
		int clusterStart = -1;
		Span<char> one = stackalloc char[2];

		// CSS: an emoji sequence takes one face for all its code points (see SelectEmojiFace); -1 outside one.
		bool emojiSequences = this.css is not null && allowFallback;
		int emojiEnd = 0;
		int emojiFace = -1;

		// The CSS layout shapes all the text (kerning, ligatures); the GDI layout the text with OpenType features set.
		bool needsShaping = this.css is not null || this.format.FontSettings?.Features is not null;

		this.synthesizedSpaces.Clear();

		// Chromium on Windows draws control characters as the missing glyph of the font (see IsCssControlBox).
		bool cssControlBoxes = this.css is not null && this.css.FontScaling == CssFontScaling.Exact;
		this.shaped = false;
		for (int i = 0; i < n;)
		{
			char c = text[i];

			// ASCII fast path (no surrogates, no clusters to merge except CR LF).
			int cp;
			int units;
			if (c < 0x80)
			{
				cp = c;
				units = 1;
			}
			else
			{
				cp = UnicodeProperties.DecodeAt(text, i, out units);
			}

			this.posStart[i] = 0;
			this.posEnd[i] = -1;
			this.lineOf[i] = -1;
			if (units == 2)
			{
				this.kinds[i + 1] = CharKind.Trail;
				this.glyphs[i + 1] = -1;
				this.advances[i + 1] = 0;
				this.faceOf[i + 1] = 0;
				this.posStart[i + 1] = 0;
				this.posEnd[i + 1] = -1;
				this.lineOf[i + 1] = -1;
			}

			CharKind kind;

			// The code point whose glyph is looked up (CSS: U+2028 and U+2029 as a space, a lone surrogate as U+FFFD),
			// or -1 for the character itself; controlBox: the missing glyph of the font, without fallback.
			int substitute = -1;
			bool controlBox = false;
			if (cp == '\t')
			{
				kind = CharKind.Tab;
				this.hasTabs = true;
			}
			else if (this.css is not null && (cp is 0x2028 or 0x2029 || (cp == 0x85 && !cssControlBoxes)))
			{
				// Chromium does not break the line at the line and paragraph separators, nor at U+0085 (next line) on
				// Linux: they measure as a space.
				kind = CharKind.Space;
				substitute = ' ';
			}
			else if (cssControlBoxes && IsCssControlBox(cp))
			{
				kind = CharKind.Glyph;
				controlBox = true;
			}
			else if (cp == '\r' && this.css is null && (i + 1 >= n || text[i + 1] != '\n'))
			{
				// GDI+ does not break the line at a carriage return without a line feed, and gives it no width (Wisej QA
				// #3106, point 17: "line one\rline two" is one line, as wide as its two halves).
				kind = CharKind.Invisible;
			}
			else if (cp < 0x80 ? IsBreakChar(c) : cp is 0x85 or 0x2028 or 0x2029)
			{
				kind = CharKind.Break;
			}
			else if (cp == ' ')
			{
				kind = CharKind.Space;
			}
			else if (cp < 0x20 || cp == 0x7F)
			{
				kind = CharKind.Invisible;
			}
			else if (cp < 0x80)
			{
				kind = CharKind.Glyph;
			}
			else
			{
				UnicodeCategory category = UnicodeProperties.GetGeneralCategory(cp);
				kind = category switch
				{
					UnicodeCategory.SpaceSeparator => cp is 0xA0 or 0x202F or 0x2007 ? CharKind.Glyph : CharKind.Space,
					UnicodeCategory.Control => CharKind.Invisible,
					UnicodeCategory.Format => displayControls ? CharKind.Glyph : CharKind.Invisible,
					_ => CharKind.Glyph,
				};
			}

			this.kinds[i] = kind;
			int glyph = -1;
			int faceIndex = 0;
			float advance = 0;
			if (this.css is not null && cp is >= 0xD800 and <= 0xDFFF)
			{
				// A lone surrogate: Chromium draws the replacement character.
				substitute = 0xFFFD;
			}

			if (emojiSequences && i >= emojiEnd)
			{
				emojiFace = -1;
				if (EmojiSequence.MayStart(cp))
				{
					int length = EmojiSequence.Match(text, i, out EmojiPresentation presentation, out int selector);
					if (length > 0)
					{
						emojiEnd = i + length;
						chain ??= this.font.Fallback!.GetFallbackChain(text, primary, cssControlBoxes);
						emojiFace = this.SelectEmojiFace(text, i, emojiEnd, presentation, selector, chain);
					}
				}
			}

			if (kind is CharKind.Glyph or CharKind.Space)
			{
				int display = substitute >= 0 ? substitute : cp;
				if (this.bidi is not null && this.bidi.IsMirrored(i))
				{
					display = this.bidi.GetDisplayCodePoint(i);
				}

				bool mark = cp >= 0x300 && IsMark(cp);
				needsShaping |= cp >= 0x300 && (mark || NeedsShaping(cp));
				LayoutFace target = primary;
				bool inEmoji = emojiFace >= 0 && i < emojiEnd;
				if (inEmoji)
				{
					// Every code point of the sequence in the face chosen for it, which shapes them together.
					target = this.faces[emojiFace];
					faceIndex = emojiFace;
					glyph = EmojiGlyph(target, text, i, units, display);
				}
				else
				{
					// A control character the font maps to a glyph is that glyph (Calibri and Cambria map U+0000 to an
					// empty glyph without advance), as in Chromium; else see IsCssControlBox.
					glyph = primary.GetGlyph(display);
				}

				// A combining mark stays in the face of its base when that face has it.
				if (mark && clusterFace != 0 && !inEmoji)
				{
					LayoutFace baseFace = this.faces[clusterFace];
					int g = baseFace.GetGlyph(display);
					if (g != 0)
					{
						glyph = g;
						target = baseFace;
						faceIndex = clusterFace;
					}
				}

				// CSS: a letter the font does not have stays in it when the font has the parts of its canonical decomposition
				// (the shaper splits it, as HarfBuzz does); it is measured and drawn by the shaper.
				if (glyph == 0 && !mark && this.css is not null && !inEmoji && display >= 0xC0 && kind == CharKind.Glyph
					&& CanDecomposeWith(primary, display))
				{
					int part = display;
					while (primary.GetGlyph(part) == 0 && UnicodeComposition.TryDecompose(part, out int head, out _))
					{
						part = head;
					}

					glyph = primary.GetGlyph(part);
				}

				// CSS: a combining mark the face of its base does not have stays there when the face has the composite of the
				// base and the mark (the shaper composes them, as HarfBuzz does).
				if (mark && glyph == 0 && this.css is not null && !inEmoji && clusterCp > 0
					&& UnicodeComposition.Compose(clusterCp, display) is var composite and not 0
					&& this.faces[clusterFace].GetGlyph(composite) is var compositeGlyph and not 0)
				{
					glyph = compositeGlyph;
					target = this.faces[clusterFace];
					faceIndex = clusterFace;
					clusterCp = composite;
				}

				// CSS: a space character the font does not have comes from a fallback font too, as in the browser.
				// Chromium on Windows draws a private-use character the font does not have as its missing glyph: no fallback.
				// Chromium on Windows draws a control character with Gulim or PMingLiU when installed, else as the missing glyph.
				bool noFallback = (controlBox && !cssControlBoxes) || inEmoji || (cssControlBoxes && IsPrivateUse(cp));
				if (glyph == 0 && allowFallback && (kind == CharKind.Glyph || (kind == CharKind.Space && this.css is not null)) && faceIndex == 0 && !noFallback)
				{
					// Chromium picks the fallback font of each character by itself (kana take Yu Gothic after Han took
					// Microsoft YaHei): the chain of the character; else the chain of the whole text, as GDI+.
					IReadOnlyList<LayoutFace> candidates;
					if (cssControlBoxes)
					{
						candidates = this.font.Fallback!.GetFallbackChain(one.Slice(0, EncodeUtf16(display, one)), primary, chromiumWindows: true);
					}
					else
					{
						candidates = chain ??= this.font.Fallback!.GetFallbackChain(text, primary, cssControlBoxes);
					}

					// A lazy chain loads a candidate only when its cmap maps the character (FallbackChain).
					FallbackChain? lazy = candidates as FallbackChain;
					int candidateCount = lazy?.CandidateCount ?? candidates.Count;
					for (int k = 0; k < candidateCount; k++)
					{
						if (lazy is not null && !lazy.MayHave(k, display))
						{
							continue;
						}

						LayoutFace? candidate = lazy is not null ? lazy.Load(k) : candidates[k];
						if (candidate is null)
						{
							continue;
						}

						int g = controlBox && !IsCssControlFont(candidate) ? 0 : candidate.GetGlyph(display);
						if (g != 0)
						{
							glyph = g;
							target = candidate;
							faceIndex = this.GetFaceIndex(candidate);
							break;
						}
					}
				}

				if (!mark)
				{
					clusterFace = faceIndex;
					clusterCp = display;
					clusterStart = i;
				}
				else if (this.css is not null && glyph != 0 && faceIndex != clusterFace && clusterStart >= 0 && !inEmoji
					&& this.MoveClusterToFace(text, clusterStart, i, target, faceIndex))
				{
					// CSS: a mark from a fallback font takes its base and the marks before it along when that font has
					// them, as Blink falls back a grapheme cluster at a time (Verdana: q + U+0323 + U+0307 is drawn with
					// Times New Roman, which has U+0307).
					clusterFace = faceIndex;
				}

				// CSS: a space character no font has is the space glyph with the width HarfBuzz gives that space.
				float synthesized = -1F;
				if (glyph == 0 && kind == CharKind.Space && this.css is not null && FallbackSpaceUnits(primary, cp) is int spaceUnits)
				{
					glyph = primary.GetGlyph(' ');
					target = primary;
					faceIndex = 0;
					synthesized = this.CssUnitsAdvance(primary, spaceUnits);
					this.synthesizedSpaces.Add((i, synthesized));
				}

				// Combining marks do not advance (no GPOS positioning: they are drawn at the pen position).
				advance = mark ? 0 : synthesized >= 0F ? synthesized : this.css is not null ? this.CssAdvance(target, glyph)
					: this.AdvanceUnits(target, glyph) * (this.font.EmSize / target.UnitsPerEm) * this.tracking;
			}

			this.glyphs[i] = glyph;
			this.faceOf[i] = (byte)faceIndex;
			this.advances[i] = advance;
			i += units;
		}

		if (needsShaping)
		{
			this.Shape();
			foreach ((int index, float synthesizedAdvance) in this.synthesizedSpaces)
			{
				this.advances[index] = synthesizedAdvance;
			}
		}

		if (this.css is not null)
		{
			this.SetCssBreakKerning();
			if (this.letterSpacing != 0 || this.css.WordSpacing != 0)
			{
				this.ApplySpacing(this.css.WordSpacing);
			}
		}

		if (this.format.Kerning && this.css is null)
		{
			this.ApplyKerning();
		}

		if (this.letterSpacing != 0 && this.css is null)
		{
			this.ApplySpacing(0F);
		}
	}

	/// <summary>Adds the pair kerning of consecutive glyphs of the same face to the advance of the first.</summary>
	private void ApplyKerning()
	{
		int previous = -1;
		for (int i = 0; i < this.length; i++)
		{
			CharKind kind = this.kinds[i];
			if (kind == CharKind.Trail || (kind == CharKind.Glyph && this.advances[i] == 0 && previous >= 0))
			{
				continue;
			}

			if (kind is not (CharKind.Glyph or CharKind.Space) || this.glyphs[i] <= 0 || (this.shaped && this.clusterRole[i] != RoleNone))
			{
				// Shaped clusters got their kerning from GPOS.
				previous = -1;
				continue;
			}

			if (previous >= 0 && this.faceOf[previous] == this.faceOf[i])
			{
				LayoutFace face = this.faces[this.faceOf[i]];
				int kern = face.Face.GetKerning(this.glyphs[previous], this.glyphs[i]);
				this.advances[previous] += kern * (this.font.EmSize / face.UnitsPerEm) * this.tracking;
			}

			previous = i;
		}
	}

	/// <summary>
	/// Returns the glyph of code point <paramref name="cp"/> at <paramref name="i"/> in <paramref name="face"/>, with
	/// the variation sequence (cmap format 14) when a variation selector follows.
	/// </summary>
	private static int EmojiGlyph(LayoutFace face, ReadOnlySpan<char> text, int i, int units, int cp)
	{
		int next = i + units;
		if (next < text.Length && text[next] is (char)EmojiSequence.TextSelector or (char)EmojiSequence.EmojiSelector)
		{
			return face.Face.GetGlyphIndex(cp, text[next]);
		}

		return face.GetGlyph(cp);
	}

	/// <summary>
	/// Returns the face index for the emoji sequence [<paramref name="start"/>, <paramref name="end"/>), or -1 to
	/// keep the per character fallback (no face has the whole sequence).
	/// </summary>
	/// <remarks>
	/// <para>
	/// A browser behaviour reference: Chromium picks the font of a grapheme cluster as a whole (the first font whose
	/// shaping of the cluster has no missing glyph), trying the fonts of the font-family list first, so a text font
	/// that has every code point keeps the sequence (measured: <c>U+1F44D U+1F3FD</c> in Unifont Upper is two glyphs,
	/// 32 px at 16 px). Its system fallback for emoji presentation asks for the color emoji font first.
	/// </para>
	/// <para>
	/// With a variation selector the font must support the presentation: for VS16 a color font or a font that maps
	/// the variation sequence (measured: <c>U+2764 U+FE0F</c> in DejaVu Sans comes from Noto Color Emoji although
	/// DejaVu Sans has U+2764), for VS15 a font that is not a color font or maps the sequence (<c>U+2764 U+FE0E</c>
	/// with Noto Color Emoji as the font comes from a text font).
	/// </para>
	/// </remarks>
	private int SelectEmojiFace(ReadOnlySpan<char> text, int start, int end, EmojiPresentation presentation, int selector, IReadOnlyList<LayoutFace> chain)
	{
		LayoutFace primary = this.font.Face;
		int baseCp = UnicodeProperties.DecodeAt(text, start, out _);
		if (Supports(primary, text, start, end, presentation, selector, baseCp))
		{
			return 0;
		}

		if (presentation == EmojiPresentation.Emoji)
		{
			foreach (LayoutFace candidate in this.font.Fallback!.GetEmojiFaces(primary))
			{
				if (Supports(candidate, text, start, end, presentation, selector, baseCp))
				{
					return this.GetFaceIndex(candidate);
				}
			}
		}

		// A lazy chain loads a candidate only when its cmap maps the base character (FallbackChain).
		FallbackChain? lazy = chain as FallbackChain;
		int count = lazy?.CandidateCount ?? chain.Count;
		for (int k = 0; k < count; k++)
		{
			if (lazy is not null && !lazy.MayHave(k, baseCp))
			{
				continue;
			}

			LayoutFace? candidate = lazy is not null ? lazy.Load(k) : chain[k];
			if (candidate is not null && Supports(candidate, text, start, end, presentation, selector, baseCp))
			{
				return this.GetFaceIndex(candidate);
			}
		}

		return -1;

		static bool Supports(LayoutFace face, ReadOnlySpan<char> text, int start, int end, EmojiPresentation presentation, int selector, int baseCp)
		{
			if (selector != 0 && face.Face.Cmap.GetGlyph(baseCp, selector) == 0
				&& face.Face.HasColorGlyphs != (presentation == EmojiPresentation.Emoji))
			{
				return false;
			}

			// Every code point but the default ignorables (joiners, variation selectors, tags), which are never drawn.
			for (int k = start; k < end;)
			{
				int cp = UnicodeProperties.DecodeAt(text, k, out int units);
				k += units;
				if (!ShapingProperties.IsDefaultIgnorable(cp) && face.GetGlyph(cp) == 0)
				{
					return false;
				}
			}

			return true;
		}
	}

	private static bool IsMark(int cp)
	{
		UnicodeCategory category = UnicodeProperties.GetGeneralCategory(cp);
		return category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark;
	}

	private static bool IsRightToLeftTrigger(char c)
	{
		// Hebrew, Arabic, Syriac, Thaana, NKo, ... and the explicit bidi controls.
		if (char.IsSurrogate(c))
		{
			return true;
		}

		BidiClass bc = UnicodeProperties.GetBidiClass(c);
		return bc is BidiClass.R or BidiClass.AL or BidiClass.AN or BidiClass.RLE or BidiClass.RLO or BidiClass.RLI;
	}

	/// <summary>Gets the variation axis values of the text (CSS or GDI layout), or null.</summary>
	private FontVariationSettings? Variations => this.css is { } css ? css.Variations : this.format.FontSettings?.Variations;

	private int GetFaceIndex(LayoutFace face)
	{
		if (this.Variations is { } variations)
		{
			face = variations.Apply(face);
		}

		int index = this.faces.IndexOf(face);
		if (index < 0)
		{
			if (this.faces.Count >= byte.MaxValue)
			{
				return 0;
			}

			index = this.faces.Count;
			this.faces.Add(face);
		}

		return index;
	}

	/// <summary>Returns the position of the next tab stop after <paramref name="position"/>.</summary>
	private float NextTabStop(float position)
	{
		float[] stops = this.format.TabStops;
		if (stops.Length == 0 && this.css is not null)
		{
			return this.NextCssTabStop(position);
		}

		if (stops.Length == 0)
		{
			// GDI+ parity: the default layout has a tab stop every 4 em; the typographic layout none (tabs do not
			// advance), as measured on the goldens.
			if (this.format.IsTypographic)
			{
				return position;
			}

			float interval = this.font.EmSize * DefaultTabStopPerEm;
			return (MathF.Floor((position + Epsilon) / interval) + 1) * interval;
		}

		float stop = this.format.FirstTabOffset;
		float last = 0;
		for (int i = 0; i < stops.Length; i++)
		{
			last = stops[i];
			stop += last;
			if (stop > position + Epsilon)
			{
				return stop;
			}
		}

		// Beyond the last stop, the stops repeat at the last interval.
		// GDI+ parity: unverified (tab stops after the last explicit stop)
		if (last <= Epsilon)
		{
			return position;
		}

		return stop + ((MathF.Floor((position - stop + Epsilon) / last) + 1) * last);
	}

	/// <summary>Breaks the text into lines (all lines, or up to the visible ones when the format trims).</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void BreakLines()
	{
		if (this.css is not null)
		{
			this.BreakCssLines();
			return;
		}

		int n = this.length;
		bool wrap = !this.format.Has(TextLayoutFlags.NoWrap) && this.alongBounded;
		Grow(ref this.breaks, n + 1);
		if (wrap)
		{
			LineBreaker.GetBreakOpportunities(new ReadOnlySpan<char>(this.chars, 0, n), this.breaks);
		}

		int maxLines = this.GetMaxLines();
		int start = 0;
		while (start < n || (start == 0 && n == 0))
		{
			// The paragraph: up to the next hard break (CR LF counts as one).
			int end = start;
			while (end < n && this.kinds[end] != CharKind.Break)
			{
				end++;
			}

			int next = end;
			if (next < n)
			{
				next += this.chars[next] == '\r' && next + 1 < n && this.chars[next + 1] == '\n' ? 2 : 1;
			}

			if (!this.BreakParagraph(start, end, next, wrap, maxLines))
			{
				return;
			}

			start = next;
			if (n == 0)
			{
				break;
			}
		}
	}

	/// <summary>Returns how many lines the layout lays out at most.</summary>
	private int GetMaxLines()
	{
		if (!this.crossBounded || this.lineHeight <= 0)
		{
			return MaxLines;
		}

		if (this.format.Has(TextLayoutFlags.LineLimit))
		{
			// GDI+ parity: whole line spacings (MeasureString linesFilled with GenericTypographic, 75,750 measurements:
			// line n appears at n x line spacing). The first line fits once its ascent + descent does, the height
			// MeasureString gives one simple line: text drawn in the size measured for it (rounded up) is not lost
			// (WinForms-NT docs/sdm-issues/typographic-line-limit.md: OxyPlot's titles, Arial 14.4 pt bold measured
			// 21.45 high, drawn in 22 for a line spacing of 22.08).
			int whole = (int)Math.Min(MaxLines, MathF.Floor((this.crossLength + Epsilon) / this.lineHeight));
			float cell = (this.font.Face.Metrics.CellAscent + this.font.Face.Metrics.CellDescent) * this.scale;
			return whole == 0 && this.crossLength + Epsilon >= cell ? 1 : whole;
		}

		// GDI+ parity: with Trimming.None the layout continues to the end of the text (linesFilled counts every line).
		if (this.format.Trimming == TextTrimming.None)
		{
			return MaxLines;
		}

		// CSS boxes show every line that starts inside them.
		if (this.css is not null)
		{
			return (int)Math.Min(MaxLines, MathF.Ceiling((this.crossLength - Epsilon) / this.lineHeight));
		}

		// GDI+ parity: a partially visible last line is laid out when at least a quarter of its line spacing is inside
		// the layout rectangle. MeasureString linesFilled, heights 20 to 120 px, 25 families at 9 and 12 pt (Windows
		// Server 2025): line n appears at height (n - 1 + 1/4) x line spacing, exactly 3 and 4 px into the line for the
		// families whose line spacing is 12 and 16 px (Lucida Console, MS PGothic, Webdings), 5.32 (not em / 4 = 4) for
		// Segoe UI 12 pt. The first line is always laid out, however little of it is inside: Windows Forms measures
		// buttons and flow layout rows in areas shorter than a line and gets the width of the text (WinForms-NT,
		// MeasureString("Go", 16 px line, new SizeF(huge, 3), NoWrap) = 20 x 3).
		return (int)MathCompat.Clamp(MathF.Floor(((this.crossLength + Epsilon) / this.lineHeight) + 0.75F), 1F, MaxLines);
	}

	/// <summary>Breaks one paragraph; returns false when the line limit was reached.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private bool BreakParagraph(int start, int end, int next, bool wrap, int maxLines)
	{
		int s = start;
		do
		{
			if (this.lineCount >= maxLines)
			{
				this.TrimLastLine(s, end);
				return false;
			}

			int lineEnd = wrap ? this.FindLineEnd(s, end) : end;
			int contentEnd = lineEnd == end ? next : lineEnd;
			this.AddLine(s, lineEnd, contentEnd, end);
			if (!wrap && this.alongBounded && this.format.Trimming != TextTrimming.None && this.MeasureRun(s, end).Width > this.avail + Epsilon)
			{
				// A line that is not wrapped and does not fit is trimmed like the last visible line.
				this.TrimLine(ref this.lines[this.lineCount - 1], end);
			}

			s = lineEnd;
		}
		while (s < end);

		return true;
	}

	/// <summary>Returns the end of the line that starts at <paramref name="start"/> (greedy, UAX #14 opportunities).</summary>
	private int FindLineEnd(int start, int end)
	{
		float pos = 0;
		int lastBreak = -1;
		for (int i = start; i < end; i++)
		{
			CharKind kind = this.kinds[i];
			if (i > start && this.breaks[i] == LineBreakKind.Allowed && (!this.shaped || this.clusterRole[i] != RoleContinuation))
			{
				lastBreak = i;
			}

			if (kind == CharKind.Tab)
			{
				pos = this.NextTabStop(pos);
				continue;
			}

			if (kind != CharKind.Glyph)
			{
				// White space hangs at the end of the line; invisible characters have no width.
				pos += this.advances[i];
				continue;
			}

			float right = pos + this.advances[i];
			if (right > this.avail + Epsilon && i > start)
			{
				if (lastBreak > start)
				{
					return lastBreak;
				}

				// No opportunity in the line: break before this grapheme (GDI+ breaks words that do not fit), never
				// inside a shaped cluster.
				int at = this.ClusterStart(i, start);
				while (this.shaped && at > start + 1 && at < end && this.clusterRole[at] == RoleContinuation)
				{
					at--;
				}

				return at;
			}

			pos = right;
		}

		return end;
	}

	/// <summary>Returns the start of the grapheme cluster that contains <paramref name="index"/>.</summary>
	private int ClusterStart(int index, int lineStart)
	{
		ReadOnlySpan<char> text = new(this.chars, 0, this.length);
		int s = lineStart;
		while (s < index)
		{
			int next = TextSegmenter.NextGraphemeClusterBoundary(text, s);
			if (next > index)
			{
				return s == lineStart ? next : s;
			}

			s = next;
		}

		return Math.Max(index, lineStart + 1);
	}

	private void AddLine(int start, int end, int contentEnd, int paragraphEnd)
	{
		Grow(ref this.lines, this.lineCount + 1);
		this.lines[this.lineCount++] = new Line
		{
			Start = start,
			End = end,
			SourceEnd = contentEnd,
			ParagraphEnd = paragraphEnd,
			SuffixStart = end,
			SuffixEnd = end,
		};
	}

	/// <summary>Measures [start, end) as one line: the width without, and with, trailing white space.</summary>
	private (float Width, float WidthWithTrailing) MeasureRun(int start, int end, float pos = 0)
	{
		float ink = pos;
		for (int i = start; i < end; i++)
		{
			switch (this.kinds[i])
			{
				case CharKind.Tab:
					pos = this.NextTabStop(pos);

					// CSS: preserved tabs are white space, which hangs at the end of a line.
					ink = this.css is null ? pos : ink;
					break;
				case CharKind.Glyph:
					pos += this.PlacedAdvance(i);
					ink = pos;
					break;
				case CharKind.Space:
					pos += this.PlacedAdvance(i);
					break;
			}
		}

		return (ink, pos);
	}

	/// <summary>Places the glyphs of the visible lines and the decorations.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void Place()
	{
		int visible = this.lineCount;

		// The block aligned across the lines includes the extra height GDI+ measures (1/8 em, default layout).
		float blockHeight = this.LinesHeight(visible) + (this.format.IsTypographic || this.css is not null ? 0F : this.font.EmSize * ExtraHeightPerEm);

		// Vertical text: layout space runs from the right edge, so near and far swap (and the lines are reversed).
		TextAlignment lineAlignment = this.format.LineAlignment;
		if (this.vertical && lineAlignment != TextAlignment.Center)
		{
			lineAlignment = lineAlignment == TextAlignment.Near ? TextAlignment.Far : TextAlignment.Near;
		}

		this.blockTop = lineAlignment switch
		{
			TextAlignment.Center => this.crossBounded ? (this.crossLength - blockHeight) / 2F : -blockHeight / 2F,
			TextAlignment.Far => this.crossBounded ? this.crossLength - blockHeight : -blockHeight,
			_ => 0F,
		};

		// GDI+ swaps near and far for right-to-left text.
		TextAlignment alignment = this.format.Alignment;
		if (this.rightToLeft && alignment != TextAlignment.Center)
		{
			alignment = alignment == TextAlignment.Near ? TextAlignment.Far : TextAlignment.Near;
		}

		bool measureTrailing = this.format.Has(TextLayoutFlags.MeasureTrailingSpaces);
		float minX = float.PositiveInfinity, minY = float.PositiveInfinity, maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
		for (int k = 0; k < visible; k++)
		{
			ref Line line = ref this.lines[k];
			this.SetSpaceExtra(line);
			(float width, float withTrailing) = this.MeasureLine(ref line);
			if (this.justify is not null && this.JustifyCssLine(ref line, width) is float stretched)
			{
				withTrailing += stretched - width;
				width = stretched;
			}

			float extent = measureTrailing ? withTrailing : width;
			line.Width = width;
			line.WidthWithTrailing = withTrailing;
			float offset = alignment switch
			{
				TextAlignment.Center => this.alongBounded ? this.padding + ((this.avail - extent) / 2F) : -extent / 2F,
				TextAlignment.Far => this.alongBounded ? this.padding + this.avail - extent : -extent - this.padding,
				_ => this.padding,
			};

			// Right-to-left lines with trailing white space: the white space is at the left end (rule L1).
			if (this.bidi is not null && !measureTrailing && (this.bidi.GetParagraph(Math.Min(line.Start, this.length - 1)).Level & 1) != 0)
			{
				offset -= withTrailing - width;
			}

			float baseline = this.LineTop(k) + this.LineAscent(k);
			if (this.GridFitScale > 0 && !this.vertical)
			{
				if (this.hasVdmx && this.css is null)
				{
					// Grid fitting puts the line top on a whole device pixel and the baseline the rounded-up ascent below.
					float top = MathF.Ceiling((this.originY + baseline - this.ascent) * this.GridFitScale);
					baseline = ((top + MathF.Ceiling(this.ascent * this.GridFitScale)) / this.GridFitScale) - this.originY;
				}
				else
				{
					// GDI+ parity: a face without a VDMX table has its baseline on the device pixel nearest to the line top
					// plus the ascent, each line on its own: text/complex-hebrew-wrap (16 px, ascent 17.09, line spacing
					// 21.76 from y 4: baselines 21, 43, 65 and 86 px), text/complex-devanagari-wrap (ascent 14.34: 18, 39)
					// and text/complex-arabic-wrap (ascent 21.98: 26, 60, 94 and 127). Faces with a VDMX table keep the
					// rule above, which matches the Arial goldens (Arial's VDMX yMax at 16 ppem is 15 for an ascent of
					// 14.48), and its clones (above); Times New Roman and Courier New have VDMX too (the corpus substitutes on
					// Linux do not).
					float exact = (this.originY + baseline) * this.GridFitScale;
					baseline = (MathF.Round(exact) / this.GridFitScale) - this.originY;
				}
			}

			line.Offset = offset;
			int firstPlaced = this.placedCount;
			this.PlaceLine(k, ref line, offset, baseline);
			if (line.Width > 0 || line.HasEllipsis)
			{
				minX = MathF.Min(minX, offset);
				maxX = MathF.Max(maxX, offset + line.Width);
				minY = MathF.Min(minY, baseline - this.LineAscent(k));
				maxY = MathF.Max(maxY, baseline - this.LineAscent(k) + this.LineBoxHeight(k));
			}

			this.AddDecorations(ref line, offset, baseline, firstPlaced);
		}

		this.InkBounds = minX <= maxX ? RectangleF.FromLTRB(minX, minY, maxX, maxY) : RectangleF.Empty;
		this.PlaceHotkeys();
	}

	/// <summary>Measures a line including its trimming (prefix, ellipsis, suffix).</summary>
	private (float Width, float WidthWithTrailing) MeasureLine(ref Line line)
	{
		if (line.HasHyphen)
		{
			// The hyphen follows the content.
			(float content, _) = this.MeasureRun(line.Start, line.End);
			float width = content + this.HyphenWidth(line.End - 1);
			return (width, width);
		}

		if (!line.HasEllipsis)
		{
			return this.MeasureRun(line.Start, line.End);
		}

		(float w, _) = this.MeasureRun(line.Start, line.End);
		w += this.EllipsisWidth();
		(float w2, float t2) = this.MeasureRun(line.SuffixStart, line.SuffixEnd, w);
		return line.SuffixEnd > line.SuffixStart ? (w2, t2) : (w, w);
	}

	/// <summary>Places the glyphs of one line in visual order.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void PlaceLine(int lineIndex, ref Line line, float offset, float baseline)
	{
		int count = (line.End - line.Start) + (line.SuffixEnd - line.SuffixStart);
		Grow(ref this.order, count + 1);
		int c = 0;
		for (int i = line.Start; i < line.End; i++)
		{
			this.order[c++] = i;
		}

		int ellipsisAt = line.HasEllipsis ? c : -1;
		for (int i = line.SuffixStart; i < line.SuffixEnd; i++)
		{
			this.order[c++] = i;
		}

		Span<int> map = new(this.order, 0, c);
		if (this.bidi is not null && c > 0)
		{
			this.ReorderLine(ref line, map, ref ellipsisAt);
		}

		// The hyphen of a line broken at a soft hyphen: after it in visual order (before it in a right-to-left run).
		int hyphenAt = -1;
		if (line.HasHyphen)
		{
			int shy = line.End - 1;
			int at = map.IndexOf(shy);
			bool rtl = this.bidi is not null && (this.bidi.Levels[shy] & 1) != 0;
			hyphenAt = at < 0 ? c : rtl ? at : at + 1;
		}

		float pos = 0;
		for (int v = 0; v <= c; v++)
		{
			if (v == ellipsisAt)
			{
				pos = this.PlaceEllipsis(offset + pos, baseline) - offset;
			}

			if (v == hyphenAt)
			{
				pos = this.PlaceHyphen(line.End - 1, offset + pos, baseline) - offset;
			}

			if (v == c)
			{
				break;
			}

			int i = map[v];
			this.lineOf[i] = lineIndex;
			CharKind kind = this.kinds[i];
			if (kind == CharKind.Trail)
			{
				continue;
			}

			float start = pos;
			if (kind == CharKind.Tab)
			{
				pos = this.NextTabStop(pos);
			}
			else
			{
				pos += this.PlacedAdvance(i);
			}

			this.posStart[i] = offset + start;
			this.posEnd[i] = offset + pos;
			if (kind == CharKind.Glyph && this.shaped && this.clusterRole[i] is RoleHead or RoleHeadRtl)
			{
				this.PlaceCluster(i, offset + start, baseline);
			}
			else if (kind == CharKind.Glyph && this.glyphs[i] >= 0)
			{
				this.AddGlyph(this.faceOf[i], this.glyphs[i], offset + start, baseline, i, i + 1 < this.length && char.IsHighSurrogate(this.chars[i]) && char.IsLowSurrogate(this.chars[i + 1]) ? 2 : 1);
			}
		}

		if (this.shaped)
		{
			this.SplitClusterExtents(lineIndex, line.Start, line.End);
			this.SplitClusterExtents(lineIndex, line.SuffixStart, line.SuffixEnd);
		}
	}

	/// <summary>Reorders a line for display (UAX #9 rules L1, L2), moving the ellipsis with its neighbour.</summary>
	private void ReorderLine(ref Line line, Span<int> map, ref int ellipsisAt)
	{
		int c = map.Length;
		Grow(ref this.levels, c);
		Span<byte> lineLevels = new(this.levels, 0, c);
		BidiText bidi = this.bidi!;
		if (line.SuffixEnd == line.SuffixStart && line.End > line.Start)
		{
			bidi.GetLineLevels(line.Start, line.End - line.Start, lineLevels);
		}
		else
		{
			for (int v = 0; v < c; v++)
			{
				lineLevels[v] = bidi.Levels[map[v]];
			}
		}

		bool any = false;
		foreach (byte l in lineLevels)
		{
			any |= l != 0;
		}

		if (!any)
		{
			return;
		}

		// Keep each surrogate pair together: the trail follows its lead after the reversal.
		int anchor = ellipsisAt > 0 ? map[ellipsisAt - 1] : -1;
		BidiText.ReorderByLevels(lineLevels, map);
		for (int v = 0; v + 1 < c; v++)
		{
			if (this.kinds[map[v]] == CharKind.Trail && map[v + 1] == map[v] - 1)
			{
				(map[v], map[v + 1]) = (map[v + 1], map[v]);
				v++;
			}
		}

		if (anchor >= 0)
		{
			int at = map.IndexOf(anchor);
			bool rtl = (bidi.Levels[anchor] & 1) != 0;
			ellipsisAt = rtl ? at : at + 1;
		}
	}

	/// <summary>Moves the edges of a character range in device space, rounded to 1/16 px first, up to whole pixels.</summary>
	/// <param name="r">The range rectangle in device pixels.</param>
	/// <returns>The rectangle on whole device pixels.</returns>
	// GDI+ parity: with a grid-fitting TextRenderingHint, MeasureCharacterRanges returns whole device pixels: each edge
	// (not the width) goes up to the next pixel, e.g. text/measure-character-ranges-wrapped-centred x 37.5 w 31 -> 38 w 31
	// and lines at 0 and 16.87 high 16.87 -> y 0 h 17 and y 17 h 17; text/complex-devanagari-character-ranges y 4 h 27.82
	// -> h 28; text/complex-hebrew-character-ranges h 29.01 -> 29; Courier New 9 pt (7.2 px per character, not grid
	// fitted): 7.2 -> 8, 14.4 -> 15, 21.6 -> 22, 108.018 -> 108, 144.023 -> 144, and 12 pt (9.6016 px): 192.031 -> 193
	// (Windows Server 2025): the edges are on the 1/16 px grid (192.031 rounds to 192.0625) before they go up.
	public static RectangleF SnapRangeToPixels(RectangleF r)
	{
		static float Up(float v) => MathF.Ceiling(MathF.Floor((v * 16F) + 0.5F) / 16F);
		return RectangleF.FromLTRB(Up(r.Left), Up(r.Top), Up(r.Right), Up(r.Bottom));
	}

	/// <summary>Adds the ellipsis glyph(s) at <paramref name="x"/>; returns the pen position after it.</summary>
	private float PlaceEllipsis(float x, float baseline)
	{
		LayoutFace face = this.font.Face;
		int glyph = face.GetGlyph(Ellipsis);
		float unit = this.scale * this.tracking;
		if (glyph != 0)
		{
			this.AddGlyph(0, glyph, x, baseline);
			return x + (this.AdvanceUnits(face, glyph) * unit);
		}

		int dot = face.GetGlyph('.');
		float dotAdvance = this.AdvanceUnits(face, dot) * unit;
		for (int i = 0; i < 3; i++)
		{
			this.AddGlyph(0, dot, x, baseline);
			x += dotAdvance;
		}

		return x;
	}

	/// <summary>
	/// Returns the face and glyph of the hyphen shown at the soft hyphen <paramref name="shy"/> (CSS
	/// <c>hyphenate-character: auto</c>: U+2010 when the font has it, else the hyphen-minus).
	/// </summary>
	private (int FaceIndex, int Glyph) HyphenGlyph(int shy)
	{
		int faceIndex = shy >= 0 && shy < this.length ? this.faceOf[shy] : 0;
		LayoutFace face = this.faces[faceIndex];
		int glyph = face.GetGlyph('\u2010');
		if (glyph == 0)
		{
			glyph = face.GetGlyph('-');
		}

		if (glyph == 0 && faceIndex != 0)
		{
			faceIndex = 0;
			face = this.faces[0];
			glyph = face.GetGlyph('\u2010') is int g and not 0 ? g : face.GetGlyph('-');
		}

		return (faceIndex, glyph);
	}

	/// <summary>Returns the advance of the hyphen shown at the soft hyphen <paramref name="shy"/>.</summary>
	private float HyphenWidth(int shy)
	{
		(int faceIndex, int glyph) = this.HyphenGlyph(shy);
		LayoutFace face = this.faces[faceIndex];
		return this.css is not null ? this.CssAdvance(face, glyph) : this.AdvanceUnits(face, glyph) * this.scale * this.tracking;
	}

	/// <summary>Adds the hyphen shown at the soft hyphen <paramref name="shy"/> at <paramref name="x"/>; returns the pen position after it.</summary>
	private float PlaceHyphen(int shy, float x, float baseline)
	{
		(int faceIndex, int glyph) = this.HyphenGlyph(shy);
		if (glyph != 0)
		{
			this.AddGlyph(faceIndex, glyph, x, baseline);
		}

		return x + this.HyphenWidth(shy);
	}

	private float EllipsisWidth()
	{
		LayoutFace face = this.font.Face;
		int glyph = face.GetGlyph(Ellipsis);
		float unit = this.scale * this.tracking;
		return glyph != 0 ? this.AdvanceUnits(face, glyph) * unit : 3 * this.AdvanceUnits(face, face.GetGlyph('.')) * unit;
	}

	private void AddGlyph(int faceIndex, int glyph, float x, float baseline, int sourceStart = 0, int sourceCount = 0)
	{
		Grow(ref this.placed, this.placedCount + 1);
		Grow(ref this.placedSource, this.placedCount + 1);
		this.placedSource[this.placedCount] = (sourceStart, sourceCount);
		this.placed[this.placedCount++] = new PlacedGlyph(faceIndex, glyph, x, baseline);
	}

	/// <summary>Adds the underline and strikeout of a line.</summary>
	private void AddDecorations(ref Line line, float offset, float baseline, int firstPlaced)
	{
		if (!this.font.Underline && !this.font.Strikeout)
		{
			return;
		}

		float extent = this.format.Has(TextLayoutFlags.MeasureTrailingSpaces) ? line.WidthWithTrailing : line.Width;
		if (extent <= 0)
		{
			return;
		}

		if (this.font.Underline)
		{
			RectangleF underline = this.UnderlineRect(offset, offset + extent, baseline);
			if (this.css?.SkipInk ?? this.format.FontSettings?.SkipInk == true)
			{
				this.AddSkipInkUnderline(underline, firstPlaced);
			}
			else
			{
				this.decorations.Add(underline);
			}
		}

		if (this.font.Strikeout)
		{
			GdiMetricsView m = new(this.font.Face, this.scale);
			float bottom = baseline - m.StrikeoutPosition;
			this.decorations.Add(RectangleF.FromLTRB(offset, bottom - m.StrikeoutThickness, offset + extent, bottom));
		}
	}

	private RectangleF UnderlineRect(float left, float right, float baseline)
	{
		GdiMetricsView m = new(this.font.Face, this.scale);
		float top = baseline - m.UnderlinePosition;
		return RectangleF.FromLTRB(left, top, right, top + m.UnderlineThickness);
	}

	/// <summary>Adds the underlines of the hotkey characters (HotkeyPrefix.Show).</summary>
	private void PlaceHotkeys()
	{
		for (int h = 0; h < this.hotkeyCount; h++)
		{
			int i = this.hotkeys[h];
			if (i >= this.length || this.lineOf[i] < 0 || this.kinds[i] != CharKind.Glyph || this.posEnd[i] <= this.posStart[i])
			{
				continue;
			}

			// The underline spans the advance of the character, without the tracking and the letter spacing of the font.
			float spacing = this.css is null && this.letterSpacing != 0 && this.TakesSpacing(i) ? this.letterSpacing : 0F;
			float baseline = this.LineTop(this.lineOf[i]) + this.LineAscent(this.lineOf[i]);
			float right = this.posStart[i] + ((this.posEnd[i] - this.posStart[i] - spacing) / this.tracking);
			this.decorations.Add(this.UnderlineRect(this.posStart[i], right, baseline));
		}
	}

	/// <summary>
	/// Returns whether GDI+ measures the text as one simple run, whose height is the ascent plus the descent (else it is
	/// the line spacing): every character drawn by the font itself (no fallback font, no missing glyph), without
	/// shaping (complex scripts, combining marks), right-to-left text, line breaks (a trailing one too) or invisible
	/// characters. Wisej QA #3106, from GDI+'s typographic MeasureString of Arial 12 pt: Latin, Greek, Cyrillic,
	/// Armenian, Vietnamese, box drawing and math 17.88; CJK, Georgian, Hebrew, Arabic, Indic, emoji, arrows, combining
	/// marks, tabs, U+3000, controls and "abc\n" 18.40.
	/// </summary>
	private bool IsSimpleText()
	{
		if (this.shaped || this.bidi is not null)
		{
			return false;
		}

		for (int i = 0; i < this.length; i++)
		{
			switch (this.kinds[i])
			{
				case CharKind.Break or CharKind.Invisible or CharKind.Tab:
					return false;
				case CharKind.Glyph or CharKind.Space when this.faceOf[i] != 0 || this.glyphs[i] == 0:
					return false;
			}
		}

		return true;
	}

	/// <summary>
	/// Measures one line of printable ASCII in the default GDI format without a layout rectangle, as <see cref="Run"/>
	/// does; returns false for text that needs the layout (other characters, or a glyph the face does not have).
	/// </summary>
	public static bool TryMeasureSimpleLine(string text, LayoutFace face, float em, out SizeF size)
	{
		size = default;
		float perUnit = em / face.UnitsPerEm;
		float pos = 0F;
		float ink = 0F;
		foreach (char c in text)
		{
			if (c is < ' ' or > '~')
			{
				return false;
			}

			int glyph = face.GetGlyph(c);
			if (glyph == 0)
			{
				return false;
			}

			pos += (face.Face.GetAdvanceWidth(glyph) + face.GetBoldUnits(glyph)) * perUnit * TextLayoutFormat.DefaultTracking;
			if (c != ' ')
			{
				ink = pos;
			}
		}

		size = new SizeF(ink + (2 * (em * PaddingPerEm)), ((face.Metrics.CellAscent + face.Metrics.CellDescent) * perUnit) + (em * ExtraHeightPerEm));
		return true;
	}

	/// <summary>Computes the measured size, the characters fitted and the lines filled.</summary>
	private void Measure()
	{
		int visible = this.lineCount;
		bool measureTrailing = this.format.Has(TextLayoutFlags.MeasureTrailingSpaces);
		float along = 0;
		for (int k = 0; k < visible; k++)
		{
			along = MathF.Max(along, measureTrailing ? this.lines[k].WidthWithTrailing : this.lines[k].Width);
		}

		along += 2 * this.padding;
		float extra = this.format.IsTypographic ? 0F : this.font.EmSize * ExtraHeightPerEm;
		bool simple = visible == 1 && !(this.font.LineHeight > 0) && !this.hasTabs && !this.trimmed && !this.vertical && !this.rightToLeft
			&& this.format.HotkeyPrefix == HotkeyPrefixMode.None && this.IsSimpleText();
		this.simpleLineHeight = simple ? (this.font.Face.Metrics.CellAscent + this.font.Face.Metrics.CellDescent) * this.scale : 0F;
		float cross = simple ? this.simpleLineHeight + extra : (visible * this.lineHeight) + extra;

		if (!this.format.Has(TextLayoutFlags.NoClip))
		{
			if (this.alongBounded)
			{
				along = MathF.Min(along, this.alongLength);
			}

			if (this.crossBounded)
			{
				cross = MathF.Min(cross, this.crossLength);
			}
		}

		this.Size = this.vertical ? new SizeF(cross, along) : new SizeF(along, cross);
		this.LinesFilled = visible;

		int fitted = 0;
		if (visible > 0)
		{
			// EllipsisPath (a suffix after the ellipsis): GDI+ reports the whole text as fitted.
			ref Line last = ref this.lines[visible - 1];
			int end = last.HasEllipsis && last.SuffixEnd > last.SuffixStart ? this.length : last.SourceEnd;
			fitted = end >= this.length ? this.text.Length : this.source[end];
		}

		this.CharactersFitted = fitted;
	}

	/// <summary>Reads GDI metrics in layout units.</summary>
	private readonly struct GdiMetricsView
	{
		public GdiMetricsView(LayoutFace face, float scale)
		{
			OpenType.GdiFontMetrics m = face.Metrics;
			this.UnderlinePosition = m.UnderlinePosition * scale;
			this.UnderlineThickness = Math.Max(1, m.UnderlineThickness) * scale;
			this.StrikeoutPosition = m.StrikeoutPosition * scale;
			this.StrikeoutThickness = Math.Max(1, m.StrikeoutThickness) * scale;
		}

		public float UnderlinePosition { get; }

		public float UnderlineThickness { get; }

		public float StrikeoutPosition { get; }

		public float StrikeoutThickness { get; }
	}

	/// <summary>One line: display code units [Start, End), then an optional ellipsis and suffix [SuffixStart, SuffixEnd).</summary>
	private struct Line
	{
		/// <summary>The first code unit.</summary>
		public int Start;

		/// <summary>The end of the first segment.</summary>
		public int End;

		/// <summary>The end of the line in the text, after a hard break (for charactersFitted).</summary>
		public int SourceEnd;

		/// <summary>The end of the paragraph of the line.</summary>
		public int ParagraphEnd;

		/// <summary>The start of the segment after the ellipsis.</summary>
		public int SuffixStart;

		/// <summary>The end of the segment after the ellipsis.</summary>
		public int SuffixEnd;

		/// <summary>Whether the line shows an ellipsis.</summary>
		public bool HasEllipsis;

		/// <summary>The width without trailing white space.</summary>
		public float Width;

		/// <summary>The width with trailing white space.</summary>
		public float WidthWithTrailing;

		/// <summary>The offset of the line start along the line axis.</summary>
		public float Offset;

		/// <summary>Whether the line ends at a soft wrap (CSS layout: its trailing white space hangs).</summary>
		public bool SoftWrap;

		/// <summary>Whether the line ends at a soft hyphen that shows a hyphen (CSS <c>hyphens: manual</c>).</summary>
		public bool HasHyphen;
	}
}
