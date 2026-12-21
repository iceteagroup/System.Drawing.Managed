// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Css;

namespace System.Drawing.Markup;

/// <summary>The default style sheets.</summary>
/// <remarks>
/// The colors named <c>-sdm-...</c> are those of <see cref="MarkupStyle"/>, and the family <c>-sdm-code</c> its
/// monospace family.
/// </remarks>
internal static class StyleSheets
{
	/// <summary>The default look of HTML elements, as in browsers (HTML standard, "Rendering"), without the margin of the body.</summary>
	private const string HtmlText = """
		address, article, aside, blockquote, body, caption, center, dd, details, div, dl, dt, fieldset, figcaption, figure, footer, form,
		h1, h2, h3, h4, h5, h6, header, hr, legend, main, menu, nav, ol, p, pre, section, summary, ul { display: block }
		li { display: list-item }
		table { display: table; border-collapse: separate; border-spacing: 2px; box-sizing: border-box }
		thead, tbody, tfoot { display: table-row-group }
		tr { display: table-row }
		td, th { display: table-cell; padding: 1px; vertical-align: middle }
		th { font-weight: bold; text-align: center }
		caption { text-align: center }
		audio, canvas, col, colgroup, datalist, embed, head, input, link, map, meta, noembed, noframes, noscript, param, script, select,
		source, style, svg, template, title, track, video { display: none }
		p, ul, ol, menu, dl, blockquote, figure, pre { margin: 1em 0 }
		blockquote, figure { margin-left: 40px; margin-right: 40px }
		dd { margin-inline-start: 40px }
		ul, ol, menu { padding-inline-start: 40px }
		ul, menu { list-style-type: disc }
		ol { list-style-type: decimal }
		li ul, li menu { list-style-type: circle }
		li li ul, li li menu { list-style-type: square }
		li ul, li ol, li menu { margin-top: 0; margin-bottom: 0 }
		h1 { font-size: 2em; margin: .67em 0 }
		h2 { font-size: 1.5em; margin: .83em 0 }
		h3 { font-size: 1.17em; margin: 1em 0 }
		h4 { margin: 1.33em 0 }
		h5 { font-size: .83em; margin: 1.67em 0 }
		h6 { font-size: .67em; margin: 2.33em 0 }
		h1, h2, h3, h4, h5, h6, b, strong { font-weight: bold }
		i, em, cite, dfn, var, address { font-style: italic }
		a[href] { color: -sdm-link; text-decoration: underline }
		s, strike, del { text-decoration: line-through }
		u, ins { text-decoration: underline }
		code, kbd, samp, tt, pre { font-family: -sdm-code }
		pre { white-space: pre }
		small { font-size: smaller }
		big { font-size: larger }
		sub { vertical-align: sub; font-size: smaller }
		sup { vertical-align: super; font-size: smaller }
		mark { background-color: yellow; color: black }
		center { text-align: center }
		nobr { white-space: nowrap }
		hr { border: 1px solid gray; margin: .5em 0 }
		""";

	/// <summary>The default look of Markdown, over that of HTML.</summary>
	public const string MarkdownSource = """
		body { line-height: 1.5; overflow-wrap: break-word }
		p, ul, ol, pre, table, blockquote, object { margin: 0 0 .7em }
		h1, h2, h3, h4, h5, h6 { margin: 1em 0 .5em; line-height: 1.3 }
		h1 { font-size: 1.5em }
		h2 { font-size: 1.3em }
		h3 { font-size: 1.1em }
		h4, h5, h6 { font-size: 1em }
		body > :first-child { margin-top: 0 }
		body > :last-child, blockquote > :last-child { margin-bottom: 0 }
		ul, ol { padding-inline-start: 1.7em }
		li ul, li ol { margin: 0 }
		table { border-collapse: collapse }
		th, td { border: 1px solid -sdm-border; padding: .35em .7em }
		th { background-color: -sdm-code }
		code { font-size: .9em; background-color: -sdm-code; border-radius: 4px; padding: 1px 4px }
		pre { background-color: -sdm-code; border: 1px solid -sdm-border; border-radius: 8px; padding: .7em .85em; line-height: 1.45; white-space: pre-wrap }
		pre code { background-color: transparent; padding: 0 }
		blockquote { border-inline-start: 3px solid -sdm-border; padding: .15em 0; padding-inline-start: .85em; color: -sdm-muted }
		hr { border: 0; border-top: 1px solid -sdm-border; margin: 1em 0 }
		img { max-width: 100% }
		""";

	private static readonly Lazy<CssStyleSheet> LazyHtml = new(static () => CssParser.ParseStyleSheet(HtmlText));
	private static readonly Lazy<CssStyleSheet> LazyMarkdown = new(static () => CssParser.ParseStyleSheet(MarkdownSource));

	/// <summary>Gets the style sheet of HTML.</summary>
	public static CssStyleSheet Html => LazyHtml.Value;

	/// <summary>Gets the style sheet of Markdown.</summary>
	public static CssStyleSheet Markdown => LazyMarkdown.Value;
}
