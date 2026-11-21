// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Styling;

/// <summary>
/// A mutable copy of <see cref="ComputedStyle"/> used while computing one element, so that applying several
/// properties allocates a single record at the end.
/// </summary>
internal sealed class StyleBuilder
{
	public Color Color;
	public SvgPaint Fill = SvgPaint.Black;
	public float FillOpacity;
	public SvgFillRule FillRule;
	public SvgPaint Stroke = SvgPaint.None;
	public float StrokeOpacity;
	public SvgLength StrokeWidth;
	public SvgLineCap StrokeLineCap;
	public SvgLineJoin StrokeLineJoin;
	public float StrokeMiterLimit;
	public IReadOnlyList<SvgLength>? StrokeDashArray;
	public SvgLength StrokeDashOffset;
	public SvgFillRule ClipRule;
	public SvgVisibility Visibility;
	public IReadOnlyList<string> FontFamily = Array.Empty<string>();
	public float FontSize;
	public SvgFontStyle FontStyle;
	public int FontWeight;
	public bool FontSmallCaps;
	public float FontStretch;
	public SvgTextAnchor TextAnchor;
	public float LetterSpacing;
	public float WordSpacing;
	public SvgDirection Direction;
	public SvgWritingMode WritingMode;
	public bool Kerning;
	public SvgUrlReference? MarkerStart;
	public SvgUrlReference? MarkerMid;
	public SvgUrlReference? MarkerEnd;
	public SvgPaintOrder PaintOrder;
	public SvgColorInterpolation ColorInterpolation;
	public SvgColorInterpolation ColorInterpolationFilters;
	public bool ShapeAntialias;
	public bool ImageSmoothing;
	public bool PreserveWhiteSpace;

	public SvgDisplay Display;
	public float Opacity;
	public SvgUrlReference? ClipPath;
	public SvgUrlReference? Mask;
	public SvgUrlReference? Filter;
	public SvgOverflow Overflow;
	public RectangleF? ClipRect;
	public Color StopColor;
	public float StopOpacity;
	public Color FloodColor;
	public float FloodOpacity;
	public Color LightingColor;
	public bool StopColorIsCurrentColor;
	public bool FloodColorIsCurrentColor;
	public bool LightingColorIsCurrentColor;
	public SvgTextDecoration TextDecoration;
	public SvgBaseline DominantBaseline;
	public SvgBaseline AlignmentBaseline;
	public SvgLength BaselineShift;
	public SvgVectorEffect VectorEffect;
	public (SvgLength X, SvgLength Y) TransformOrigin;

	/// <summary>
	/// Starts an element: inherited properties come from <paramref name="parent"/>, the others from
	/// <paramref name="initial"/>. Text decorations propagate from the parent.
	/// </summary>
	public void Reset(ComputedStyle parent, ComputedStyle initial)
	{
		this.Color = parent.Color;
		this.Fill = parent.Fill;
		this.FillOpacity = parent.FillOpacity;
		this.FillRule = parent.FillRule;
		this.Stroke = parent.Stroke;
		this.StrokeOpacity = parent.StrokeOpacity;
		this.StrokeWidth = parent.StrokeWidth;
		this.StrokeLineCap = parent.StrokeLineCap;
		this.StrokeLineJoin = parent.StrokeLineJoin;
		this.StrokeMiterLimit = parent.StrokeMiterLimit;
		this.StrokeDashArray = parent.StrokeDashArray;
		this.StrokeDashOffset = parent.StrokeDashOffset;
		this.ClipRule = parent.ClipRule;
		this.Visibility = parent.Visibility;
		this.FontFamily = parent.FontFamily;
		this.FontSize = parent.FontSize;
		this.FontStyle = parent.FontStyle;
		this.FontWeight = parent.FontWeight;
		this.FontSmallCaps = parent.FontSmallCaps;
		this.FontStretch = parent.FontStretch;
		this.TextAnchor = parent.TextAnchor;
		this.LetterSpacing = parent.LetterSpacing;
		this.WordSpacing = parent.WordSpacing;
		this.Direction = parent.Direction;
		this.WritingMode = parent.WritingMode;
		this.Kerning = parent.Kerning;
		this.MarkerStart = parent.MarkerStart;
		this.MarkerMid = parent.MarkerMid;
		this.MarkerEnd = parent.MarkerEnd;
		this.PaintOrder = parent.PaintOrder;
		this.ColorInterpolation = parent.ColorInterpolation;
		this.ColorInterpolationFilters = parent.ColorInterpolationFilters;
		this.ShapeAntialias = parent.ShapeAntialias;
		this.ImageSmoothing = parent.ImageSmoothing;
		this.PreserveWhiteSpace = parent.PreserveWhiteSpace;

		this.Display = initial.Display;
		this.Opacity = initial.Opacity;
		this.ClipPath = initial.ClipPath;
		this.Mask = initial.Mask;
		this.Filter = initial.Filter;
		this.Overflow = initial.Overflow;
		this.ClipRect = initial.ClipRect;
		this.StopColor = initial.StopColor;
		this.StopOpacity = initial.StopOpacity;
		this.FloodColor = initial.FloodColor;
		this.FloodOpacity = initial.FloodOpacity;
		this.LightingColor = initial.LightingColor;
		this.StopColorIsCurrentColor = initial.StopColorIsCurrentColor;
		this.FloodColorIsCurrentColor = initial.FloodColorIsCurrentColor;
		this.LightingColorIsCurrentColor = initial.LightingColorIsCurrentColor;
		this.TextDecoration = parent.TextDecoration;
		this.DominantBaseline = initial.DominantBaseline;
		this.AlignmentBaseline = initial.AlignmentBaseline;
		this.BaselineShift = initial.BaselineShift;
		this.VectorEffect = initial.VectorEffect;
		this.TransformOrigin = initial.TransformOrigin;
	}

	/// <summary>
	/// Copies the value(s) of one property from <paramref name="source"/> (used for inherit / initial / unset).
	/// Returns false for properties that the computed style does not store.
	/// </summary>
	public bool CopyProperty(string name, ComputedStyle source)
	{
		switch (name)
		{
			case "color":
				this.Color = source.Color;
				break;
			case "fill":
				this.Fill = source.Fill;
				break;
			case "fill-opacity":
				this.FillOpacity = source.FillOpacity;
				break;
			case "fill-rule":
				this.FillRule = source.FillRule;
				break;
			case "stroke":
				this.Stroke = source.Stroke;
				break;
			case "stroke-opacity":
				this.StrokeOpacity = source.StrokeOpacity;
				break;
			case "stroke-width":
				this.StrokeWidth = source.StrokeWidth;
				break;
			case "stroke-linecap":
				this.StrokeLineCap = source.StrokeLineCap;
				break;
			case "stroke-linejoin":
				this.StrokeLineJoin = source.StrokeLineJoin;
				break;
			case "stroke-miterlimit":
				this.StrokeMiterLimit = source.StrokeMiterLimit;
				break;
			case "stroke-dasharray":
				this.StrokeDashArray = source.StrokeDashArray;
				break;
			case "stroke-dashoffset":
				this.StrokeDashOffset = source.StrokeDashOffset;
				break;
			case "clip-rule":
				this.ClipRule = source.ClipRule;
				break;
			case "visibility":
				this.Visibility = source.Visibility;
				break;
			case "font-family":
				this.FontFamily = source.FontFamily;
				break;
			case "font-size":
				this.FontSize = source.FontSize;
				break;
			case "font-style":
				this.FontStyle = source.FontStyle;
				break;
			case "font-weight":
				this.FontWeight = source.FontWeight;
				break;
			case "font-variant":
				this.FontSmallCaps = source.FontSmallCaps;
				break;
			case "font-stretch":
				this.FontStretch = source.FontStretch;
				break;
			case "text-anchor":
				this.TextAnchor = source.TextAnchor;
				break;
			case "letter-spacing":
				this.LetterSpacing = source.LetterSpacing;
				break;
			case "word-spacing":
				this.WordSpacing = source.WordSpacing;
				break;
			case "direction":
				this.Direction = source.Direction;
				break;
			case "writing-mode":
				this.WritingMode = source.WritingMode;
				break;
			case "kerning":
				this.Kerning = source.Kerning;
				break;
			case "marker-start":
				this.MarkerStart = source.MarkerStart;
				break;
			case "marker-mid":
				this.MarkerMid = source.MarkerMid;
				break;
			case "marker-end":
				this.MarkerEnd = source.MarkerEnd;
				break;
			case "paint-order":
				this.PaintOrder = source.PaintOrder;
				break;
			case "color-interpolation":
				this.ColorInterpolation = source.ColorInterpolation;
				break;
			case "color-interpolation-filters":
				this.ColorInterpolationFilters = source.ColorInterpolationFilters;
				break;
			case "shape-rendering":
				this.ShapeAntialias = source.ShapeAntialias;
				break;
			case "image-rendering":
				this.ImageSmoothing = source.ImageSmoothing;
				break;
			case "white-space":
				this.PreserveWhiteSpace = source.PreserveWhiteSpace;
				break;
			case "display":
				this.Display = source.Display;
				break;
			case "opacity":
				this.Opacity = source.Opacity;
				break;
			case "clip-path":
				this.ClipPath = source.ClipPath;
				break;
			case "mask":
				this.Mask = source.Mask;
				break;
			case "filter":
				this.Filter = source.Filter;
				break;
			case "overflow":
				this.Overflow = source.Overflow;
				break;
			case "clip":
				this.ClipRect = source.ClipRect;
				break;
			case "stop-color":
				this.StopColor = source.StopColor;
				this.StopColorIsCurrentColor = source.StopColorIsCurrentColor;
				break;
			case "stop-opacity":
				this.StopOpacity = source.StopOpacity;
				break;
			case "flood-color":
				this.FloodColor = source.FloodColor;
				this.FloodColorIsCurrentColor = source.FloodColorIsCurrentColor;
				break;
			case "flood-opacity":
				this.FloodOpacity = source.FloodOpacity;
				break;
			case "lighting-color":
				this.LightingColor = source.LightingColor;
				this.LightingColorIsCurrentColor = source.LightingColorIsCurrentColor;
				break;
			case "text-decoration":
				this.TextDecoration |= source.TextDecoration;
				break;
			case "dominant-baseline":
				this.DominantBaseline = source.DominantBaseline;
				break;
			case "alignment-baseline":
				this.AlignmentBaseline = source.AlignmentBaseline;
				break;
			case "baseline-shift":
				this.BaselineShift = source.BaselineShift;
				break;
			case "vector-effect":
				this.VectorEffect = source.VectorEffect;
				break;
			case "transform-origin":
				this.TransformOrigin = source.TransformOrigin;
				break;
			default:
				return false;
		}

		return true;
	}

	/// <summary>Creates the immutable style.</summary>
	public ComputedStyle Build() => new()
	{
		Color = this.Color,
		Fill = this.Fill,
		FillOpacity = this.FillOpacity,
		FillRule = this.FillRule,
		Stroke = this.Stroke,
		StrokeOpacity = this.StrokeOpacity,
		StrokeWidth = this.StrokeWidth,
		StrokeLineCap = this.StrokeLineCap,
		StrokeLineJoin = this.StrokeLineJoin,
		StrokeMiterLimit = this.StrokeMiterLimit,
		StrokeDashArray = this.StrokeDashArray,
		StrokeDashOffset = this.StrokeDashOffset,
		ClipRule = this.ClipRule,
		Visibility = this.Visibility,
		FontFamily = this.FontFamily,
		FontSize = this.FontSize,
		FontStyle = this.FontStyle,
		FontWeight = this.FontWeight,
		FontSmallCaps = this.FontSmallCaps,
		FontStretch = this.FontStretch,
		TextAnchor = this.TextAnchor,
		LetterSpacing = this.LetterSpacing,
		WordSpacing = this.WordSpacing,
		Direction = this.Direction,
		WritingMode = this.WritingMode,
		Kerning = this.Kerning,
		MarkerStart = this.MarkerStart,
		MarkerMid = this.MarkerMid,
		MarkerEnd = this.MarkerEnd,
		PaintOrder = this.PaintOrder,
		ColorInterpolation = this.ColorInterpolation,
		ColorInterpolationFilters = this.ColorInterpolationFilters,
		ShapeAntialias = this.ShapeAntialias,
		ImageSmoothing = this.ImageSmoothing,
		PreserveWhiteSpace = this.PreserveWhiteSpace,
		Display = this.Display,
		Opacity = this.Opacity,
		ClipPath = this.ClipPath,
		Mask = this.Mask,
		Filter = this.Filter,
		Overflow = this.Overflow,
		ClipRect = this.ClipRect,
		StopColor = this.StopColor,
		StopOpacity = this.StopOpacity,
		FloodColor = this.FloodColor,
		FloodOpacity = this.FloodOpacity,
		LightingColor = this.LightingColor,
		StopColorIsCurrentColor = this.StopColorIsCurrentColor,
		FloodColorIsCurrentColor = this.FloodColorIsCurrentColor,
		LightingColorIsCurrentColor = this.LightingColorIsCurrentColor,
		TextDecoration = this.TextDecoration,
		DominantBaseline = this.DominantBaseline,
		AlignmentBaseline = this.AlignmentBaseline,
		BaselineShift = this.BaselineShift,
		VectorEffect = this.VectorEffect,
		TransformOrigin = this.TransformOrigin,
	};
}
