// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Geometry;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Text;

/// <summary>
/// Lays out a &lt;text&gt; element (with its tspan / textPath / tref descendants) into glyph outlines.
/// Implemented in workstream F.
/// </summary>
internal static class SvgTextLayout
{
	/// <summary>
	/// Lays out the text element. The result is in the text element's user space, in document order;
	/// the renderer fills and strokes each run with the run's style (so paint, opacity and stroke work
	/// per tspan), and uses the union of the runs as the text's object bounding box.
	/// </summary>
	/// <remarks>See <see cref="SvgTextLayoutEngine"/> for the algorithm and its trade-offs.</remarks>
	public static IReadOnlyList<SvgTextRun> Layout(SvgElement text, SvgTextLayoutContext context)
	{
		using var engine = new SvgTextLayoutEngine(text, context);
		return engine.Run();
	}
}

/// <summary>Inputs for <see cref="SvgTextLayout.Layout"/>.</summary>
/// <param name="Lengths">The length context of the text element (viewport, font size, dpi).</param>
/// <param name="ResolvePath">Returns the geometry of the element referenced by a textPath href ("#id"), in the text's user space, or null.</param>
/// <param name="DefaultFontFamily">Used when no requested family is available.</param>
/// <param name="Warn">Adds a warning.</param>
/// <param name="ResolveElement">Resolves a tref href (local "#id" or an external document's element), or null to resolve local references only.</param>
internal sealed record SvgTextLayoutContext(
	SvgLengthContext Lengths,
	Func<string, SvgPath?> ResolvePath,
	string DefaultFontFamily,
	Action<SvgWarningKind, string, SvgElement?> Warn,
	Func<string, SvgElement?>? ResolveElement = null);

/// <summary>
/// A run of glyphs that share one style (one text, tspan or textPath element's characters),
/// as outlines in user space, plus its decorations.
/// </summary>
/// <remarks>
/// Paint order (CSS Text Decoration 3 §2.5): <paramref name="Decorations"/> (underline / overline) under the glyphs,
/// then the glyphs, then <paramref name="LineThrough"/> over them.
/// </remarks>
/// <param name="Source">The element whose style paints this run (text, tspan, textPath, tref).</param>
/// <param name="Style">The computed style used to paint the run.</param>
/// <param name="Glyphs">The glyph outlines, filled with nonzero (glyph outlines use their own winding).</param>
/// <param name="Decorations">Underline / overline rectangles, painted before the glyphs with the style of the element that declared the decoration (<paramref name="DecorationStyle"/>).</param>
/// <param name="DecorationStyle">The style for <paramref name="Decorations"/> (the declaring element's style per SVG 1.1 §10.12).</param>
/// <param name="LineThrough">Line-through rectangles, painted after the glyphs with <paramref name="LineThroughStyle"/>.</param>
/// <param name="LineThroughStyle">The style for <paramref name="LineThrough"/> (the declaring element's style).</param>
internal sealed record SvgTextRun(
	SvgElement Source,
	ComputedStyle Style,
	SvgPath Glyphs,
	SvgPath? Decorations,
	ComputedStyle? DecorationStyle,
	SvgPath? LineThrough = null,
	ComputedStyle? LineThroughStyle = null);
