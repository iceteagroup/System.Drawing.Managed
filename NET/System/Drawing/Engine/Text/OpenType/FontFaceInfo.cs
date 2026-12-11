// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The names and style of one face, read without parsing the whole font (table directory, <c>name</c>,
/// <c>OS/2</c>, <c>head</c> and the <c>cmap</c> encoding records only). The face itself is loaded on demand.
/// </summary>
internal sealed class FontFaceInfo
{
	/// <summary>The coverage state when the cmap cannot be read alone: the face is loaded to answer.</summary>
	private static readonly object Unknown = new();

	private readonly FontFileHandle file;

	// The characters of the cmap read alone (MayHaveGlyph): null until first needed, then a CodePointSet (the table
	// is not kept: that of a CJK font is hundreds of kilobytes, and a character no font has asks every font of the
	// fallback chain), a CmapTable whose codes cannot be listed, or Unknown.
	private object? coverage;

	internal FontFaceInfo(FontFileHandle file, int faceIndex)
	{
		this.file = file;
		this.FaceIndex = faceIndex;
	}

	/// <summary>Gets the file path, or <see langword="null"/> for fonts added from memory.</summary>
	public string? Path => this.file.Path;

	/// <summary>Gets the file the face is in.</summary>
	internal FontFileHandle Handle => this.file;

	/// <summary>
	/// Gets the design coordinates of the named instance of a variable font this face is (one per fvar axis), or null
	/// for a static font or the default instance.
	/// </summary>
	public float[]? Coordinates { get; internal init; }

	/// <summary>Gets the face index in its file.</summary>
	public int FaceIndex { get; }

	/// <summary>Gets the legacy family name (name ID 1) in English (United States), or the first one available.</summary>
	public string FamilyName { get; internal init; } = string.Empty;

	/// <summary>Gets the legacy family names (name ID 1) in every language.</summary>
	public IReadOnlyList<string> FamilyNames { get; internal init; } = [];

	/// <summary>Gets the typographic family names (name ID 16) in every language.</summary>
	public IReadOnlyList<string> TypographicFamilyNames { get; internal init; } = [];

	/// <summary>Gets the WWS family names (name ID 21) in every language.</summary>
	public IReadOnlyList<string> WwsFamilyNames { get; internal init; } = [];

	/// <summary>Gets the full names (name ID 4) in every language.</summary>
	public IReadOnlyList<string> FullNames { get; internal init; } = [];

	/// <summary>Gets the legacy subfamily name (name ID 2) in English.</summary>
	public string SubfamilyName { get; internal init; } = string.Empty;

	/// <summary>Gets the typographic subfamily name (name ID 17, else 2) in English.</summary>
	public string TypographicSubfamilyName { get; internal init; } = string.Empty;

	/// <summary>Gets the PostScript name (name ID 6).</summary>
	public string? PostScriptName { get; internal init; }

	/// <summary>
	/// Gets the names of the face in every language (<see cref="NameTable.NamingOnly"/>: family, subfamily, full and
	/// PostScript names), for localized names (<see cref="NameTable.GetName"/>). The other strings of the name table
	/// (copyright, license, description...) are read from the loaded face (<see cref="OpenTypeFace.Names"/>).
	/// </summary>
	public NameTable? Names { get; internal init; }

	/// <summary>Gets the weight class.</summary>
	public int Weight { get; internal init; } = 400;

	/// <summary>Gets the width class (1-9).</summary>
	public int WidthClass { get; internal init; } = 5;

	/// <summary>Gets a value indicating whether the face is bold (see <see cref="OpenTypeFace.IsBold"/>).</summary>
	public bool IsBold { get; internal init; }

	/// <summary>Gets a value indicating whether the face is italic or oblique.</summary>
	public bool IsItalic { get; internal init; }

	/// <summary>Gets a value indicating whether the face has a Windows Symbol cmap (3,0) and no Unicode cmap.</summary>
	public bool IsSymbol { get; internal init; }

	/// <summary>Gets the outline format (<see cref="OutlineFormat.None"/> for bitmap-only fonts, which GDI+ does not list).</summary>
	public OutlineFormat OutlineFormat { get; internal init; }

	/// <summary>Gets a value indicating whether the face is a variable font.</summary>
	public bool IsVariable { get; internal init; }

	/// <summary>Gets the PANOSE family kind and serif style bytes (for generic family heuristics).</summary>
	public byte[] Panose { get; internal init; } = new byte[10];

	/// <summary>Gets a value indicating whether the face is monospaced (post.isFixedPitch or PANOSE proportion 9).</summary>
	public bool IsFixedPitch { get; internal init; }

	/// <summary>
	/// Gets the GDI metrics of the face read when it was indexed, or null when they come from the loaded face (named
	/// instances of variable fonts, whose metrics MVAR may vary; faces whose tables could not be read).
	/// </summary>
	internal GdiFontMetrics? Metrics { get; init; }

	/// <summary>Loads (once per file) and returns the face.</summary>
	/// <exception cref="InvalidDataException">The font is malformed.</exception>
	/// <exception cref="NotSupportedException">The font flavour is not supported.</exception>
	public OpenTypeFace LoadFace() => this.file.Load().GetFace(this.FaceIndex, this.Coordinates);

	/// <summary>
	/// Returns whether the face may have a glyph for <paramref name="codePoint"/>, without loading the font file: a
	/// file that is not in memory yet answers from its <c>cmap</c> table alone, read once and kept (a few kilobytes,
	/// where the file can be megabytes). <see langword="false"/> means the face certainly has no glyph (the loaded face
	/// maps through the same cmap); <see langword="true"/> means it maps the character, or that the cmap could not be
	/// read alone (WOFF/WOFF2, an unreadable file), in which case the caller loads the face to know.
	/// </summary>
	/// <param name="codePoint">The code point.</param>
	/// <returns>Whether loading the face can find a glyph.</returns>
	/// <remarks>
	/// Font fallback tests the faces of a chain one after another for each character the font of the text does not
	/// have: with this, a face is loaded only when it has the character (a character no font has loads none).
	/// </remarks>
	public bool MayHaveGlyph(int codePoint)
	{
		if (this.file.IsLoaded)
		{
			try
			{
				return this.LoadFace().GetGlyphIndex(codePoint) != 0;
			}
			catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or IOException or UnauthorizedAccessException or ArgumentException)
			{
				return false;
			}
		}

		object? state = Volatile.Read(ref this.coverage);
		if (state is null)
		{
			try
			{
				state = FontInfoReader.ReadCmap(this.file.Path!, this.FaceIndex) is { } table ? table.GetCoverage() ?? (object)table : Unknown;
			}
			catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or IOException or UnauthorizedAccessException or ArgumentException)
			{
				state = Unknown;
			}

			state = Interlocked.CompareExchange(ref this.coverage, state, null) ?? state;
		}

		return state switch
		{
			CodePointSet set => set.Contains(codePoint),
			CmapTable cmap => cmap.GetGlyph(codePoint) != 0,
			_ => true,
		};
	}

	/// <inheritdoc/>
	public override string ToString() => $"{this.FamilyName} {this.SubfamilyName} ({this.Path ?? "memory"}#{this.FaceIndex})";
}
