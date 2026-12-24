// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Text;

namespace System.Drawing.Markup;

/// <summary>The font of a style, with its measurements.</summary>
internal sealed class MarkupFont
{
	private readonly Dictionary<string, float> widths = new(StringComparer.Ordinal);
	private float lastLineHeight = float.NaN;
	private float lastBaseline;

	/// <summary>
	/// Initializes a new instance of the <see cref="MarkupFont"/> class.
	/// </summary>
	/// <param name="key">What makes the font.</param>
	public MarkupFont(MarkupFontKey key)
	{
		this.Font = Font.Create(key.Family, key.Size, key.Style, GraphicsUnit.World, key.Weight, 0F, 0F);
		this.Options = new CssTextOptions
		{
			WhiteSpace = CssWhiteSpace.Pre,
			LetterSpacing = key.LetterSpacing,
			TextDecorationSkipInk = CssTextDecorationSkipInk.Auto,
		};
		CssTextLine line = CssTextMeasurer.Measure("x", this.Font, options: this.Options).Lines[0];
		this.Height = line.Height;
		this.Baseline = line.Baseline;
		GdiFontMetrics metrics = key.Weight != 0 ? this.Font.Face.Metrics : key.Family.GetMetrics(key.Style & (FontStyle.Bold | FontStyle.Italic));
		this.XHeight = metrics.XHeight > 0 ? key.Size * metrics.XHeight / metrics.EmHeight : key.Size / 2F;

		// The height is set, so that a character of another font does not move the baseline of the text drawn.
		this.Options.LineHeight = CssLineHeight.FromPixels(line.Height);
	}

	/// <summary>Gets the font.</summary>
	public Font Font { get; }

	/// <summary>Gets the options the text is measured and drawn with.</summary>
	public CssTextOptions Options { get; }

	/// <summary>Gets the height of a line with <c>line-height: normal</c>.</summary>
	public float Height { get; }

	/// <summary>Gets the distance from the top of that line to its baseline.</summary>
	public float Baseline { get; }

	/// <summary>Gets the height of a lowercase x.</summary>
	public float XHeight { get; }

	/// <summary>Returns the distance from the top of a line to its baseline, for any height of the line.</summary>
	/// <param name="lineHeight">The height of the line.</param>
	/// <returns>The distance, rounded as in browsers.</returns>
	public float GetBaseline(float lineHeight)
	{
		if (this.lastLineHeight != lineHeight)
		{
			this.lastLineHeight = lineHeight;
			this.lastBaseline = CssTextMeasurer.Measure("x", this.Font, options: new CssTextOptions { WhiteSpace = CssWhiteSpace.Pre, LineHeight = CssLineHeight.FromPixels(lineHeight) }).Lines[0].Baseline;
		}

		return this.lastBaseline;
	}

	/// <summary>
	/// Returns the height of a line with a text and <c>line-height: normal</c>: characters the font does not have make it
	/// higher when the font they come from is.
	/// </summary>
	/// <param name="text">The text, without line breaks.</param>
	/// <returns>The height, and the distance from the top to the baseline.</returns>
	public (float Height, float Baseline) MeasureLine(string text)
	{
		bool isCommon = true;
		foreach (char c in text)
		{
			// The letters of European languages, which practically every font has.
			isCommon &= c < '\u0250';
		}

		if (isCommon)
		{
			return (this.Height, this.Baseline);
		}

		CssTextLine line = CssTextMeasurer.Measure(text, this.Font, options: new CssTextOptions { WhiteSpace = CssWhiteSpace.Pre }).Lines[0];
		return (line.Height, line.Baseline);
	}

	/// <summary>Measures a text.</summary>
	/// <param name="text">The text, without line breaks.</param>
	/// <returns>Its width in CSS pixels.</returns>
	public float Measure(string text)
	{
		if (text.Length == 0)
		{
			return 0F;
		}

		if (!this.widths.TryGetValue(text, out float width))
		{
			if (this.widths.Count >= MarkupLimits.MaxCachedWidths)
			{
				this.widths.Clear();
			}

			width = CssTextMeasurer.Measure(text, this.Font, options: this.Options).Width;
			this.widths.Add(text, width);
		}

		return width;
	}
}

/// <summary>What makes a <see cref="MarkupFont"/>.</summary>
/// <param name="Family">The family.</param>
/// <param name="Size">The size in CSS pixels.</param>
/// <param name="Style">The style, with the decorations.</param>
/// <param name="LetterSpacing">The space added after each character, in CSS pixels.</param>
/// <param name="Weight">The weight, or 0 for that of the style.</param>
internal readonly record struct MarkupFontKey(FontFamily Family, float Size, FontStyle Style, float LetterSpacing, int Weight);
