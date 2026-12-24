// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Layout;

/// <summary>A font for one layout: a face, an em size in layout units, decorations and the fallback faces.</summary>
internal readonly struct LayoutFont
{
	/// <summary>Initializes a new instance of the <see cref="LayoutFont"/> struct.</summary>
	/// <param name="face">The face of the font.</param>
	/// <param name="emSize">The em size in layout (world) units.</param>
	/// <param name="underline">Whether the text is underlined.</param>
	/// <param name="strikeout">Whether the text is struck out.</param>
	/// <param name="fallback">The fallback faces, or <see langword="null"/> for none.</param>
	/// <param name="letterSpacing">The space added after each character, in layout units.</param>
	/// <param name="lineHeight">The line height as a multiple of the em size, or 0 for that of the face.</param>
	public LayoutFont(LayoutFace face, float emSize, bool underline, bool strikeout, IFallbackFontSource? fallback, float letterSpacing = 0F, float lineHeight = 0F)
	{
		Arguments.ThrowIfNull(face);
		this.Face = face;
		this.EmSize = emSize;
		this.Underline = underline;
		this.Strikeout = strikeout;
		this.Fallback = fallback;
		this.LetterSpacing = letterSpacing;
		this.LineHeight = lineHeight;
	}

	/// <summary>Gets the face of the font.</summary>
	public LayoutFace Face { get; }

	/// <summary>Gets the em size in layout units.</summary>
	public float EmSize { get; }

	/// <summary>Gets a value indicating whether the text is underlined.</summary>
	public bool Underline { get; }

	/// <summary>Gets a value indicating whether the text is struck out.</summary>
	public bool Strikeout { get; }

	/// <summary>Gets the fallback faces, or <see langword="null"/>.</summary>
	public IFallbackFontSource? Fallback { get; }

	/// <summary>Gets the space added after each character, in layout units (a letter spacing of the CSS settings wins).</summary>
	public float LetterSpacing { get; }

	/// <summary>
	/// Gets the line height as a multiple of the em size, or 0 for that of the face (a line height of the CSS settings
	/// wins).
	/// </summary>
	public float LineHeight { get; }
}
