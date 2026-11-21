// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Styling;

/// <summary>
/// The computed values of the styling properties for one element.
/// </summary>
/// <remarks>
/// <para>
/// Computed per the CSS rules: inheritance uses the parent's <b>computed</b> value; <c>currentColor</c>
/// is resolved; font-size is absolute px; em/ex/rem in other lengths are converted to px using this
/// element's font size. Percentages are kept as <see cref="SvgLengthUnit.Percent"/>, because they depend
/// on the viewport, which the renderer knows.
/// </para>
/// <para>
/// Instances are immutable and shared: elements with identical styles may reference the same instance.
/// The resolver creates new instances with <c>with</c> expressions.
/// </para>
/// </remarks>
internal sealed record ComputedStyle
{
	/// <summary>The initial values of all properties (the style of an element with no styling and no parent).</summary>
	public static readonly ComputedStyle Initial = new();

	// ---- Inherited ----------------------------------------------------------------------------

	/// <summary>color: the value of currentColor.</summary>
	public Color Color { get; init; } = Color.Black;

	public SvgPaint Fill { get; init; } = SvgPaint.Black;

	/// <summary>fill-opacity, clamped to 0..1.</summary>
	public float FillOpacity { get; init; } = 1f;

	public SvgFillRule FillRule { get; init; } = SvgFillRule.NonZero;

	public SvgPaint Stroke { get; init; } = SvgPaint.None;

	/// <summary>stroke-opacity, clamped to 0..1.</summary>
	public float StrokeOpacity { get; init; } = 1f;

	/// <summary>stroke-width (px, or % of the normalized viewport diagonal).</summary>
	public SvgLength StrokeWidth { get; init; } = new(1f);

	public SvgLineCap StrokeLineCap { get; init; } = SvgLineCap.Butt;

	public SvgLineJoin StrokeLineJoin { get; init; } = SvgLineJoin.Miter;

	/// <summary>stroke-miterlimit (≥ 1).</summary>
	public float StrokeMiterLimit { get; init; } = 4f;

	/// <summary>stroke-dasharray, or null for none. Odd-length lists are NOT repeated here; the renderer does that.</summary>
	public IReadOnlyList<SvgLength>? StrokeDashArray { get; init; }

	public SvgLength StrokeDashOffset { get; init; } = SvgLength.Zero;

	public SvgFillRule ClipRule { get; init; } = SvgFillRule.NonZero;

	public SvgVisibility Visibility { get; init; } = SvgVisibility.Visible;

	/// <summary>font-family, as a list of family names in priority order (generic names lower-cased: "serif", "sans-serif", "monospace", "cursive", "fantasy").</summary>
	public IReadOnlyList<string> FontFamily { get; init; } = Array.Empty<string>();

	/// <summary>font-size in px (absolute).</summary>
	public float FontSize { get; init; } = 16f;

	public SvgFontStyle FontStyle { get; init; } = SvgFontStyle.Normal;

	/// <summary>font-weight as a number 1..1000 (normal = 400, bold = 700; bolder/lighter resolved).</summary>
	public int FontWeight { get; init; } = 400;

	/// <summary>font-variant: true for small-caps.</summary>
	public bool FontSmallCaps { get; init; }

	/// <summary>font-stretch as a percentage (normal = 100).</summary>
	public float FontStretch { get; init; } = 100f;

	public SvgTextAnchor TextAnchor { get; init; } = SvgTextAnchor.Start;

	/// <summary>letter-spacing in px (normal = 0).</summary>
	public float LetterSpacing { get; init; }

	/// <summary>word-spacing in px (normal = 0).</summary>
	public float WordSpacing { get; init; }

	public SvgDirection Direction { get; init; } = SvgDirection.Ltr;

	public SvgWritingMode WritingMode { get; init; } = SvgWritingMode.HorizontalTb;

	/// <summary>kerning: false when set to 0 (disables font kerning).</summary>
	public bool Kerning { get; init; } = true;

	public SvgUrlReference? MarkerStart { get; init; }

	public SvgUrlReference? MarkerMid { get; init; }

	public SvgUrlReference? MarkerEnd { get; init; }

	public SvgPaintOrder PaintOrder { get; init; } = SvgPaintOrder.FillStrokeMarkers;

	public SvgColorInterpolation ColorInterpolation { get; init; } = SvgColorInterpolation.SRgb;

	public SvgColorInterpolation ColorInterpolationFilters { get; init; } = SvgColorInterpolation.LinearRgb;

	/// <summary>shape-rendering: false for crispEdges / optimizeSpeed (no antialiasing).</summary>
	public bool ShapeAntialias { get; init; } = true;

	/// <summary>image-rendering: false for optimizeSpeed / pixelated (nearest neighbour).</summary>
	public bool ImageSmoothing { get; init; } = true;

	/// <summary>white-space / xml:space="preserve" handling for text content.</summary>
	public bool PreserveWhiteSpace { get; init; }

	// ---- Not inherited --------------------------------------------------------------------------

	public SvgDisplay Display { get; init; } = SvgDisplay.Inline;

	/// <summary>opacity (group opacity), clamped to 0..1.</summary>
	public float Opacity { get; init; } = 1f;

	public SvgUrlReference? ClipPath { get; init; }

	public SvgUrlReference? Mask { get; init; }

	/// <summary>filter: url(#id). CSS filter functions are not supported (null).</summary>
	public SvgUrlReference? Filter { get; init; }

	public SvgOverflow Overflow { get; init; } = SvgOverflow.Visible;

	/// <summary>
	/// clip: rect(top, right, bottom, left) for viewport elements; null for auto. Values in px, NaN = auto.
	/// Stored as written: X = top, Y = right, Width = bottom, Height = left (CSS offsets from the top-left corner
	/// of the viewport; an "auto" edge is the viewport's own edge).
	/// </summary>
	public RectangleF? ClipRect { get; init; }

	public Color StopColor { get; init; } = Color.Black;

	public float StopOpacity { get; init; } = 1f;

	public Color FloodColor { get; init; } = Color.Black;

	public float FloodOpacity { get; init; } = 1f;

	public Color LightingColor { get; init; } = Color.White;

	/// <summary>Gets a value indicating whether stop-color is <c>currentColor</c> (<see cref="StopColor"/> holds the resolved color).</summary>
	public bool StopColorIsCurrentColor { get; init; }

	/// <summary>Gets a value indicating whether flood-color is <c>currentColor</c> (<see cref="FloodColor"/> holds the resolved color).</summary>
	public bool FloodColorIsCurrentColor { get; init; }

	/// <summary>Gets a value indicating whether lighting-color is <c>currentColor</c> (<see cref="LightingColor"/> holds the resolved color).</summary>
	public bool LightingColorIsCurrentColor { get; init; }

	/// <summary>text-decoration, including decorations propagated from ancestors (with the ancestor's fill/stroke, see the text layout).</summary>
	public SvgTextDecoration TextDecoration { get; init; }

	public SvgBaseline DominantBaseline { get; init; } = SvgBaseline.Auto;

	public SvgBaseline AlignmentBaseline { get; init; } = SvgBaseline.Auto;

	/// <summary>baseline-shift: "baseline" = 0, "sub"/"super" are converted to em-based lengths; % refers to line height (font size).</summary>
	public SvgLength BaselineShift { get; init; } = SvgLength.Zero;

	public SvgVectorEffect VectorEffect { get; init; } = SvgVectorEffect.None;

	/// <summary>transform-origin (SVG 2), as x and y lengths (px or %, of the reference box).</summary>
	public (SvgLength X, SvgLength Y) TransformOrigin { get; init; } = (SvgLength.Zero, SvgLength.Zero);
}
