// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Styling;

/// <summary>Length units.</summary>
internal enum SvgLengthUnit : byte
{
	/// <summary>A unitless number (user units).</summary>
	Number,
	Px,
	Percent,
	Em,
	Ex,
	In,
	Cm,
	Mm,
	Pt,
	Pc,
	/// <summary>CSS rem (relative to the root element font size).</summary>
	Rem,
	/// <summary>CSS viewport units (relative to the outermost viewport).</summary>
	Vw,
	Vh,
	Vmin,
	Vmax,
}

/// <summary>Which viewport dimension a percentage refers to.</summary>
internal enum SvgLengthAxis : byte
{
	/// <summary>Relative to the viewport width (x, width, cx, rx, ...).</summary>
	Horizontal,
	/// <summary>Relative to the viewport height (y, height, cy, ry, ...).</summary>
	Vertical,
	/// <summary>Relative to sqrt((w² + h²) / 2) (r, stroke-width, stroke-dasharray, ...).</summary>
	Other,
}

/// <summary>
/// A length or number with a unit, as written. Converting to user units needs a <see cref="SvgLengthContext"/>.
/// </summary>
/// <param name="Value">The numeric value.</param>
/// <param name="Unit">The unit.</param>
internal readonly record struct SvgLength(float Value, SvgLengthUnit Unit = SvgLengthUnit.Number)
{
	public static readonly SvgLength Zero = new(0f);

	/// <summary>Gets a value indicating whether the value is a percentage.</summary>
	public bool IsPercent => this.Unit == SvgLengthUnit.Percent;

	/// <summary>
	/// Parses a length: number with optional unit ("10", "1.5em", "-3e2px", "50%"). Whitespace around is allowed.
	/// Implemented in workstream B.
	/// </summary>
	public static bool TryParse(string? text, out SvgLength length) => SvgValueParser.TryParseLength(text, out length);

	/// <summary>Converts to user units. Implemented in workstream B.</summary>
	public float ToUserUnits(in SvgLengthContext context, SvgLengthAxis axis) => context.Resolve(this, axis);

	/// <inheritdoc/>
	public override string ToString() => this.Unit switch
	{
		SvgLengthUnit.Number => this.Value.ToString(global::System.Globalization.CultureInfo.InvariantCulture),
		SvgLengthUnit.Percent => this.Value.ToString(global::System.Globalization.CultureInfo.InvariantCulture) + "%",
		_ => this.Value.ToString(global::System.Globalization.CultureInfo.InvariantCulture) + this.Unit.ToString().ToLowerInvariant(),
	};
}

/// <summary>
/// Everything needed to convert an <see cref="SvgLength"/> to user units.
/// </summary>
/// <param name="ViewportWidth">The width of the nearest viewport, in user units.</param>
/// <param name="ViewportHeight">The height of the nearest viewport, in user units.</param>
/// <param name="FontSize">The computed font-size of the element, in px.</param>
/// <param name="RootFontSize">The computed font-size of the root element, in px (for rem).</param>
/// <param name="Dpi">Pixels per inch for absolute units (96 in CSS).</param>
internal readonly record struct SvgLengthContext(float ViewportWidth, float ViewportHeight, float FontSize, float RootFontSize, float Dpi = 96f)
{
	/// <summary>
	/// Converts <paramref name="length"/> to user units. Percentages use the viewport per <paramref name="axis"/>;
	/// em = font size; ex = 0.5 em; absolute units use <see cref="Dpi"/>.
	/// </summary>
	public float Resolve(SvgLength length, SvgLengthAxis axis) => SvgValueParser.ResolveLength(length, this, axis);
}

/// <summary>Kinds of <see cref="SvgPaint"/>.</summary>
internal enum SvgPaintKind : byte
{
	None,
	Color,
	/// <summary>url(#id), with an optional fallback in <see cref="SvgPaint.Fallback"/>.</summary>
	Url,
	ContextFill,
	ContextStroke,
}

/// <summary>
/// A computed paint value (fill / stroke). <c>currentColor</c> is already resolved to <see cref="Color"/>.
/// </summary>
internal sealed record SvgPaint(SvgPaintKind Kind, Color Color = default, string? Url = null, SvgPaint? Fallback = null)
{
	public static readonly SvgPaint None = new(SvgPaintKind.None);
	public static readonly SvgPaint Black = new(SvgPaintKind.Color, Color.Black);

	/// <summary>
	/// Gets a value indicating whether the paint was specified as <c>currentColor</c>. <see cref="Color"/> then holds the
	/// element's computed <c>color</c>. Per CSS Color 4 the keyword itself inherits, so a descendant with a different
	/// <c>color</c> re-resolves it against its own color.
	/// </summary>
	public bool IsCurrentColor { get; init; }

	/// <summary>
	/// Gets the element whose style specified a <see cref="SvgPaintKind.Url"/> paint. The URL is relative to that
	/// element's document: an inherited value used inside another document (a &lt;use&gt; of an external element)
	/// still resolves against the document that wrote it (W3C struct-use-05).
	/// </summary>
	public Dom.SvgElement? Origin { get; init; }

	/// <summary>Creates a <c>currentColor</c> paint resolved to <paramref name="color"/>.</summary>
	public static SvgPaint CurrentColor(Color color) => new(SvgPaintKind.Color, color) { IsCurrentColor = true };
}

/// <summary>A url(...) reference to a resource element; Url is the reference text ("#id" or "file.svg#id").</summary>
internal sealed record SvgUrlReference(string Url);

internal enum SvgFillRule : byte { NonZero, EvenOdd }

internal enum SvgLineCap : byte { Butt, Round, Square }

internal enum SvgLineJoin : byte { Miter, MiterClip, Round, Bevel, Arcs }

internal enum SvgVisibility : byte { Visible, Hidden, Collapse }

internal enum SvgDisplay : byte { Inline, None, Other }

internal enum SvgOverflow : byte { Visible, Hidden, Scroll, Auto }

internal enum SvgFontStyle : byte { Normal, Italic, Oblique }

internal enum SvgTextAnchor : byte { Start, Middle, End }

internal enum SvgColorInterpolation : byte { Auto, SRgb, LinearRgb }

internal enum SvgDirection : byte { Ltr, Rtl }

internal enum SvgWritingMode : byte { HorizontalTb, VerticalRl, VerticalLr }

internal enum SvgVectorEffect : byte { None, NonScalingStroke }

[Flags]
internal enum SvgTextDecoration : byte { None = 0, Underline = 1, Overline = 2, LineThrough = 4 }

/// <summary>dominant-baseline / alignment-baseline keywords (both share these values).</summary>
internal enum SvgBaseline : byte
{
	Auto,
	Baseline,
	BeforeEdge,
	TextBeforeEdge,
	Middle,
	Central,
	AfterEdge,
	TextAfterEdge,
	Ideographic,
	Alphabetic,
	Hanging,
	Mathematical,
	UseScript,
	NoChange,
	ResetSize,
}

/// <summary>paint-order (SVG 2): the order of fill, stroke and markers.</summary>
internal enum SvgPaintOrder : byte
{
	/// <summary>fill, stroke, markers (the default "normal").</summary>
	FillStrokeMarkers,
	FillMarkersStroke,
	StrokeFillMarkers,
	StrokeMarkersFill,
	MarkersFillStroke,
	MarkersStrokeFill,
}
