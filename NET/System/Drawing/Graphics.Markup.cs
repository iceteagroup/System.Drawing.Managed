// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Markup;
using System.Drawing.Text;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public sealed partial class Graphics
{
	/// <summary>
	/// Draws a Markdown text in a rectangle. This is an extension of System.Drawing.Managed.
	/// </summary>
	/// <param name="text">The text (see <see cref="MarkupDocument.FromMarkdown"/>).</param>
	/// <param name="font">The font of the text.</param>
	/// <param name="bounds">
	/// The rectangle. The lines wrap in its width, and what goes below it or past its right edge is cut; with a height of 0
	/// nothing is.
	/// </param>
	/// <param name="style">The look, or <see langword="null"/> for the default one.</param>
	/// <remarks>
	/// The text is parsed and laid out by each call. To draw the same text again, for selection and links, or for a text
	/// that grows, keep a <see cref="MarkupDocument"/>.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
	public void DrawMarkdown(string? text, Font font, RectangleF bounds, MarkupStyle? style = null)
	{
		Arguments.ThrowIfNull(font);
		if (!string.IsNullOrEmpty(text))
		{
			this.DrawMarkup(MarkupDocument.FromMarkdown(text!, font, style), font, bounds);
		}
	}

	/// <summary>
	/// Draws an HTML text in a rectangle. This is an extension of System.Drawing.Managed.
	/// </summary>
	/// <param name="html">The text (see <see cref="MarkupDocument.FromHtml"/>).</param>
	/// <param name="font">The font of the text without a font of its own.</param>
	/// <param name="bounds">
	/// The rectangle. The lines wrap in its width, and what goes below it or past its right edge is cut; with a height of 0
	/// nothing is.
	/// </param>
	/// <param name="style">The look, or <see langword="null"/> for the default one.</param>
	/// <remarks>
	/// The text is parsed and laid out by each call. To draw the same text again, or for selection and links, keep a
	/// <see cref="MarkupDocument"/>.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
	public void DrawHtml(string? html, Font font, RectangleF bounds, MarkupStyle? style = null)
	{
		Arguments.ThrowIfNull(font);
		if (!string.IsNullOrEmpty(html))
		{
			this.DrawMarkup(MarkupDocument.FromHtml(html!, font, style), font, bounds);
		}
	}

	/// <summary>
	/// Measures a Markdown text as <see cref="DrawMarkdown"/> draws it. This is an extension of System.Drawing.Managed.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="font">The font of the text.</param>
	/// <param name="width">The width the lines wrap in.</param>
	/// <param name="style">The look, or <see langword="null"/> for the default one.</param>
	/// <returns>
	/// The size: the width given, or more when something cannot be made narrower, and the height the text needs.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is negative or not a number.</exception>
	public SizeF MeasureMarkdown(string? text, Font font, float width, MarkupStyle? style = null)
	{
		Arguments.ThrowIfNull(font);
		return string.IsNullOrEmpty(text) ? SizeF.Empty : this.LayoutMarkup(MarkupDocument.FromMarkdown(text!, font, style), font, width);
	}

	/// <summary>
	/// Measures an HTML text as <see cref="DrawHtml"/> draws it. This is an extension of System.Drawing.Managed.
	/// </summary>
	/// <param name="html">The text.</param>
	/// <param name="font">The font of the text without a font of its own.</param>
	/// <param name="width">The width the lines wrap in.</param>
	/// <param name="style">The look, or <see langword="null"/> for the default one.</param>
	/// <returns>
	/// The size: the width given, or more when something cannot be made narrower, and the height the text needs.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is negative or not a number.</exception>
	public SizeF MeasureHtml(string? html, Font font, float width, MarkupStyle? style = null)
	{
		Arguments.ThrowIfNull(font);
		return string.IsNullOrEmpty(html) ? SizeF.Empty : this.LayoutMarkup(MarkupDocument.FromHtml(html!, font, style), font, width);
	}

	private SizeF LayoutMarkup(MarkupDocument document, Font font, float width)
	{
		// The text is as large as DrawString draws it in this font, whatever the units and the resolution are.
		document.Scale = TextLayoutBridge.GetUnitsPerCssPixel(font, this.GetEmSize(font));
		return document.Layout(width);
	}

	private void DrawMarkup(MarkupDocument document, Font font, RectangleF bounds)
	{
		if (!(bounds.Width > 0F))
		{
			return;
		}

		this.LayoutMarkup(document, font, bounds.Width);
		if (bounds.Height <= 0F)
		{
			document.Draw(this, bounds.Location);
			return;
		}

		GraphicsState state = this.Save();
		try
		{
			this.IntersectClip(bounds);
			document.Draw(this, bounds.Location);
		}
		finally
		{
			this.Restore(state);
		}
	}
}
