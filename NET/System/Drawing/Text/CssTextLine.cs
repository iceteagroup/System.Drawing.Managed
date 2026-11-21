// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Text;

/// <summary>A line of text laid out by <see cref="CssTextMeasurer"/>, in CSS pixels.</summary>
/// <param name="Start">The index in the text of the first character of the line.</param>
/// <param name="Length">The number of characters of the text up to the next line (including white space and line feeds).</param>
/// <param name="Width">The advance width of the line, without the white space that hangs or is removed at its end.</param>
/// <param name="Top">The top of the line box.</param>
/// <param name="Height">The height of the line box.</param>
/// <param name="Baseline">The baseline of the line, from the top of the text.</param>
public readonly record struct CssTextLine(int Start, int Length, float Width, float Top, float Height, float Baseline);
