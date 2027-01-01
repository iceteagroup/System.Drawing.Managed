// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Markup;

/// <summary>
/// The look of a part of a code block, as a <see cref="MarkupStyle.CodeHighlighter"/> returns it. This is an extension of
/// System.Drawing.Managed.
/// </summary>
public readonly struct MarkupHighlight
{
	/// <summary>
	/// Initializes a new instance of the <see cref="MarkupHighlight"/> struct.
	/// </summary>
	/// <param name="start">Where the part starts in the code.</param>
	/// <param name="length">Its length.</param>
	/// <param name="foreColor">The color of the text, or <see cref="Color.Empty"/> for that of the code.</param>
	/// <param name="fontStyle">What is added to the font of the code: bold, italic, underlined or struck through.</param>
	/// <param name="backColor">The color behind the text, or <see cref="Color.Empty"/> for none.</param>
	public MarkupHighlight(int start, int length, Color foreColor, FontStyle fontStyle = FontStyle.Regular, Color backColor = default)
	{
		this.Start = start;
		this.Length = length;
		this.ForeColor = foreColor;
		this.FontStyle = fontStyle;
		this.BackColor = backColor;
	}

	/// <summary>Gets where the part starts in the code.</summary>
	public int Start { get; }

	/// <summary>Gets the length of the part.</summary>
	public int Length { get; }

	/// <summary>Gets the color of the text, or <see cref="Color.Empty"/> for that of the code.</summary>
	public Color ForeColor { get; }

	/// <summary>Gets what is added to the font of the code.</summary>
	public FontStyle FontStyle { get; }

	/// <summary>Gets the color behind the text, or <see cref="Color.Empty"/> for none.</summary>
	public Color BackColor { get; }
}
