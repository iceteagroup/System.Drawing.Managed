// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;

namespace System.Drawing.Svg.Styling;

/// <summary>
/// Computes the style of one element at a time from its specified values and its parent's computed style.
/// One instance is used by one thread at a time (it owns a reusable <see cref="StyleBuilder"/>).
/// </summary>
internal sealed class StyleComputation
{
	/// <summary>The em-based offsets used for baseline-shift: sub and super.</summary>
	internal const float SubShiftEm = -0.2f, SuperShiftEm = 0.4f;

	/// <summary>The CSS font-size keyword scaling factor between adjacent sizes (and for larger / smaller).</summary>
	internal const float FontSizeRatio = 1.2f;

	private const float CssDpi = 96f;

	private readonly StyleBuilder builder = new();
	private readonly ComputedStyle initial;
	private readonly StyleDefaults defaults;
	private readonly SvgDocumentModel? warnings;
	private ComputedStyle parent = ComputedStyle.Initial;
	private SvgElement? element;

	/// <summary>Initializes a new instance.</summary>
	/// <param name="initial">The initial style (initial values adjusted by <paramref name="defaults"/>).</param>
	/// <param name="defaults">The defaults.</param>
	/// <param name="warnings">Where to report invalid values, or null to stay silent.</param>
	/// <param name="rootFontSize">The root element's computed font size (for rem).</param>
	public StyleComputation(ComputedStyle initial, StyleDefaults defaults, SvgDocumentModel? warnings, float rootFontSize)
	{
		this.initial = initial;
		this.defaults = defaults;
		this.warnings = warnings;
		this.RootFontSize = rootFontSize;
	}

	/// <summary>Gets or sets the root element's computed font size in px (for rem).</summary>
	public float RootFontSize { get; set; }

	/// <summary>
	/// Computes the style of <paramref name="element"/> with <paramref name="parentStyle"/> as the parent's computed style.
	/// Returns <paramref name="parentStyle"/> itself when the result is identical.
	/// </summary>
	public ComputedStyle Compute(SvgElement element, ComputedStyle parentStyle)
	{
		this.element = element;
		this.parent = parentStyle;
		StyleBuilder b = this.builder;
		b.Reset(parentStyle, this.initial);

		SvgAttributeMap specified = element.Specified;
		if (specified.Count > 0)
		{
			// color first (currentColor in other properties), then font-size (em in other lengths).
			if (specified.TryGetValue("color", out string? value))
			{
				this.Apply("color", value);
			}

			if (specified.TryGetValue("font-size", out value))
			{
				this.Apply("font-size", value);
			}

			foreach (KeyValuePair<string, string> pair in specified)
			{
				if (pair.Key != "color" && pair.Key != "font-size")
				{
					this.Apply(pair.Key, pair.Value);
				}
			}
		}

		string? xmlSpace = element.GetAttribute("xml:space");
		if (xmlSpace != null && !specified.ContainsKey("white-space"))
		{
			string space = xmlSpace.Trim();
			if (space == "preserve")
			{
				b.PreserveWhiteSpace = true;
			}
			else if (space == "default")
			{
				b.PreserveWhiteSpace = false;
			}
			else
			{
				this.Invalid("xml:space", xmlSpace);
			}
		}

		this.ResolveCurrentColor();
		ComputedStyle result = b.Build();
		this.element = null;
		return result.Equals(parentStyle) ? parentStyle : result;
	}

	private void ResolveCurrentColor()
	{
		StyleBuilder b = this.builder;
		Color color = b.Color;
		b.Fill = Recolor(b.Fill, color);
		b.Stroke = Recolor(b.Stroke, color);
		if (b.StopColorIsCurrentColor)
		{
			b.StopColor = color;
		}

		if (b.FloodColorIsCurrentColor)
		{
			b.FloodColor = color;
		}

		if (b.LightingColorIsCurrentColor)
		{
			b.LightingColor = color;
		}

		static SvgPaint Recolor(SvgPaint paint, Color color)
		{
			if (paint.IsCurrentColor)
			{
				return paint.Color.ToArgb() == color.ToArgb() ? paint : SvgPaint.CurrentColor(color);
			}

			if (paint.Fallback is { IsCurrentColor: true } fallback && fallback.Color.ToArgb() != color.ToArgb())
			{
				return paint with { Fallback = SvgPaint.CurrentColor(color) };
			}

			return paint;
		}
	}

	private void Apply(string name, string value)
	{
		SvgPropertyInfo? info = SvgProperties.Get(name);
		if (info == null)
		{
			return;
		}

		string text = value.Trim();
		if (IsKeyword(text, "inherit") || (IsKeyword(text, "unset") && info.Inherited))
		{
			this.builder.CopyProperty(name, this.parent);
		}
		else if (IsKeyword(text, "initial") || IsKeyword(text, "unset"))
		{
			this.builder.CopyProperty(name, this.initial);
		}
		else if (!this.TryApplyValue(name, text))
		{
			this.Invalid(name, value);
		}
	}

	private void Invalid(string name, string value)
		=> this.warnings?.Warn(SvgWarningKind.InvalidValue, $"Invalid value \"{value}\" for '{name}' was ignored.", this.element);

	private void Unsupported(string name, string value)
		=> this.warnings?.Warn(SvgWarningKind.Unsupported, $"The value \"{value}\" for '{name}' is not supported and was ignored.", this.element);

	private bool TryApplyValue(string name, string text)
	{
		StyleBuilder b = this.builder;
		if (text.Length == 0)
		{
			return false;
		}

		switch (name)
		{
			case "color":
				if (IsKeyword(text, "currentColor"))
				{
					b.Color = this.parent.Color;
					return true;
				}

				return Assign(TryParseColorWithIcc(text, out var parsedColor), parsedColor, ref b.Color);

			case "fill":
				return Assign(this.TryParsePaint(text, out var parsedFill), parsedFill, ref b.Fill);
			case "stroke":
				return Assign(this.TryParsePaint(text, out var parsedStroke), parsedStroke, ref b.Stroke);
			case "fill-opacity":
				return Assign(TryParseOpacity(text, out var parsedFillOpacity), parsedFillOpacity, ref b.FillOpacity);
			case "stroke-opacity":
				return Assign(TryParseOpacity(text, out var parsedStrokeOpacity), parsedStrokeOpacity, ref b.StrokeOpacity);
			case "opacity":
				return Assign(TryParseOpacity(text, out var parsedOpacity), parsedOpacity, ref b.Opacity);
			case "stop-opacity":
				return Assign(TryParseOpacity(text, out var parsedStopOpacity), parsedStopOpacity, ref b.StopOpacity);
			case "flood-opacity":
				return Assign(TryParseOpacity(text, out var parsedFloodOpacity), parsedFloodOpacity, ref b.FloodOpacity);
			case "fill-rule":
				return Assign(TryParseFillRule(text, out var parsedFillRule), parsedFillRule, ref b.FillRule);
			case "clip-rule":
				return Assign(TryParseFillRule(text, out var parsedClipRule), parsedClipRule, ref b.ClipRule);

			case "stroke-width":
				if (!SvgLength.TryParse(text, out SvgLength width) || width.Value < 0 || !this.TryComputeLength(width, out width))
				{
					return false;
				}

				b.StrokeWidth = width;
				return true;

			case "stroke-linecap":
				switch (ToLowerAscii(text))
				{
					case "butt":
						b.StrokeLineCap = SvgLineCap.Butt;
						return true;
					case "round":
						b.StrokeLineCap = SvgLineCap.Round;
						return true;
					case "square":
						b.StrokeLineCap = SvgLineCap.Square;
						return true;
					default:
						return false;
				}

			case "stroke-linejoin":
				switch (ToLowerAscii(text))
				{
					case "miter":
						b.StrokeLineJoin = SvgLineJoin.Miter;
						return true;
					case "miter-clip":
						b.StrokeLineJoin = SvgLineJoin.MiterClip;
						return true;
					case "round":
						b.StrokeLineJoin = SvgLineJoin.Round;
						return true;
					case "bevel":
						b.StrokeLineJoin = SvgLineJoin.Bevel;
						return true;
					case "arcs":
						b.StrokeLineJoin = SvgLineJoin.Arcs;
						return true;
					default:
						return false;
				}

			case "stroke-miterlimit":
				if (!SvgValueParser.TryParseNumber(text, out float miter) || miter < 1f)
				{
					return false;
				}

				b.StrokeMiterLimit = miter;
				return true;

			case "stroke-dasharray":
				return this.TryParseDashArray(text);

			case "stroke-dashoffset":
				if (!SvgLength.TryParse(text, out SvgLength offset) || !this.TryComputeLength(offset, out offset))
				{
					return false;
				}

				b.StrokeDashOffset = offset;
				return true;

			case "visibility":
				switch (ToLowerAscii(text))
				{
					case "visible":
						b.Visibility = SvgVisibility.Visible;
						return true;
					case "hidden":
						b.Visibility = SvgVisibility.Hidden;
						return true;
					case "collapse":
						b.Visibility = SvgVisibility.Collapse;
						return true;
					default:
						return false;
				}

			case "font-family":
				IReadOnlyList<string>? families = ParseFontFamily(text);
				if (families == null)
				{
					return false;
				}

				b.FontFamily = families;
				return true;

			case "font-size":
				return this.TryParseFontSize(text);

			case "font-style":
				switch (ToLowerAscii(text))
				{
					case "normal":
						b.FontStyle = SvgFontStyle.Normal;
						return true;
					case "italic":
						b.FontStyle = SvgFontStyle.Italic;
						return true;
					case "oblique":
						b.FontStyle = SvgFontStyle.Oblique;
						return true;
					default:
						// "oblique <angle>" (CSS Fonts 4).
						if (text.Length > 8 && text.StartsWith("oblique", StringComparison.OrdinalIgnoreCase) && SvgValueParser.IsWhiteSpace(text[7]))
						{
							b.FontStyle = SvgFontStyle.Oblique;
							return true;
						}

						return false;
				}

			case "font-weight":
				return this.TryParseFontWeight(text);

			case "font-variant":
				return Assign(TryParseFontVariant(text, out var parsedFontSmallCaps), parsedFontSmallCaps, ref b.FontSmallCaps);

			case "font-stretch":
				return this.TryParseFontStretch(text);

			case "text-anchor":
				switch (ToLowerAscii(text))
				{
					case "start":
						b.TextAnchor = SvgTextAnchor.Start;
						return true;
					case "middle":
						b.TextAnchor = SvgTextAnchor.Middle;
						return true;
					case "end":
						b.TextAnchor = SvgTextAnchor.End;
						return true;
					default:
						return false;
				}

			case "letter-spacing":
				return Assign(this.TryParseSpacing(text, out var parsedLetterSpacing), parsedLetterSpacing, ref b.LetterSpacing);
			case "word-spacing":
				return Assign(this.TryParseSpacing(text, out var parsedWordSpacing), parsedWordSpacing, ref b.WordSpacing);

			case "direction":
				switch (ToLowerAscii(text))
				{
					case "ltr":
						b.Direction = SvgDirection.Ltr;
						return true;
					case "rtl":
						b.Direction = SvgDirection.Rtl;
						return true;
					default:
						return false;
				}

			case "writing-mode":
				switch (ToLowerAscii(text))
				{
					case "lr-tb":
					case "lr":
					case "rl-tb":
					case "rl":
					case "horizontal-tb":
						b.WritingMode = SvgWritingMode.HorizontalTb;
						return true;
					case "tb-rl":
					case "tb":
					case "vertical-rl":
					case "sideways-rl":
						b.WritingMode = SvgWritingMode.VerticalRl;
						return true;
					case "vertical-lr":
					case "sideways-lr":
						b.WritingMode = SvgWritingMode.VerticalLr;
						return true;
					default:
						return false;
				}

			case "kerning":
				if (IsKeyword(text, "auto"))
				{
					b.Kerning = true;
					return true;
				}

				if (!SvgLength.TryParse(text, out SvgLength kerning) || kerning.IsPercent)
				{
					return false;
				}

				b.Kerning = kerning.Value != 0f;
				return true;

			case "marker-start":
				return Assign(TryParseReference(text, out var parsedMarkerStart), parsedMarkerStart, ref b.MarkerStart);
			case "marker-mid":
				return Assign(TryParseReference(text, out var parsedMarkerMid), parsedMarkerMid, ref b.MarkerMid);
			case "marker-end":
				return Assign(TryParseReference(text, out var parsedMarkerEnd), parsedMarkerEnd, ref b.MarkerEnd);

			case "paint-order":
				return Assign(TryParsePaintOrder(text, out var parsedPaintOrder), parsedPaintOrder, ref b.PaintOrder);

			case "color-interpolation":
				return Assign(TryParseColorInterpolation(text, out var parsedColorInterpolation), parsedColorInterpolation, ref b.ColorInterpolation);
			case "color-interpolation-filters":
				return Assign(TryParseColorInterpolation(text, out var parsedColorInterpolationFilters), parsedColorInterpolationFilters, ref b.ColorInterpolationFilters);

			case "shape-rendering":
				switch (ToLowerAscii(text))
				{
					case "auto":
					case "geometricprecision":
						b.ShapeAntialias = true;
						return true;
					case "optimizespeed":
					case "crispedges":
						b.ShapeAntialias = false;
						return true;
					default:
						return false;
				}

			case "image-rendering":
				switch (ToLowerAscii(text))
				{
					case "auto":
					case "optimizequality":
					case "smooth":
					case "high-quality":
						b.ImageSmoothing = true;
						return true;
					case "optimizespeed":
					case "pixelated":
					case "crisp-edges":
						b.ImageSmoothing = false;
						return true;
					default:
						return false;
				}

			case "white-space":
				switch (ToLowerAscii(text))
				{
					case "normal":
					case "nowrap":
					case "pre-line":
						b.PreserveWhiteSpace = false;
						return true;
					case "pre":
					case "pre-wrap":
					case "break-spaces":
						b.PreserveWhiteSpace = true;
						return true;
					default:
						return false;
				}

			case "display":
				return Assign(TryParseDisplay(text, out var parsedDisplay), parsedDisplay, ref b.Display);

			case "clip-path":
				return Assign(this.TryParseResourceReference(name, text, out var parsedClipPath), parsedClipPath, ref b.ClipPath);
			case "mask":
				return Assign(this.TryParseResourceReference(name, text, out var parsedMask), parsedMask, ref b.Mask);
			case "filter":
				return Assign(this.TryParseResourceReference(name, text, out var parsedFilter), parsedFilter, ref b.Filter);

			case "overflow":
				switch (ToLowerAscii(text))
				{
					case "visible":
						b.Overflow = SvgOverflow.Visible;
						return true;
					case "hidden":
					case "clip":
						b.Overflow = SvgOverflow.Hidden;
						return true;
					case "scroll":
						b.Overflow = SvgOverflow.Scroll;
						return true;
					case "auto":
						b.Overflow = SvgOverflow.Auto;
						return true;
					default:
						return false;
				}

			case "clip":
				return this.TryParseClip(text);

			case "stop-color":
				if (!this.TryParseColorProperty(text, out Color parsedStopColor, out bool parsedStopColorIsCurrentColor))
				{
					return false;
				}

				b.StopColor = parsedStopColor;
				b.StopColorIsCurrentColor = parsedStopColorIsCurrentColor;
				return true;

			case "flood-color":
				if (!this.TryParseColorProperty(text, out Color parsedFloodColor, out bool parsedFloodColorIsCurrentColor))
				{
					return false;
				}

				b.FloodColor = parsedFloodColor;
				b.FloodColorIsCurrentColor = parsedFloodColorIsCurrentColor;
				return true;

			case "lighting-color":
				if (!this.TryParseColorProperty(text, out Color parsedLightingColor, out bool parsedLightingColorIsCurrentColor))
				{
					return false;
				}

				b.LightingColor = parsedLightingColor;
				b.LightingColorIsCurrentColor = parsedLightingColorIsCurrentColor;
				return true;

			case "text-decoration":
				if (!TryParseTextDecoration(text, out SvgTextDecoration decoration))
				{
					return false;
				}

				b.TextDecoration |= decoration;
				return true;

			case "dominant-baseline":
				return Assign(TryParseBaseline(text, dominant: true, out var parsedDominantBaseline), parsedDominantBaseline, ref b.DominantBaseline);
			case "alignment-baseline":
				return Assign(TryParseBaseline(text, dominant: false, out var parsedAlignmentBaseline), parsedAlignmentBaseline, ref b.AlignmentBaseline);

			case "baseline-shift":
				return this.TryParseBaselineShift(text);

			case "vector-effect":
				switch (ToLowerAscii(text))
				{
					case "none":
					case "non-scaling-size":
					case "non-rotation":
					case "fixed-position":
						b.VectorEffect = SvgVectorEffect.None;
						return true;
					case "non-scaling-stroke":
						b.VectorEffect = SvgVectorEffect.NonScalingStroke;
						return true;
					default:
						return false;
				}

			case "transform-origin":
				return this.TryParseTransformOrigin(text);

			default:
				// Known but not stored (cursor, pointer-events, text-rendering, ...): accepted without validation.
				return true;
		}
	}

	// ---- Paint and colors ---------------------------------------------------------------------------

	/// <summary>Parses a paint: none | currentColor | &lt;color&gt; [icc-color()] | url() [fallback] | context-fill | context-stroke.</summary>
	private bool TryParsePaint(string text, out SvgPaint paint)
	{
		paint = SvgPaint.None;
		int pos = 0, end = text.Length;
		if (SvgValueParser.TryScanUrl(text, ref pos, end, out string url))
		{
			SvgValueParser.SkipWhiteSpace(text, ref pos, end);
			SvgPaint? fallback = null;
			if (pos < end && !this.TryParseSimplePaint(text.Substring(pos), allowContext: false, out fallback))
			{
				return false;
			}

			paint = new SvgPaint(SvgPaintKind.Url, Url: url, Fallback: fallback) { Origin = this.element };
			return true;
		}

		if (!this.TryParseSimplePaint(text, allowContext: true, out SvgPaint? simple))
		{
			return false;
		}

		paint = simple!;
		return true;
	}

	private bool TryParseSimplePaint(string text, bool allowContext, out SvgPaint? paint)
	{
		paint = null;
		if (IsKeyword(text, "none"))
		{
			paint = SvgPaint.None;
			return true;
		}

		if (allowContext && IsKeyword(text, "context-fill"))
		{
			paint = new SvgPaint(SvgPaintKind.ContextFill);
			return true;
		}

		if (allowContext && IsKeyword(text, "context-stroke"))
		{
			paint = new SvgPaint(SvgPaintKind.ContextStroke);
			return true;
		}

		if (!this.TryParseColorProperty(text, out Color color, out bool isCurrentColor))
		{
			return false;
		}

		paint = isCurrentColor ? SvgPaint.CurrentColor(color) : new SvgPaint(SvgPaintKind.Color, color);
		return true;
	}

	/// <summary>Parses currentColor or a color with an optional SVG 1.1 icc-color() suffix (ignored).</summary>
	private bool TryParseColorProperty(string text, out Color color, out bool isCurrentColor)
	{
		isCurrentColor = false;
		int end = text.Length;
		if (SvgValueParser.MatchKeyword(text, 0, end, "currentColor"))
		{
			color = this.builder.Color;
			isCurrentColor = true;
			return SkipIccColor(text, "currentColor".Length, end);
		}

		return TryParseColorWithIcc(text, out color);
	}

	private static bool TryParseColorWithIcc(string text, out Color color)
	{
		int pos = 0, end = text.Length;
		return SvgValueParser.TryScanColor(text, ref pos, end, out color) && SkipIccColor(text, pos, end);
	}

	/// <summary>Accepts the end of the text, or whitespace plus "icc-color(...)" (SVG 1.1) up to the end.</summary>
	private static bool SkipIccColor(string text, int pos, int end)
	{
		if (pos == end)
		{
			return true;
		}

		if (!SvgValueParser.SkipWhiteSpace(text, ref pos, end))
		{
			return false;
		}

		const string icc = "icc-color(";
		if (end - pos < icc.Length || string.Compare(text, pos, icc, 0, icc.Length, StringComparison.OrdinalIgnoreCase) != 0)
		{
			return false;
		}

		int close = text.IndexOf(')', pos);
		if (close < 0)
		{
			return false;
		}

		pos = close + 1;
		SvgValueParser.SkipWhiteSpace(text, ref pos, end);
		return pos == end;
	}

	private static bool TryParseOpacity(string text, out float value)
	{
		value = 1f;
		if (!SvgLength.TryParse(text, out SvgLength length))
		{
			return false;
		}

		float v;
		if (length.Unit == SvgLengthUnit.Number)
		{
			v = length.Value;
		}
		else if (length.Unit == SvgLengthUnit.Percent)
		{
			v = length.Value / 100f;
		}
		else
		{
			return false;
		}

		value = v < 0f ? 0f : v > 1f ? 1f : v;
		return true;
	}

	private static bool TryParseFillRule(string text, out SvgFillRule rule)
	{
		rule = SvgFillRule.NonZero;
		switch (ToLowerAscii(text))
		{
			case "nonzero":
				return true;
			case "evenodd":
				rule = SvgFillRule.EvenOdd;
				return true;
			default:
				return false;
		}
	}

	private static bool TryParseColorInterpolation(string text, out SvgColorInterpolation value)
	{
		value = SvgColorInterpolation.Auto;
		switch (ToLowerAscii(text))
		{
			case "auto":
				return true;
			case "srgb":
				value = SvgColorInterpolation.SRgb;
				return true;
			case "linearrgb":
				value = SvgColorInterpolation.LinearRgb;
				return true;
			default:
				return false;
		}
	}

	// ---- Lengths ----------------------------------------------------------------------------------

	/// <summary>Converts em/ex/rem to px with this element's font size; other units are kept. Fails for nothing (always true).</summary>
	private bool TryComputeLength(SvgLength length, out SvgLength computed)
	{
		float fontSize = this.builder.FontSize;
		computed = length.Unit switch
		{
			SvgLengthUnit.Em => new SvgLength(length.Value * fontSize, SvgLengthUnit.Px),
			SvgLengthUnit.Ex => new SvgLength(length.Value * fontSize * 0.5f, SvgLengthUnit.Px),
			SvgLengthUnit.Rem => new SvgLength(length.Value * this.RootFontSize, SvgLengthUnit.Px),
			_ => length,
		};
		return true;
	}

	/// <summary>Converts a length to px using this element's font size and 96 dpi. Fails for percentages and viewport units.</summary>
	private bool TryToPx(SvgLength length, float fontSize, out float px)
	{
		switch (length.Unit)
		{
			case SvgLengthUnit.Percent:
			case SvgLengthUnit.Vw:
			case SvgLengthUnit.Vh:
			case SvgLengthUnit.Vmin:
			case SvgLengthUnit.Vmax:
				px = 0f;
				return false;
			default:
				var context = new SvgLengthContext(0f, 0f, fontSize, this.RootFontSize, CssDpi);
				px = SvgValueParser.ResolveLength(length, context, SvgLengthAxis.Other);
				return true;
		}
	}

	private bool TryParseDashArray(string text)
	{
		StyleBuilder b = this.builder;
		if (IsKeyword(text, "none"))
		{
			b.StrokeDashArray = null;
			return true;
		}

		IReadOnlyList<SvgLength>? list = SvgValueParser.ParseLengthList(text);
		if (list == null || list.Count == 0)
		{
			return false;
		}

		var result = new SvgLength[list.Count];
		bool allZero = true;
		for (int i = 0; i < result.Length; i++)
		{
			SvgLength length = list[i];
			if (length.Value < 0f)
			{
				return false;
			}

			allZero &= length.Value == 0f;
			this.TryComputeLength(length, out result[i]);
		}

		b.StrokeDashArray = allZero ? null : result;
		return true;
	}

	private bool TryParseSpacing(string text, out float value)
	{
		value = 0f;
		if (IsKeyword(text, "normal"))
		{
			return true;
		}

		return SvgLength.TryParse(text, out SvgLength length) && this.TryToPx(length, this.builder.FontSize, out value);
	}

	// ---- Fonts ------------------------------------------------------------------------------------

	private bool TryParseFontSize(string text)
	{
		StyleBuilder b = this.builder;
		float medium = this.defaults.FontSize;
		float parentSize = this.parent.FontSize;
		float size;
		switch (ToLowerAscii(text))
		{
			case "xx-small":
				size = medium / (FontSizeRatio * FontSizeRatio * FontSizeRatio);
				break;
			case "x-small":
				size = medium / (FontSizeRatio * FontSizeRatio);
				break;
			case "small":
				size = medium / FontSizeRatio;
				break;
			case "medium":
				size = medium;
				break;
			case "large":
				size = medium * FontSizeRatio;
				break;
			case "x-large":
				size = medium * FontSizeRatio * FontSizeRatio;
				break;
			case "xx-large":
				size = medium * FontSizeRatio * FontSizeRatio * FontSizeRatio;
				break;
			case "larger":
				size = parentSize * FontSizeRatio;
				break;
			case "smaller":
				size = parentSize / FontSizeRatio;
				break;
			default:
				if (!SvgLength.TryParse(text, out SvgLength length) || length.Value < 0f)
				{
					return false;
				}

				if (length.Unit == SvgLengthUnit.Percent)
				{
					size = parentSize * length.Value / 100f;
				}
				else if (!this.TryToPx(length, parentSize, out size))
				{
					return false;
				}

				break;
		}

		if (float.IsNaN(size) || float.IsInfinity(size))
		{
			return false;
		}

		b.FontSize = size;
		return true;
	}

	private bool TryParseFontWeight(string text)
	{
		int parentWeight = this.parent.FontWeight;
		int weight;
		switch (ToLowerAscii(text))
		{
			case "normal":
				weight = 400;
				break;
			case "bold":
				weight = 700;
				break;
			case "bolder":
				// CSS Fonts 4, §2.2.1 "Relative Weights".
				weight = parentWeight < 350 ? 400 : parentWeight < 550 ? 700 : parentWeight < 900 ? 900 : parentWeight;
				break;
			case "lighter":
				weight = parentWeight < 100 ? parentWeight : parentWeight < 550 ? 100 : parentWeight < 750 ? 400 : 700;
				break;
			default:
				if (!SvgValueParser.TryParseNumber(text, out float number) || number < 1f || number > 1000f)
				{
					return false;
				}

				weight = (int)Math.Round(number, MidpointRounding.AwayFromZero);
				break;
		}

		this.builder.FontWeight = weight;
		return true;
	}

	private static bool TryParseFontVariant(string text, out bool smallCaps)
	{
		smallCaps = false;
		int pos = 0, end = text.Length;
		while (pos < end)
		{
			int start = pos;
			while (pos < end && !SvgValueParser.IsWhiteSpace(text[pos]))
			{
				pos++;
			}

			string token = ToLowerAscii(text.Substring(start, pos - start));
			switch (token)
			{
				case "small-caps":
				case "all-small-caps":
				case "petite-caps":
				case "all-petite-caps":
				case "unicase":
				case "titling-caps":
					smallCaps |= token == "small-caps" || token == "all-small-caps";
					break;
				case "normal":
				case "none":
					if (start != 0 || pos != end)
					{
						return false;
					}

					break;
				default:
					// Other font-variant-* sub-property values (ligatures, numerics, ...) are valid but ignored.
					if (token.Length == 0 || !SvgValueParser.IsAsciiLetter(token[0]))
					{
						return false;
					}

					break;
			}

			SvgValueParser.SkipWhiteSpace(text, ref pos, end);
		}

		return true;
	}

	private static readonly float[] StretchSteps = [50f, 62.5f, 75f, 87.5f, 100f, 112.5f, 125f, 150f, 200f];

	private bool TryParseFontStretch(string text)
	{
		float stretch;
		switch (ToLowerAscii(text))
		{
			case "normal":
				stretch = 100f;
				break;
			case "ultra-condensed":
				stretch = 50f;
				break;
			case "extra-condensed":
				stretch = 62.5f;
				break;
			case "condensed":
				stretch = 75f;
				break;
			case "semi-condensed":
				stretch = 87.5f;
				break;
			case "semi-expanded":
				stretch = 112.5f;
				break;
			case "expanded":
				stretch = 125f;
				break;
			case "extra-expanded":
				stretch = 150f;
				break;
			case "ultra-expanded":
				stretch = 200f;
				break;
			case "wider":
			{
				// SVG 1.1: the next expanded value relative to the parent.
				float parentStretch = this.parent.FontStretch;
				stretch = StretchSteps[StretchSteps.Length - 1];
				foreach (float step in StretchSteps)
				{
					if (step > parentStretch)
					{
						stretch = step;
						break;
					}
				}

				break;
			}

			case "narrower":
			{
				float parentStretch = this.parent.FontStretch;
				stretch = StretchSteps[0];
				for (int i = StretchSteps.Length - 1; i >= 0; i--)
				{
					if (StretchSteps[i] < parentStretch)
					{
						stretch = StretchSteps[i];
						break;
					}
				}

				break;
			}

			default:
				if (!SvgLength.TryParse(text, out SvgLength length) || length.Unit != SvgLengthUnit.Percent || length.Value < 0f)
				{
					return false;
				}

				stretch = length.Value;
				break;
		}

		this.builder.FontStretch = stretch;
		return true;
	}

	/// <summary>
	/// Parses a font-family list: comma separated quoted strings or runs of identifiers (joined with one space).
	/// Unquoted generic family names are lower-cased. Returns null when invalid.
	/// </summary>
	internal static IReadOnlyList<string>? ParseFontFamily(string text)
	{
		var families = new List<string>(2);
		int pos = 0, end = text.Length;
		SvgValueParser.TrimWhiteSpace(text, ref pos, ref end);
		while (true)
		{
			SvgValueParser.SkipWhiteSpace(text, ref pos, end);
			if (pos >= end)
			{
				return null;
			}

			char c = text[pos];
			if (c == '"' || c == '\'')
			{
				pos++;
				if (!SvgValueParser.TryScanStringBody(text, ref pos, end, c, out string name))
				{
					return null;
				}

				families.Add(name);
				SvgValueParser.SkipWhiteSpace(text, ref pos, end);
			}
			else
			{
				var builder = new global::System.Text.StringBuilder();
				int words = 0;
				while (pos < end && text[pos] != ',')
				{
					int start = pos;
					while (pos < end && text[pos] != ',' && !SvgValueParser.IsWhiteSpace(text[pos]))
					{
						char ch = text[pos];
						if (ch == '"' || ch == '\'' || ch == ';' || ch == '(' || ch == ')' || ch == '{' || ch == '}')
						{
							return null;
						}

						pos++;
					}

					if (words++ > 0)
					{
						builder.Append(' ');
					}

					builder.Append(text, start, pos - start);
					SvgValueParser.SkipWhiteSpace(text, ref pos, end);
				}

				if (words == 0 || SvgValueParser.IsDigit(builder[0]))
				{
					return null;
				}

				string name = builder.ToString();
				if (words == 1 && IsGenericFamily(name))
				{
					name = name.ToLowerInvariant();
				}

				families.Add(name);
			}

			if (pos >= end)
			{
				return families;
			}

			if (text[pos] != ',')
			{
				return null;
			}

			pos++;
		}
	}

	private static bool IsGenericFamily(string name)
	{
		switch (ToLowerAscii(name))
		{
			case "serif":
			case "sans-serif":
			case "monospace":
			case "cursive":
			case "fantasy":
			case "system-ui":
			case "ui-serif":
			case "ui-sans-serif":
			case "ui-monospace":
			case "ui-rounded":
			case "math":
			case "emoji":
			case "fangsong":
				return true;
			default:
				return false;
		}
	}

	// ---- Text ---------------------------------------------------------------------------------------

	private static bool TryParseTextDecoration(string text, out SvgTextDecoration decoration)
	{
		decoration = SvgTextDecoration.None;
		if (IsKeyword(text, "none"))
		{
			return true;
		}

		int pos = 0, end = text.Length;
		bool any = false;
		while (pos < end)
		{
			// Colors may contain spaces inside functions: try a color first.
			int colorPos = pos;
			if (SvgValueParser.TryScanColor(text, ref colorPos, end, out _) || SvgValueParser.MatchKeyword(text, pos, end, "currentColor"))
			{
				pos = colorPos == pos ? pos + "currentColor".Length : colorPos;
				SvgValueParser.SkipWhiteSpace(text, ref pos, end);
				continue;
			}

			int start = pos;
			while (pos < end && !SvgValueParser.IsWhiteSpace(text[pos]))
			{
				pos++;
			}

			switch (ToLowerAscii(text.Substring(start, pos - start)))
			{
				case "underline":
					decoration |= SvgTextDecoration.Underline;
					any = true;
					break;
				case "overline":
					decoration |= SvgTextDecoration.Overline;
					any = true;
					break;
				case "line-through":
					decoration |= SvgTextDecoration.LineThrough;
					any = true;
					break;
				case "blink":
					any = true;
					break;
				case "none":
					any = true;
					break;
				case "solid":
				case "double":
				case "dotted":
				case "dashed":
				case "wavy":
					break;
				default:
					return false;
			}

			SvgValueParser.SkipWhiteSpace(text, ref pos, end);
		}

		return any;
	}

	private static bool TryParseBaseline(string text, bool dominant, out SvgBaseline baseline)
	{
		baseline = SvgBaseline.Auto;
		switch (ToLowerAscii(text))
		{
			case "auto":
				baseline = SvgBaseline.Auto;
				return true;
			case "baseline":
				baseline = SvgBaseline.Baseline;
				return !dominant;
			case "before-edge":
				baseline = SvgBaseline.BeforeEdge;
				return !dominant;
			case "after-edge":
				baseline = SvgBaseline.AfterEdge;
				return !dominant;
			case "text-before-edge":
			case "text-top":
				baseline = SvgBaseline.TextBeforeEdge;
				return true;
			case "text-after-edge":
			case "text-bottom":
				baseline = SvgBaseline.TextAfterEdge;
				return true;
			case "middle":
				baseline = SvgBaseline.Middle;
				return true;
			case "central":
				baseline = SvgBaseline.Central;
				return true;
			case "ideographic":
				baseline = SvgBaseline.Ideographic;
				return true;
			case "alphabetic":
				baseline = SvgBaseline.Alphabetic;
				return true;
			case "hanging":
				baseline = SvgBaseline.Hanging;
				return true;
			case "mathematical":
				baseline = SvgBaseline.Mathematical;
				return true;
			case "use-script":
				baseline = SvgBaseline.UseScript;
				return dominant;
			case "no-change":
				baseline = SvgBaseline.NoChange;
				return dominant;
			case "reset-size":
				baseline = SvgBaseline.ResetSize;
				return dominant;
			default:
				return false;
		}
	}

	private bool TryParseBaselineShift(string text)
	{
		StyleBuilder b = this.builder;
		switch (ToLowerAscii(text))
		{
			case "baseline":
				b.BaselineShift = SvgLength.Zero;
				return true;
			case "sub":
				b.BaselineShift = new SvgLength(SubShiftEm * b.FontSize, SvgLengthUnit.Px);
				return true;
			case "super":
				b.BaselineShift = new SvgLength(SuperShiftEm * b.FontSize, SvgLengthUnit.Px);
				return true;
			default:
				if (!SvgLength.TryParse(text, out SvgLength length))
				{
					return false;
				}

				this.TryComputeLength(length, out b.BaselineShift);
				return true;
		}
	}

	// ---- References, display, clip, paint-order, transform-origin -------------------------------------

	private static bool TryParseReference(string text, out SvgUrlReference? reference)
	{
		reference = null;
		if (IsKeyword(text, "none"))
		{
			return true;
		}

		string? url = SvgValueParser.ParseUrl(text);
		if (url == null)
		{
			return false;
		}

		reference = new SvgUrlReference(url);
		return true;
	}

	/// <summary>clip-path / mask / filter: none | url(). CSS functions and shapes are accepted but not supported (null).</summary>
	private bool TryParseResourceReference(string name, string text, out SvgUrlReference? reference)
	{
		if (TryParseReference(text, out reference))
		{
			return true;
		}

		int paren = text.IndexOf('(');
		if (paren > 0 && text[text.Length - 1] == ')' && SvgValueParser.IsAsciiLetter(text[0]))
		{
			this.Unsupported(name, text);
			reference = null;
			return true;
		}

		return false;
	}

	private static bool TryParseDisplay(string text, out SvgDisplay display)
	{
		display = SvgDisplay.Inline;
		switch (ToLowerAscii(text))
		{
			case "inline":
				return true;
			case "none":
				display = SvgDisplay.None;
				return true;
			case "block":
			case "inline-block":
			case "list-item":
			case "run-in":
			case "compact":
			case "marker":
			case "table":
			case "inline-table":
			case "table-row-group":
			case "table-header-group":
			case "table-footer-group":
			case "table-row":
			case "table-column-group":
			case "table-column":
			case "table-cell":
			case "table-caption":
			case "flex":
			case "inline-flex":
			case "grid":
			case "inline-grid":
			case "flow-root":
			case "contents":
			case "ruby":
				display = SvgDisplay.Other;
				return true;
			default:
				return false;
		}
	}

	private bool TryParseClip(string text)
	{
		StyleBuilder b = this.builder;
		if (IsKeyword(text, "auto"))
		{
			b.ClipRect = null;
			return true;
		}

		int pos = 0, end = text.Length;
		if (end < 6 || string.Compare(text, 0, "rect(", 0, 5, StringComparison.OrdinalIgnoreCase) != 0 || text[end - 1] != ')')
		{
			return false;
		}

		pos = 5;
		end--;
		Span<float> values = stackalloc float[4];
		int count = 0;
		while (true)
		{
			SvgValueParser.SkipWhiteSpace(text, ref pos, end);
			if (count == 4 || pos >= end)
			{
				return false;
			}

			if (SvgValueParser.MatchKeyword(text, pos, end, "auto"))
			{
				values[count] = float.NaN;
				pos += 4;
			}
			else if (!SvgValueParser.TryScanLength(text, ref pos, end, out SvgLength length) || !this.TryToPx(length, b.FontSize, out values[count]))
			{
				return false;
			}

			count++;
			bool space = SvgValueParser.SkipWhiteSpace(text, ref pos, end);
			if (pos >= end)
			{
				break;
			}

			if (text[pos] == ',')
			{
				pos++;
			}
			else if (!space)
			{
				return false;
			}
		}

		if (count != 4)
		{
			return false;
		}

		b.ClipRect = new RectangleF(values[0], values[1], values[2], values[3]);
		return true;
	}

	private static bool TryParsePaintOrder(string text, out SvgPaintOrder order)
	{
		order = SvgPaintOrder.FillStrokeMarkers;
		if (IsKeyword(text, "normal"))
		{
			return true;
		}

		// Components: 0 = fill, 1 = stroke, 2 = markers.
		Span<int> sequence = stackalloc int[3];
		int count = 0, seen = 0;
		int pos = 0, end = text.Length;
		while (pos < end)
		{
			int start = pos;
			while (pos < end && !SvgValueParser.IsWhiteSpace(text[pos]))
			{
				pos++;
			}

			int component;
			switch (ToLowerAscii(text.Substring(start, pos - start)))
			{
				case "fill":
					component = 0;
					break;
				case "stroke":
					component = 1;
					break;
				case "markers":
					component = 2;
					break;
				default:
					return false;
			}

			if ((seen & (1 << component)) != 0)
			{
				return false;
			}

			seen |= 1 << component;
			sequence[count++] = component;
			SvgValueParser.SkipWhiteSpace(text, ref pos, end);
		}

		for (int component = 0; component < 3; component++)
		{
			if ((seen & (1 << component)) == 0)
			{
				sequence[count++] = component;
			}
		}

		order = (sequence[0], sequence[1]) switch
		{
			(0, 1) => SvgPaintOrder.FillStrokeMarkers,
			(0, 2) => SvgPaintOrder.FillMarkersStroke,
			(1, 0) => SvgPaintOrder.StrokeFillMarkers,
			(1, 2) => SvgPaintOrder.StrokeMarkersFill,
			(2, 0) => SvgPaintOrder.MarkersFillStroke,
			_ => SvgPaintOrder.MarkersStrokeFill,
		};
		return true;
	}

	private bool TryParseTransformOrigin(string text)
	{
		// <x> [<y> [<z>]] with keywords left/center/right/top/bottom; a single vertical keyword sets y.
		var center = new SvgLength(50f, SvgLengthUnit.Percent);
		Span<SvgLength> values = stackalloc SvgLength[2];
		Span<int> axes = stackalloc int[2]; // 0 = either (center or length), 1 = horizontal keyword, 2 = vertical keyword
		int count = 0;
		int pos = 0, end = text.Length;
		while (pos < end)
		{
			if (count == 3)
			{
				return false;
			}

			int start = pos;
			while (pos < end && !SvgValueParser.IsWhiteSpace(text[pos]))
			{
				pos++;
			}

			string token = text.Substring(start, pos - start);
			SvgValueParser.SkipWhiteSpace(text, ref pos, end);
			if (count == 2)
			{
				// z: a length, ignored.
				if (!SvgLength.TryParse(token, out SvgLength z) || z.IsPercent)
				{
					return false;
				}

				count++;
				continue;
			}

			SvgLength value;
			int axis;
			switch (ToLowerAscii(token))
			{
				case "left":
					value = new SvgLength(0f, SvgLengthUnit.Percent);
					axis = 1;
					break;
				case "right":
					value = new SvgLength(100f, SvgLengthUnit.Percent);
					axis = 1;
					break;
				case "top":
					value = new SvgLength(0f, SvgLengthUnit.Percent);
					axis = 2;
					break;
				case "bottom":
					value = new SvgLength(100f, SvgLengthUnit.Percent);
					axis = 2;
					break;
				case "center":
					value = center;
					axis = 0;
					break;
				default:
					if (!SvgLength.TryParse(token, out value))
					{
						return false;
					}

					this.TryComputeLength(value, out value);
					axis = -1;
					break;
			}

			values[count] = value;
			axes[count] = axis;
			count++;
		}

		SvgLength x, y;
		if (count == 1)
		{
			if (axes[0] == 2)
			{
				x = center;
				y = values[0];
			}
			else
			{
				x = values[0];
				y = center;
			}
		}
		else
		{
			// Two values: horizontal first; keyword pairs may come in either order ("top left").
			int a = axes[0], b = axes[1];
			bool swap;
			if (a != 2 && b != 1)
			{
				swap = false;
			}
			else if ((a == 0 || a == 2) && (b == 0 || b == 1))
			{
				swap = true;
			}
			else
			{
				return false;
			}

			x = swap ? values[1] : values[0];
			y = swap ? values[0] : values[1];
		}

		this.builder.TransformOrigin = (x, y);
		return true;
	}

	// ---- Helpers ----------------------------------------------------------------------------------

	/// <summary>Stores <paramref name="value"/> in <paramref name="field"/> only when parsing succeeded.</summary>
	private static bool Assign<T>(bool success, T value, ref T field)
	{
		if (success)
		{
			field = value;
		}

		return success;
	}

	private static bool IsKeyword(string text, string keyword) => string.Equals(text, keyword, StringComparison.OrdinalIgnoreCase);

	/// <summary>Returns the text with ASCII upper-case letters lowered (the same instance when there are none).</summary>
	internal static string ToLowerAscii(string text)
	{
		foreach (char c in text)
		{
			if (c >= 'A' && c <= 'Z')
			{
				return text.ToLowerInvariant();
			}
		}

		return text;
	}
}
