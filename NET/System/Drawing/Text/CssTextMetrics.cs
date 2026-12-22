// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Text;

/// <summary>The result of <see cref="CssTextMeasurer.Measure"/>: the size of the text and its lines, in CSS pixels.</summary>
public sealed class CssTextMetrics
{
	internal CssTextMetrics(float width, float height, CssTextLine[] lines, int charactersFitted, int linesFilled)
	{
		this.Width = width;
		this.Height = height;
		this.Lines = lines;
		this.CharactersFitted = charactersFitted;
		this.LinesFilled = linesFilled;
	}

	/// <summary>
	/// Gets the width of the text: the widest line, rounded up to 1/64 px. Without a maximum width it is the width of an
	/// inline-block that holds the text (its max-content width); with one it is the width the lines need (at most
	/// the maximum width, unless a word that cannot be broken overflows it).
	/// </summary>
	public float Width { get; }

	/// <summary>Gets the height of the text: the sum of its line boxes.</summary>
	public float Height { get; }

	/// <summary>Gets the size of the text (<see cref="Width"/>, <see cref="Height"/>).</summary>
	public SizeF Size => new(this.Width, this.Height);

	/// <summary>Gets the lines of the text.</summary>
	public IReadOnlyList<CssTextLine> Lines { get; }

	/// <summary>
	/// Gets the number of characters that fit in the layout area, as <c>Graphics.MeasureString</c> returns it: all of them
	/// without a maximum height.
	/// </summary>
	public int CharactersFitted { get; }

	/// <summary>Gets the number of lines that fit in the layout area, as <c>Graphics.MeasureString</c> returns it.</summary>
	public int LinesFilled { get; }
}
