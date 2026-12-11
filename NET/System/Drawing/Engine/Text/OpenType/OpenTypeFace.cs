// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Text.OpenType.Hinting;
using System.Numerics;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// One font face of an sfnt file or collection: tables, character mapping, metrics, outlines and kerning. Instances are
/// immutable after construction except for lazily parsed tables, and safe to use from several threads.
/// </summary>
internal sealed class OpenTypeFace
{
	private static long nextId;

	[ThreadStatic]
	private static GlyphOutlineBuilder? threadBuilder;

	private readonly FontData file;
	private readonly TableRecord hmtx;
	private readonly TableRecord vmtx;
	private readonly int numberOfHMetrics;
	private readonly int numberOfVMetrics;
	private readonly GlyfTable? glyf;
	private readonly GvarTable? gvar;
	private readonly HvarTable? hvar;
	private readonly int[] asciiGlyphs = new int[128];
	private CffTable? cff;
	private Exception? cffError;
	private KernTable? kern;
	private GposTable? gpos;
	private GsubTable? gsub;
	private GdefTable? gdef;
	private FvarTable? fvar;
	private NameTable? names;
	private GdiFontMetrics? metrics;

	// The xxxLoaded flags are written with release and read with acquire semantics, so a thread that sees a flag set
	// also sees the table parsed by another thread (two threads may parse the same table; both results are equal).
	private bool kernLoaded;
	private bool gposLoaded;
	private bool gsubLoaded;
	private bool gdefLoaded;
	private bool fvarLoaded;
	private HintingFace? hinting;
	private bool hintingLoaded;
	private BitmapStrikes? bitmaps;
	private bool bitmapsLoaded;
	private ColorLayerTable? colorLayers;
	private bool colorLayersLoaded;
	private PaintedGlyphs? painted;
	private System.Collections.Concurrent.ConcurrentDictionary<FontPaletteSelection, ColorLayerTable?>? paletteLayers;
	private bool paintedLoaded;

	/// <summary>Initializes a new instance of the <see cref="OpenTypeFace"/> class.</summary>
	/// <remarks>Parses the face whose table directory starts at <paramref name="directoryOffset"/>.</remarks>
	/// <param name="file">The whole sfnt or collection file (not copied; must not change afterwards).</param>
	/// <param name="directoryOffset">The offset of the table directory.</param>
	/// <param name="faceIndex">The index of the face in its collection (0 for single fonts).</param>
	/// <exception cref="InvalidDataException">The font is malformed or misses a required table.</exception>
	/// <exception cref="NotSupportedException">The font flavour is not supported.</exception>
	public OpenTypeFace(byte[] file, int directoryOffset = 0, int faceIndex = 0)
		: this(FontData.FromArray(file), directoryOffset, faceIndex, null)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="OpenTypeFace"/> class.</summary>
	/// <remarks>Parses the face whose table directory starts at <paramref name="directoryOffset"/>.</remarks>
	/// <param name="file">The whole sfnt or collection file (an array or a read-only mapping).</param>
	/// <param name="directoryOffset">The offset of the table directory.</param>
	/// <param name="faceIndex">The index of the face in its collection (0 for single fonts).</param>
	/// <exception cref="InvalidDataException">The font is malformed or misses a required table.</exception>
	/// <exception cref="NotSupportedException">The font flavour is not supported.</exception>
	public OpenTypeFace(FontData file, int directoryOffset, int faceIndex)
		: this(file, directoryOffset, faceIndex, null)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="OpenTypeFace"/> class for the instance at the design coordinates
	/// <paramref name="design"/> (one per fvar axis) of a TrueType variable font: its outlines (gvar), advances (HVAR,
	/// else the phantom points) and font metrics (MVAR) vary; null for the default instance.
	/// </summary>
	public OpenTypeFace(FontData file, int directoryOffset, int faceIndex, float[]? design)
	{
		Arguments.ThrowIfNull(file);
		this.file = file;
		this.FaceIndex = faceIndex;
		this.Id = Interlocked.Increment(ref nextId);
		this.Directory = SfntDirectory.Read(file.Span, directoryOffset);
		this.DirectoryOffset = directoryOffset;
		this.Design = design;

		this.Head = HeadTable.Parse(this.RequireTable(Tags.Head));
		this.Maxp = MaxpTable.Parse(this.RequireTable(Tags.Maxp));
		this.Hhea = HorizontalHeaderTable.Parse(this.RequireTable(Tags.Hhea));
		this.Directory.TryGet(Tags.Hmtx, out this.hmtx);
		this.numberOfHMetrics = Math.Min(this.Hhea.NumberOfLongMetrics, this.hmtx.Length / 4);

		// The tables a face keeps are read where they are, in the mapped file or the array of the font: not copied.
		this.Cmap = this.Directory.Contains(Tags.Cmap) ? CmapTable.Parse(this.GetTableBytes(Tags.Cmap)) : CmapTable.Parse([0, 0, 0, 0]);
		this.Os2 = this.TryParse(Tags.Os2, Os2Table.Parse);
		this.Post = this.TryParseBytes(Tags.Post, PostTable.Parse);
		this.Gasp = this.TryParse(Tags.Gasp, GaspTable.Parse);
		this.Vhea = this.TryParse(Tags.Vhea, HorizontalHeaderTable.Parse);
		if (this.Vhea is not null && this.Directory.TryGet(Tags.Vmtx, out this.vmtx))
		{
			this.numberOfVMetrics = Math.Min(this.Vhea.NumberOfLongMetrics, this.vmtx.Length / 4);
		}

		int glyphs = this.Maxp.NumGlyphs;
		if (this.Directory.TryGet(Tags.Glyf, out TableRecord glyfRecord) && this.Directory.TryGet(Tags.Loca, out TableRecord locaRecord))
		{
			this.OutlineFormat = OutlineFormat.TrueType;
			this.glyf = new GlyfTable(file, glyfRecord, locaRecord, this.Head.IndexToLocFormat, glyphs);
			glyphs = this.glyf.GlyphCount;
		}
		else if (this.Directory.Contains(Tags.Cff2))
		{
			this.OutlineFormat = OutlineFormat.Cff2;
			glyphs = Math.Min(glyphs, this.Cff.GlyphCount);
		}
		else if (this.Directory.Contains(Tags.Cff))
		{
			this.OutlineFormat = OutlineFormat.Cff;
			glyphs = Math.Min(glyphs, this.Cff.GlyphCount);
		}

		this.GlyphCount = glyphs;
		this.HasColorGlyphs = this.Directory.Contains(Tags.Cbdt) || this.Directory.Contains(Tags.Sbix)
			|| this.Directory.Contains(Tags.Colr) || this.Directory.Contains(Tags.SvgTable);
		if (design is not null && this.Fvar is { Axes.Count: > 0 } fvar && this.OutlineFormat is OutlineFormat.TrueType or OutlineFormat.Cff2)
		{
			AvarTable? avar = this.TryParse(Tags.Avar, AvarTable.Parse);
			FontVariation variation = FontVariation.Create(fvar, avar, design);
			if (!variation.IsDefault)
			{
				this.Variation = variation;
				if (this.OutlineFormat == OutlineFormat.Cff2)
				{
					// CFF2 has no phantom points: the advances vary with HVAR only (OpenType HVAR).
					try
					{
						this.Cff.SetVariation(variation);
					}
					catch (InvalidDataException)
					{
						// A malformed VariationStore: the outlines of the default instance.
					}
				}

				this.gvar = this.OutlineFormat == OutlineFormat.TrueType && this.Directory.Contains(Tags.Gvar) ? this.TryParse(Tags.Gvar, d => GvarTable.Parse(d.ToArray())) : null;
				this.hvar = this.Directory.Contains(Tags.Hvar) ? this.TryParse(Tags.Hvar, d => HvarTable.Parse(d.ToArray())) : null;
				MvarTable? mvar = this.Directory.Contains(Tags.Mvar) ? this.TryParse(Tags.Mvar, d => MvarTable.Parse(d.ToArray())) : null;
				if (mvar is not null)
				{
					float Delta(string tag) => mvar.GetDelta(Tags.Make(tag), variation);
					this.Hhea = this.Hhea.Vary(Delta);
					this.Os2 = this.Os2?.Vary(Delta);
				}
			}
		}

		for (int c = 0; c < 128; c++)
		{
			int g = this.Cmap.GetGlyph(c);
			this.asciiGlyphs[c] = g < glyphs ? g : 0;
		}
	}

	private delegate T SpanParser<T>(ReadOnlySpan<byte> data);

	/// <summary>Gets a process-unique identifier (cache key).</summary>
	public long Id { get; }

	/// <summary>Gets the index of the face in its collection.</summary>
	public int FaceIndex { get; }

	/// <summary>Gets the table directory.</summary>
	public SfntDirectory Directory { get; }

	/// <summary>Gets the offset of the table directory in <see cref="File"/>.</summary>
	internal int DirectoryOffset { get; }

	/// <summary>Gets the design coordinates the face was created with (one per fvar axis), or null for the default.</summary>
	internal float[]? Design { get; }

	/// <summary>Gets the <c>head</c> table.</summary>
	public HeadTable Head { get; }

	/// <summary>Gets the <c>maxp</c> table.</summary>
	public MaxpTable Maxp { get; }

	/// <summary>Gets the <c>hhea</c> table.</summary>
	public HorizontalHeaderTable Hhea { get; }

	/// <summary>Gets the <c>vhea</c> table, if any.</summary>
	public HorizontalHeaderTable? Vhea { get; }

	/// <summary>Gets the <c>OS/2</c> table, if any.</summary>
	public Os2Table? Os2 { get; }

	/// <summary>Gets the <c>post</c> table, if any.</summary>
	public PostTable? Post { get; }

	/// <summary>
	/// Gets the <c>name</c> table (empty when missing or malformed), decoded when it is first asked for: drawing text
	/// needs none of its strings (copyright, license and description texts in every language of the font).
	/// </summary>
	public NameTable Names
	{
		get
		{
			NameTable? table = Volatile.Read(ref this.names);
			if (table is null)
			{
				table = this.TryParse(Tags.Name, NameTable.Parse) ?? NameTable.Parse([0, 0, 0, 0, 0, 6]);
				table = Interlocked.CompareExchange(ref this.names, table, null) ?? table;
			}

			return table;
		}
	}

	/// <summary>Gets the <c>cmap</c> table (empty when missing).</summary>
	public CmapTable Cmap { get; }

	/// <summary>Gets the <c>gasp</c> table, if any.</summary>
	public GaspTable? Gasp { get; }

	/// <summary>Gets the TrueType outline tables, or <see langword="null"/> for CFF and bitmap-only fonts.</summary>
	public GlyfTable? Glyf => this.glyf;

	/// <summary>Gets how glyph outlines are stored.</summary>
	public OutlineFormat OutlineFormat { get; }

	/// <summary>
	/// Gets a value indicating whether the face has color glyphs (<c>CBDT</c>, <c>sbix</c>, <c>COLR</c> or <c>SVG </c>):
	/// a color emoji font, which the CSS layout prefers for emoji presentation.
	/// </summary>
	public bool HasColorGlyphs { get; }

	/// <summary>
	/// Gets the number of usable glyphs: <c>maxp.numGlyphs</c> bounded by the glyphs the outline tables really hold.
	/// </summary>
	public int GlyphCount { get; }

	/// <summary>Gets the units per em.</summary>
	public int UnitsPerEm => this.Head.UnitsPerEm;

	/// <summary>Gets the <c>fvar</c> table, if any (variable font).</summary>
	public FvarTable? Fvar
	{
		get
		{
			if (!Volatile.Read(ref this.fvarLoaded))
			{
				this.fvar = this.TryParse(Tags.Fvar, FvarTable.Parse);
				Volatile.Write(ref this.fvarLoaded, true);
			}

			return this.fvar;
		}
	}

	/// <summary>Gets a value indicating whether the font is a variable font (rendered at its default instance).</summary>
	public bool IsVariable => this.Directory.Contains(Tags.Fvar);

	/// <summary>Gets the instance of a variable font this face is, or null for a static font or the default instance.</summary>
	public FontVariation? Variation { get; }

	/// <summary>Gets the CFF/CFF2 table.</summary>
	/// <exception cref="InvalidOperationException">The face has no CFF outlines.</exception>
	/// <exception cref="InvalidDataException">The CFF table is malformed.</exception>
	public CffTable Cff
	{
		get
		{
			if (this.cff is not null)
			{
				return this.cff;
			}

			if (this.cffError is not null)
			{
				throw this.cffError is NotSupportedException ? new NotSupportedException(this.cffError.Message) : new InvalidDataException(this.cffError.Message);
			}

			bool cff2 = this.Directory.Contains(Tags.Cff2);
			if (!cff2 && !this.Directory.Contains(Tags.Cff))
			{
				throw new InvalidOperationException("The face has no CFF outlines.");
			}

			try
			{
				this.cff = CffTable.Parse(this.GetTableMemory(cff2 ? Tags.Cff2 : Tags.Cff), cff2, this.UnitsPerEm);
			}
			catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
			{
				this.cffError = ex;
				throw;
			}

			return this.cff;
		}
	}

	/// <summary>Gets the <c>kern</c> table, if any (a malformed one is ignored).</summary>
	public KernTable? Kern
	{
		get
		{
			if (!Volatile.Read(ref this.kernLoaded))
			{
				this.kern = this.TryParseOptional(Tags.Kern, KernTable.Parse);
				Volatile.Write(ref this.kernLoaded, true);
			}

			return this.kern;
		}
	}

	/// <summary>Gets the <c>GPOS</c> table, if any (a malformed one is ignored).</summary>
	public GposTable? Gpos
	{
		get
		{
			if (!Volatile.Read(ref this.gposLoaded))
			{
				this.gpos = this.TryParseBytes(Tags.Gpos, static d => new GposTable(d));
				Volatile.Write(ref this.gposLoaded, true);
			}

			return this.gpos;
		}
	}

	/// <summary>Gets the <c>GSUB</c> table, if any (a malformed one is ignored).</summary>
	public GsubTable? Gsub
	{
		get
		{
			if (!Volatile.Read(ref this.gsubLoaded))
			{
				this.gsub = this.TryParseBytes(Tags.Gsub, static d => new GsubTable(d));
				Volatile.Write(ref this.gsubLoaded, true);
			}

			return this.gsub;
		}
	}

	/// <summary>Gets the <c>GDEF</c> table, if any (a malformed one is ignored).</summary>
	public GdefTable? Gdef
	{
		get
		{
			if (!Volatile.Read(ref this.gdefLoaded))
			{
				this.gdef = this.TryParseBytes(Tags.Gdef, static d => new GdefTable(d));
				Volatile.Write(ref this.gdefLoaded, true);
			}

			return this.gdef;
		}
	}

	/// <summary>
	/// Gets the TrueType hinting data (font and control value programs, per-size snapshots), or null for CFF and
	/// bitmap-only faces.
	/// </summary>
	public HintingFace? Hinting
	{
		get
		{
			if (!Volatile.Read(ref this.hintingLoaded))
			{
				// Instances are hinted like GDI: their programs see the varied points (gvar) and control values (cvar).
				this.hinting = HintingFace.Create(this);
				Volatile.Write(ref this.hintingLoaded, true);
			}

			return this.hinting;
		}
	}

	/// <summary>
	/// Gets the embedded bitmaps (<c>EBLC</c>/<c>EBDT</c>, <c>CBLC</c>/<c>CBDT</c>, <c>sbix</c>), or null when the face
	/// has none (malformed tables are ignored).
	/// </summary>
	public BitmapStrikes? Bitmaps
	{
		get
		{
			if (!Volatile.Read(ref this.bitmapsLoaded))
			{
				this.bitmaps = BitmapStrikes.Create(this);
				Volatile.Write(ref this.bitmapsLoaded, true);
			}

			return this.bitmaps;
		}
	}

	/// <summary>
	/// Gets the layered color glyphs (<c>COLR</c> version 0 records with the first <c>CPAL</c> palette), or null when
	/// the face has none (malformed tables are ignored).
	/// </summary>
	public ColorLayerTable? ColorLayers
	{
		get
		{
			if (!Volatile.Read(ref this.colorLayersLoaded))
			{
				ReadOnlySpan<byte> cpal = this.Directory.TryGet(Tags.Cpal, out TableRecord p) ? this.file.Slice(p.Offset, p.Length) : default;
				this.colorLayers = this.Directory.TryGet(Tags.Colr, out TableRecord c)
					? ColorLayerTable.Create(this.file.Slice(c.Offset, c.Length), cpal, this.GlyphCount)
					: null;
				Volatile.Write(ref this.colorLayersLoaded, true);
			}

			return this.colorLayers;
		}
	}

	/// <summary>
	/// Gets the color glyphs drawn from <c>COLR</c> version 1 paint graphs or <c>SVG</c> documents, or null when the face
	/// has neither (malformed tables are ignored).
	/// </summary>
	public PaintedGlyphs? Painted
	{
		get
		{
			if (!Volatile.Read(ref this.paintedLoaded))
			{
				ReadOnlySpan<byte> cpal = this.Directory.TryGet(Tags.Cpal, out TableRecord p) ? this.file.Slice(p.Offset, p.Length) : default;
				ReadOnlyMemory<byte> colr = this.Directory.TryGet(Tags.Colr, out TableRecord c) ? this.file.Memory.Slice(c.Offset, c.Length) : default;
				ReadOnlyMemory<byte> svg = this.Directory.TryGet(Tags.SvgTable, out TableRecord s) ? this.file.Memory.Slice(s.Offset, s.Length) : default;
				this.painted = colr.IsEmpty && svg.IsEmpty ? null : PaintedGlyphs.Create(this, colr, cpal, svg);
				Volatile.Write(ref this.paintedLoaded, true);
			}

			return this.painted;
		}
	}

	/// <summary>Gets the whole font file (read only; the tables and programs are offsets into it).</summary>
	internal FontData File => this.file;

	/// <summary>Gets the glyph variations of the instance (<see cref="Variation"/>), or null.</summary>
	internal GvarTable? Gvar => this.gvar;

	/// <summary>Gets a value indicating whether the advance widths of the instance vary by HVAR (not the phantom points).</summary>
	internal bool HasAdvanceVariations => this.hvar is not null;

	/// <summary>Gets the GDI-compatible metrics.</summary>
	public GdiFontMetrics Metrics => this.metrics ??= GdiFontMetrics.Compute(this);

	/// <summary>Gets the legacy family name (name ID 1, English) that GDI groups faces by.</summary>
	public string FamilyName => this.Names.GetName(NameIds.FamilyName) ?? this.Names.GetName(NameIds.TypographicFamilyName) ?? string.Empty;

	/// <summary>Gets the legacy subfamily name (name ID 2, English).</summary>
	public string SubfamilyName => this.Names.GetName(NameIds.SubfamilyName) ?? string.Empty;

	/// <summary>Gets the full name (name ID 4, English).</summary>
	public string FullName => this.Names.GetName(NameIds.FullName) ?? string.Empty;

	/// <summary>Gets the typographic family name (name ID 16, falling back to ID 1).</summary>
	public string TypographicFamilyName => this.Names.GetName(NameIds.TypographicFamilyName) ?? this.FamilyName;

	/// <summary>Gets the weight class (OS/2, or 700/400 from <c>head.macStyle</c>).</summary>
	public int Weight => this.Os2 is { WeightClass: > 0 } os2 ? os2.WeightClass : (this.Head.MacStyle & 1) != 0 ? 700 : 400;

	/// <summary>Gets a value indicating whether the face is bold as GDI sees it (OS/2 fsSelection bold, else <c>macStyle</c>, else weight ≥ 600).</summary>
	// GDI+ parity: unverified (GDI decides "bold" from usWeightClass >= 600 for LOGFONT matching; fsSelection for RIBBI)
	public bool IsBold => this.Os2 is { } os2 ? os2.IsBold || os2.WeightClass >= 600 : (this.Head.MacStyle & 1) != 0;

	/// <summary>Gets a value indicating whether the face is italic or oblique.</summary>
	public bool IsItalic => this.Os2 is { } os2 ? os2.IsItalic || os2.IsOblique : (this.Head.MacStyle & 2) != 0;

	/// <summary>Gets a value indicating whether the face is a symbol font (Windows Symbol cmap).</summary>
	public bool IsSymbol => this.Cmap.IsSymbol;

	/// <summary>Gets the bytes of a table as memory (kept by parsers without copying), or empty memory.</summary>
	public ReadOnlyMemory<byte> GetTableMemory(uint tag)
		=> this.Directory.TryGet(tag, out TableRecord r) ? this.file.Memory.Slice(r.Offset, r.Length) : default;

	/// <summary>Gets the bytes of a table for a parser that keeps them (not copied), or no bytes.</summary>
	public FontBytes GetTableBytes(uint tag)
		=> this.Directory.TryGet(tag, out TableRecord r) ? this.file.Bytes.Slice(r.Offset, r.Length) : default;

	/// <summary>Gets the raw bytes of a table, or an empty span.</summary>
	public ReadOnlySpan<byte> GetTable(uint tag)
		=> this.Directory.TryGet(tag, out TableRecord r) ? this.file.Slice(r.Offset, r.Length) : default;

	/// <summary>Maps a Unicode code point to a glyph index (0 for missing glyphs).</summary>
	public int GetGlyphIndex(int codePoint)
	{
		if ((uint)codePoint < 128u)
		{
			return this.asciiGlyphs[codePoint];
		}

		int g = this.Cmap.GetGlyph(codePoint);
		return g < this.GlyphCount ? g : 0;
	}

	/// <summary>Maps a code point with a variation selector (cmap format 14), falling back to the default glyph.</summary>
	public int GetGlyphIndex(int codePoint, int variationSelector)
	{
		int g = this.Cmap.GetGlyph(codePoint, variationSelector);
		if (g == 0)
		{
			return this.GetGlyphIndex(codePoint);
		}

		return g < this.GlyphCount ? g : 0;
	}

	/// <summary>Returns the advance width of <paramref name="glyph"/> in font units.</summary>
	public int GetAdvanceWidth(int glyph)
	{
		int advance = this.GetLongMetric(this.hmtx, this.numberOfHMetrics, glyph, advance: true);
		if (this.Variation is not { } variation || (uint)glyph >= (uint)this.GlyphCount)
		{
			return advance;
		}

		float delta = this.hvar is not null ? this.hvar.GetAdvanceDelta(glyph, variation)
			: this.gvar is not null ? this.glyf!.GetPhantomAdvanceDelta(glyph, this.gvar, variation)
			: 0F;
		return Math.Max(0, (int)MathF.Round(advance + delta));
	}

	/// <summary>Returns the advance width of <paramref name="glyph"/> in font units in hmtx (not varied).</summary>
	internal int GetDefaultAdvanceWidth(int glyph) => this.GetLongMetric(this.hmtx, this.numberOfHMetrics, glyph, advance: true);

	/// <summary>Returns the left side bearing of <paramref name="glyph"/> in font units.</summary>
	public int GetLeftSideBearing(int glyph) => this.GetLongMetric(this.hmtx, this.numberOfHMetrics, glyph, advance: false);

	/// <summary>
	/// Returns the vertical advance of <paramref name="glyph"/> (vmtx), or the ascent + descent when the font has
	/// no vertical metrics.
	/// </summary>
	public int GetAdvanceHeight(int glyph)
		=> this.numberOfVMetrics > 0 ? this.GetLongMetric(this.vmtx, this.numberOfVMetrics, glyph, advance: true) : this.Metrics.CellAscent + this.Metrics.CellDescent;

	/// <summary>Returns the top side bearing of <paramref name="glyph"/> (vmtx), or 0.</summary>
	public int GetTopSideBearing(int glyph)
		=> this.numberOfVMetrics > 0 ? this.GetLongMetric(this.vmtx, this.numberOfVMetrics, glyph, advance: false) : 0;

	/// <summary>
	/// Returns the layered color glyphs (<c>COLR</c> version 0) with the colors of a palette selection (CSS
	/// <c>font-palette</c>): <see cref="ColorLayers"/> for the default.
	/// </summary>
	/// <param name="palette">The palette selection, or null for the default.</param>
	/// <returns>The layered glyphs, or null.</returns>
	public ColorLayerTable? GetColorLayers(FontPaletteSelection? palette)
	{
		// This runs for every glyph drawn: the lookup of a palette is in its own method, so that the common case (no
		// palette) does not allocate the closure of the lambda below.
		if (palette is null || this.ColorLayers is null)
		{
			return this.ColorLayers;
		}

		return this.GetPaletteColorLayers(palette);
	}

	private ColorLayerTable? GetPaletteColorLayers(FontPaletteSelection palette)
	{
		if (palette.Resolve(this) is not { } colors)
		{
			return this.ColorLayers;
		}

		var tables = this.paletteLayers ??= new System.Collections.Concurrent.ConcurrentDictionary<FontPaletteSelection, ColorLayerTable?>();
		if (tables.TryGetValue(palette, out ColorLayerTable? cached))
		{
			return cached;
		}

		return tables.GetOrAdd(palette, _ => this.Directory.TryGet(Tags.Colr, out TableRecord c) ? ColorLayerTable.CreateWithPalette(this.file.Slice(c.Offset, c.Length), colors, this.GlyphCount) : null);
	}

	/// <summary>
	/// Returns the outline of <paramref name="glyph"/> in font units (y up), or <see cref="GlyphOutline.Empty"/> for
	/// empty, missing or malformed glyphs (GDI draws nothing for them).
	/// </summary>
	public GlyphOutline GetGlyphOutline(int glyph)
	{
		try
		{
			return this.LoadGlyphOutline(glyph);
		}
		catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
		{
			return GlyphOutline.Empty;
		}
	}

	/// <summary>Returns the outline of <paramref name="glyph"/> in font units (y up), throwing for malformed data.</summary>
	/// <exception cref="InvalidDataException">The glyph data is malformed.</exception>
	public GlyphOutline LoadGlyphOutline(int glyph)
	{
		if ((uint)glyph >= (uint)this.GlyphCount)
		{
			return GlyphOutline.Empty;
		}

		// One builder per thread: its lists keep their capacity between glyphs.
		GlyphOutlineBuilder builder = threadBuilder ??= new GlyphOutlineBuilder();
		builder.Clear();
		switch (this.OutlineFormat)
		{
			case OutlineFormat.TrueType:
				this.glyf!.Decompose(glyph, builder, this.gvar, this.Variation);
				break;
			case OutlineFormat.Cff:
			case OutlineFormat.Cff2:
				this.Cff.Decompose(glyph, builder);
				break;
			default:
				return GlyphOutline.Empty;
		}

		return builder.ToOutline();
	}

	/// <summary>
	/// Emits the outline of <paramref name="glyph"/> into <paramref name="sink"/> through
	/// <paramref name="transform"/> (font units, y up, to the caller's space). Returns false for empty glyphs.
	/// </summary>
	public bool DecomposeGlyph(int glyph, IPathSink sink, Matrix3x2 transform)
	{
		GlyphOutline outline = this.GetGlyphOutline(glyph);
		if (outline.IsEmpty)
		{
			return false;
		}

		outline.Replay(sink, transform);
		return true;
	}

	/// <summary>
	/// Returns the transform from font units (y up) to a y-down space where the em is <paramref name="emSize"/> units
	/// and the glyph origin (on the baseline) is at <paramref name="origin"/>.
	/// </summary>
	public Matrix3x2 GetScaleTransform(float emSize, PointF origin)
	{
		float scale = emSize / this.UnitsPerEm;
		return new Matrix3x2(scale, 0, 0, -scale, origin.X, origin.Y);
	}

	/// <summary>
	/// Returns the bounding box of <paramref name="glyph"/> in font units: the stored <c>glyf</c> header box for
	/// TrueType, the exact outline box for CFF; empty for empty glyphs.
	/// </summary>
	public RectangleF GetGlyphBounds(int glyph)
	{
		try
		{
			// The stored bounds are those of the default instance: an instance takes the bounds of its outline.
			if (this.Variation is null && this.glyf is not null && this.glyf.TryGetStoredBounds(glyph, out short x0, out short y0, out short x1, out short y1))
			{
				return RectangleF.FromLTRB(x0, y0, x1, y1);
			}
		}
		catch (InvalidDataException)
		{
			return RectangleF.Empty;
		}

		if (this.OutlineFormat == OutlineFormat.TrueType && this.Variation is null)
		{
			return RectangleF.Empty;
		}

		// The box of an outline that is not stored (CFF, a variable instance) takes the whole outline to find: text
		// measuring asks for the same glyphs again and again, so the last answers are kept (a slot per glyph index
		// modulo the table size; an entry is immutable and replaced as a whole, faces being shared by threads).
		GlyphBoundsEntry?[] cache = this.outlineBounds ?? Interlocked.CompareExchange(ref this.outlineBounds, new GlyphBoundsEntry?[OutlineBoundsSlots], null) ?? this.outlineBounds!;
		int slot = glyph & (OutlineBoundsSlots - 1);
		GlyphBoundsEntry? entry = Volatile.Read(ref cache[slot]);
		if (entry == null || entry.Glyph != glyph)
		{
			entry = new GlyphBoundsEntry(glyph, this.GetGlyphOutline(glyph).Bounds);
			Volatile.Write(ref cache[slot], entry);
		}

		return entry.Bounds;
	}

	private const int OutlineBoundsSlots = 1024;

	private GlyphBoundsEntry?[]? outlineBounds;

	private sealed class GlyphBoundsEntry(int glyph, RectangleF bounds)
	{
		public int Glyph { get; } = glyph;

		public RectangleF Bounds { get; } = bounds;
	}

	/// <summary>Returns the glyph name (post table, or CFF charset), or <see langword="null"/>.</summary>
	public string? GetGlyphName(int glyph)
	{
		string? name = this.Post?.GetGlyphName(glyph);
		if (name is null && this.OutlineFormat == OutlineFormat.Cff)
		{
			try
			{
				name = this.Cff.GetGlyphName(glyph);
			}
			catch (InvalidDataException)
			{
				name = null;
			}
		}

		return name;
	}

	/// <summary>
	/// Returns the horizontal kerning of a glyph pair in font units: the GPOS <c>kern</c> feature when the font has
	/// one (first glyph x-advance plus second glyph x-placement), else the <c>kern</c> table.
	/// </summary>
	// GDI+ parity: GDI+ DrawString/MeasureString do not apply pair kerning; the layout stream decides whether to use this.
	public int GetKerning(int left, int right)
	{
		try
		{
			GposTable? g = this.Gpos;
			if (g is not null && g.HasKerning)
			{
				PairAdjustment a = g.GetPairAdjustment(left, right);
				return a.First.XAdvance + a.Second.XPlacement;
			}

			return this.Kern?.GetKerning(left, right) ?? 0;
		}
		catch (InvalidDataException)
		{
			return 0;
		}
	}

	private int GetLongMetric(TableRecord table, int longCount, int glyph, bool advance)
	{
		if (longCount <= 0 || (uint)glyph >= (uint)Math.Max(this.GlyphCount, 1))
		{
			return 0;
		}

		ReadOnlySpan<byte> d = this.file.Span;
		if (glyph < longCount)
		{
			int at = table.Offset + (4 * glyph);
			return advance ? BigEndian.U16(d, at) : BigEndian.I16(d, at + 2);
		}

		if (advance)
		{
			return BigEndian.U16(d, table.Offset + (4 * (longCount - 1)));
		}

		long bearing = table.Offset + (4L * longCount) + (2L * (glyph - longCount));
		return bearing + 2 <= table.Offset + (long)table.Length ? BigEndian.I16(d, (int)bearing) : 0;
	}

	private ReadOnlySpan<byte> RequireTable(uint tag)
	{
		if (!this.Directory.TryGet(tag, out TableRecord r))
		{
			throw BigEndian.Invalid($"The font has no '{Tags.ToString(tag)}' table.");
		}

		return this.file.Slice(r.Offset, r.Length);
	}

	// Tables GDI needs only partially: a malformed one is ignored rather than rejecting the font.
	// GDI+ parity: unverified (whether GDI rejects fonts with a malformed OS/2, post or name table)
	private T? TryParse<T>(uint tag, SpanParser<T> parse)
		where T : class
		=> this.TryParseOptional(tag, parse);

	private T? TryParseOptional<T>(uint tag, SpanParser<T> parse)
		where T : class
	{
		if (!this.Directory.TryGet(tag, out TableRecord r))
		{
			return null;
		}

		try
		{
			return parse(this.file.Slice(r.Offset, r.Length));
		}
		catch (InvalidDataException)
		{
			return null;
		}
	}

	// As TryParseOptional, for the parsers that keep the bytes of the table.
	private T? TryParseBytes<T>(uint tag, Func<FontBytes, T> parse)
		where T : class
	{
		if (!this.Directory.TryGet(tag, out TableRecord r))
		{
			return null;
		}

		try
		{
			return parse(this.file.Bytes.Slice(r.Offset, r.Length));
		}
		catch (InvalidDataException)
		{
			return null;
		}
	}
}
