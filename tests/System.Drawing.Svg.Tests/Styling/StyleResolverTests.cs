// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Styling;
using Xunit;

namespace System.Drawing.Svg.Tests.Styling;

public class StyleResolverTests
{
	private readonly SvgDocumentModel document = new(new SvgLoadOptions());

	private SvgElement Element(string name, params string[] specified) => this.ElementNs(name, SvgNames.SvgNamespace, specified);

	private SvgElement ElementNs(string name, string ns, params string[] specified)
	{
		var element = new SvgElement(name, ns, this.document);
		for (int i = 0; i + 1 < specified.Length; i += 2)
		{
			element.Specified[specified[i]] = specified[i + 1];
		}

		return element;
	}

	private SvgElement Root(params string[] specified)
	{
		SvgElement root = this.Element("svg", specified);
		this.document.Root = root;
		return root;
	}

	private static SvgElement Add(SvgElement parent, SvgElement child)
	{
		parent.AppendChild(child);
		return child;
	}

	/// <summary>Resolves a root -> child chain and returns the deepest style.</summary>
	private ComputedStyle Chain(params string[][] levels)
	{
		SvgElement current = this.Root(levels[0]);
		for (int i = 1; i < levels.Length; i++)
		{
			current = Add(current, this.Element("g", levels[i]));
		}

		this.Resolve();
		return current.Style;
	}

	private ComputedStyle Single(params string[] specified) => this.Chain(Array.Empty<string>(), specified);

	private void Resolve() => StyleResolver.ResolveAll(this.document, StyleDefaults.Default);

	private bool HasWarning(SvgWarningKind kind) => this.document.Warnings.Exists(w => w.Kind == kind);

	// ---- Defaults and inheritance -------------------------------------------------------------

	[Fact]
	public void RootGetsDefaults()
	{
		ComputedStyle style = this.Chain(Array.Empty<string>());
		Assert.Equal(16f, style.FontSize);
		Assert.Equal(new[] { "sans-serif" }, style.FontFamily);
		Assert.Equal(Color.Black.ToArgb(), style.Color.ToArgb());
		Assert.Equal(SvgPaintKind.Color, style.Fill.Kind);
		Assert.Equal(SvgPaint.None, style.Stroke);
		Assert.Equal(400, style.FontWeight);
	}

	[Fact]
	public void CustomDefaultsSeedTheRoot()
	{
		SvgElement root = this.Root();
		SvgElement child = Add(root, this.Element("text", "font-size", "medium", "fill", "currentColor"));
		StyleResolver.ResolveAll(this.document, new StyleDefaults(20f, Color.Blue, new[] { "serif" }));
		Assert.Equal(20f, root.Style.FontSize);
		Assert.Equal(Color.Blue.ToArgb(), root.Style.Color.ToArgb());
		Assert.Equal(new[] { "serif" }, root.Style.FontFamily);
		Assert.Equal(20f, child.Style.FontSize);
		Assert.Equal(Color.Blue.ToArgb(), child.Style.Fill.Color.ToArgb());
	}

	[Fact]
	public void InheritedPropertiesInheritAndOthersDoNot()
	{
		ComputedStyle style = this.Chain(
			new[] { "fill", "red", "stroke-width", "3", "opacity", "0.5", "visibility", "hidden", "display", "inline", "stop-color", "blue" },
			Array.Empty<string>(),
			new[] { "x-unknown", "1" });
		Assert.Equal(Color.Red.ToArgb(), style.Fill.Color.ToArgb());
		Assert.Equal(new SvgLength(3f), style.StrokeWidth);
		Assert.Equal(SvgVisibility.Hidden, style.Visibility);
		Assert.Equal(1f, style.Opacity);
		Assert.Equal(Color.Black.ToArgb(), style.StopColor.ToArgb());
	}

	[Fact]
	public void InheritKeywordCopiesParentValueForNonInheritedProperty()
	{
		ComputedStyle style = this.Chain(
			new[] { "opacity", "0.5", "stop-color", "lime", "clip-path", "url(#c)" },
			new[] { "opacity", "inherit", "stop-color", "INHERIT", "clip-path", "inherit" });
		Assert.Equal(0.5f, style.Opacity);
		Assert.Equal(Color.Lime.ToArgb(), style.StopColor.ToArgb());
		Assert.Equal(new SvgUrlReference("#c"), style.ClipPath);
	}

	[Fact]
	public void InitialKeywordResetsInheritedProperty()
	{
		ComputedStyle style = this.Chain(
			new[] { "fill", "red", "font-size", "40", "stroke", "blue", "visibility", "hidden" },
			new[] { "fill", "initial", "font-size", "initial", "stroke", "Initial", "visibility", "initial" });
		Assert.Equal(SvgPaint.Black, style.Fill);
		Assert.Equal(16f, style.FontSize);
		Assert.Equal(SvgPaint.None, style.Stroke);
		Assert.Equal(SvgVisibility.Visible, style.Visibility);
	}

	[Fact]
	public void UnsetInheritsOrResets()
	{
		ComputedStyle style = this.Chain(
			new[] { "fill", "red", "opacity", "0.5" },
			new[] { "fill", "unset", "opacity", "unset" });
		Assert.Equal(Color.Red.ToArgb(), style.Fill.Color.ToArgb());
		Assert.Equal(1f, style.Opacity);

		var other = new StyleResolverTests();
		ComputedStyle style2 = other.Chain(
			new[] { "opacity", "0.5" },
			new[] { "opacity", "inherit" },
			new[] { "opacity", "unset" });
		Assert.Equal(1f, style2.Opacity);
	}

	[Fact]
	public void ElementsInOtherNamespacesInheritThrough()
	{
		SvgElement root = this.Root("fill", "red");
		SvgElement foreign = Add(root, this.ElementNs("div", "http://www.w3.org/1999/xhtml", "stroke", "blue"));
		SvgElement inner = Add(foreign, this.Element("rect"));
		this.Resolve();
		Assert.Equal(Color.Blue.ToArgb(), foreign.Style.Stroke.Color.ToArgb());
		Assert.Equal(Color.Red.ToArgb(), inner.Style.Fill.Color.ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), inner.Style.Stroke.Color.ToArgb());
	}

	[Fact]
	public void NoRootIsHarmless()
	{
		StyleResolver.ResolveAll(this.document, StyleDefaults.Default);
		Assert.Empty(this.document.Warnings);
	}

	// ---- Sharing -----------------------------------------------------------------------------------

	[Fact]
	public void UnstyledChildrenShareTheParentInstance()
	{
		SvgElement root = this.Root("fill", "red");
		SvgElement g = Add(root, this.Element("g"));
		SvgElement rect = Add(g, this.Element("rect"));
		this.Resolve();
		Assert.Same(root.Style, g.Style);
		Assert.Same(root.Style, rect.Style);
	}

	[Fact]
	public void ChildOfNonInheritedValueGetsOwnInstanceButSiblingsShare()
	{
		SvgElement root = this.Root("opacity", "0.5");
		SvgElement a = Add(root, this.Element("rect", "fill", "blue"));
		SvgElement b = Add(root, this.Element("rect", "fill", "blue"));
		SvgElement c = Add(root, this.Element("rect"));
		SvgElement d = Add(root, this.Element("rect"));
		this.Resolve();
		Assert.NotSame(root.Style, c.Style);
		Assert.Equal(1f, c.Style.Opacity);
		Assert.Same(c.Style, d.Style);
		Assert.Same(a.Style, b.Style);
		Assert.Equal(1f, a.Style.Opacity);
	}

	[Fact]
	public void SpecifiedValueEqualToInheritedSharesParent()
	{
		SvgElement root = this.Root("fill", "#ff0000");
		SvgElement g = Add(root, this.Element("g", "fill", "#ff0000"));
		this.Resolve();
		Assert.Same(root.Style, g.Style);
	}

	[Fact]
	public void ManyElementsResolveQuicklyWithSharing()
	{
		SvgElement root = this.Root();
		SvgElement current = root;
		for (int i = 0; i < 200; i++)
		{
			current = Add(current, this.Element("g", "stroke-width", "2"));
		}

		for (int i = 0; i < 100_000; i++)
		{
			Add(root, this.Element("rect", "fill", (i % 3) switch { 0 => "red", 1 => "green", _ => "blue" }));
		}

		var watch = Diagnostics.Stopwatch.StartNew();
		this.Resolve();
		watch.Stop();
		var distinct = new HashSet<ComputedStyle>(ReferenceEqualityComparer.Instance);
		foreach (SvgElement child in root.ChildElements)
		{
			distinct.Add(child.Style);
		}

		Assert.Equal(4, distinct.Count);
		Assert.Equal(new SvgLength(2f), current.Style.StrokeWidth);
		Assert.True(watch.ElapsedMilliseconds < 5000, $"took {watch.ElapsedMilliseconds} ms");
	}

	[Fact]
	public void ComputeMatchesResolveAllAndIsSilent()
	{
		SvgElement root = this.Root("color", "red");
		SvgElement rect = Add(root, this.Element("rect", "fill", "currentColor", "stroke-width", "bogus"));
		this.Resolve();
		int warnings = this.document.Warnings.Count;

		ComputedStyle useStyle = root.Style with { Color = Color.Blue };
		ComputedStyle shadow = StyleResolver.Compute(rect, useStyle, StyleDefaults.Default);
		Assert.Equal(Color.Blue.ToArgb(), shadow.Fill.Color.ToArgb());
		Assert.Equal(Color.Red.ToArgb(), rect.Style.Fill.Color.ToArgb());
		Assert.Equal(rect.Style, StyleResolver.Compute(rect, root.Style, StyleDefaults.Default));
		Assert.Equal(warnings, this.document.Warnings.Count);
	}

	// ---- Paint and currentColor ------------------------------------------------------------------

	[Fact]
	public void ParsesPaints()
	{
		Assert.Equal(SvgPaint.None, this.Single("fill", "none").Fill);
		Assert.Equal(SvgPaintKind.ContextFill, new StyleResolverTests().Single("fill", "context-fill").Fill.Kind);
		Assert.Equal(SvgPaintKind.ContextStroke, new StyleResolverTests().Single("stroke", "Context-Stroke").Stroke.Kind);

		SvgPaint url = new StyleResolverTests().Single("fill", "url(#grad)").Fill;
		Assert.Equal(SvgPaintKind.Url, url.Kind);
		Assert.Equal("#grad", url.Url);
		Assert.Null(url.Fallback);

		SvgPaint withFallback = new StyleResolverTests().Single("fill", "url('#grad') #00f").Fill;
		Assert.Equal("#grad", withFallback.Url);
		Assert.Equal(Color.Blue.ToArgb(), withFallback.Fallback!.Color.ToArgb());

		SvgPaint withNone = new StyleResolverTests().Single("fill", "url(#grad) none").Fill;
		Assert.Equal(SvgPaint.None, withNone.Fallback);

		SvgPaint icc = new StyleResolverTests().Single("fill", "#CD853F icc-color(acmecmyk, 0.11, 0.48, 0.83, 0.00)").Fill;
		Assert.Equal(Color.FromArgb(0xCD, 0x85, 0x3F).ToArgb(), icc.Color.ToArgb());
	}

	[Theory]
	[InlineData("context-fill x")]
	[InlineData("url(#a) context-fill")]
	[InlineData("url(#a) red blue")]
	[InlineData("red icc-color(")]
	[InlineData("bogus")]
	public void InvalidPaintFallsBackToInherited(string value)
	{
		ComputedStyle style = this.Chain(new[] { "fill", "green" }, new[] { "fill", value });
		Assert.Equal(Color.Green.ToArgb(), style.Fill.Color.ToArgb());
		Assert.True(this.HasWarning(SvgWarningKind.InvalidValue));
	}

	[Fact]
	public void CurrentColorResolvesToComputedColor()
	{
		ComputedStyle style = this.Single("color", "red", "fill", "currentColor", "stroke", "currentcolor", "stop-color", "currentColor", "flood-color", "currentColor", "lighting-color", "currentColor");
		Assert.Equal(Color.Red.ToArgb(), style.Fill.Color.ToArgb());
		Assert.True(style.Fill.IsCurrentColor);
		Assert.Equal(Color.Red.ToArgb(), style.Stroke.Color.ToArgb());
		Assert.Equal(Color.Red.ToArgb(), style.StopColor.ToArgb());
		Assert.Equal(Color.Red.ToArgb(), style.FloodColor.ToArgb());
		Assert.Equal(Color.Red.ToArgb(), style.LightingColor.ToArgb());
	}

	[Fact]
	public void CurrentColorInheritsAsKeyword()
	{
		// CSS Color 4: currentColor inherits as the keyword, so a child with another color uses its own.
		SvgElement root = this.Root("color", "red", "fill", "currentColor", "stroke", "url(#p) currentColor");
		SvgElement child = Add(root, this.Element("g", "color", "blue"));
		SvgElement grandChild = Add(child, this.Element("rect"));
		SvgElement other = Add(root, this.Element("rect"));
		this.Resolve();
		Assert.Equal(Color.Red.ToArgb(), root.Style.Fill.Color.ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), child.Style.Fill.Color.ToArgb());
		Assert.True(child.Style.Fill.IsCurrentColor);
		Assert.Equal(Color.Blue.ToArgb(), child.Style.Stroke.Fallback!.Color.ToArgb());
		Assert.Equal("#p", child.Style.Stroke.Url);
		Assert.Equal(Color.Blue.ToArgb(), grandChild.Style.Fill.Color.ToArgb());
		Assert.Same(root.Style, other.Style);
	}

	[Fact]
	public void InheritedStopColorCurrentColorUsesChildColor()
	{
		ComputedStyle style = this.Chain(
			new[] { "color", "red", "stop-color", "currentColor" },
			new[] { "color", "lime", "stop-color", "inherit" });
		Assert.Equal(Color.Lime.ToArgb(), style.StopColor.ToArgb());
	}

	[Fact]
	public void ColorCurrentColorMeansInherit()
	{
		ComputedStyle style = this.Chain(new[] { "color", "red" }, new[] { "color", "currentColor", "fill", "currentColor" });
		Assert.Equal(Color.Red.ToArgb(), style.Color.ToArgb());
		Assert.Equal(Color.Red.ToArgb(), style.Fill.Color.ToArgb());
	}

	[Fact]
	public void ExplicitColorFillIsNotRecolored()
	{
		ComputedStyle style = this.Chain(new[] { "color", "red", "fill", "red" }, new[] { "color", "blue" });
		Assert.Equal(Color.Red.ToArgb(), style.Fill.Color.ToArgb());
	}

	// ---- Simple properties ---------------------------------------------------------------------------

	[Fact]
	public void OpacitiesAreClamped()
	{
		ComputedStyle style = this.Single("opacity", "1.5", "fill-opacity", "-1", "stroke-opacity", "50%", "stop-opacity", "0.25", "flood-opacity", "200%");
		Assert.Equal(1f, style.Opacity);
		Assert.Equal(0f, style.FillOpacity);
		Assert.Equal(0.5f, style.StrokeOpacity);
		Assert.Equal(0.25f, style.StopOpacity);
		Assert.Equal(1f, style.FloodOpacity);
	}

	[Fact]
	public void ParsesStrokeProperties()
	{
		ComputedStyle style = this.Single(
			"fill-rule", "evenodd",
			"clip-rule", "EvenOdd",
			"stroke-linecap", "round",
			"stroke-linejoin", "miter-clip",
			"stroke-miterlimit", "1",
			"stroke-width", "2em",
			"stroke-dashoffset", "-1ex",
			"font-size", "10");
		Assert.Equal(SvgFillRule.EvenOdd, style.FillRule);
		Assert.Equal(SvgFillRule.EvenOdd, style.ClipRule);
		Assert.Equal(SvgLineCap.Round, style.StrokeLineCap);
		Assert.Equal(SvgLineJoin.MiterClip, style.StrokeLineJoin);
		Assert.Equal(1f, style.StrokeMiterLimit);
		Assert.Equal(new SvgLength(20f, SvgLengthUnit.Px), style.StrokeWidth);
		Assert.Equal(new SvgLength(-5f, SvgLengthUnit.Px), style.StrokeDashOffset);
		Assert.Equal(SvgLineJoin.Arcs, new StyleResolverTests().Single("stroke-linejoin", "arcs").StrokeLineJoin);
	}

	[Fact]
	public void PercentStrokeWidthIsKept()
	{
		Assert.Equal(new SvgLength(5f, SvgLengthUnit.Percent), this.Single("stroke-width", "5%").StrokeWidth);
	}

	[Theory]
	[InlineData("stroke-miterlimit", "0.5")]
	[InlineData("stroke-miterlimit", "-4")]
	[InlineData("stroke-width", "-1")]
	[InlineData("stroke-width", "1 2")]
	[InlineData("stroke-linecap", "miter")]
	[InlineData("stroke-linejoin", "square")]
	[InlineData("fill-rule", "even-odd")]
	public void InvalidStrokeValuesFallBack(string name, string value)
	{
		ComputedStyle style = this.Chain(
			new[] { "stroke-miterlimit", "8", "stroke-width", "3", "stroke-linecap", "square", "stroke-linejoin", "bevel", "fill-rule", "evenodd" },
			new[] { name, value });
		Assert.Equal(8f, style.StrokeMiterLimit);
		Assert.Equal(new SvgLength(3f), style.StrokeWidth);
		Assert.Equal(SvgLineCap.Square, style.StrokeLineCap);
		Assert.Equal(SvgLineJoin.Bevel, style.StrokeLineJoin);
		Assert.Equal(SvgFillRule.EvenOdd, style.FillRule);
		Assert.Contains(this.document.Warnings, w => w.Kind == SvgWarningKind.InvalidValue && w.Message.Contains(name));
	}

	[Fact]
	public void InvalidNonInheritedValueFallsBackToInitial()
	{
		ComputedStyle style = this.Chain(new[] { "opacity", "0.5" }, new[] { "opacity", "half" });
		Assert.Equal(1f, style.Opacity);
		Assert.Single(this.document.Warnings);
		Assert.Equal("g", this.document.Warnings[0].ElementId);
	}

	[Fact]
	public void ParsesDashArrays()
	{
		IReadOnlyList<SvgLength>? dashes = this.Single("stroke-dasharray", "5, 10 2% 1em", "font-size", "8").StrokeDashArray;
		Assert.Equal(new[] { new SvgLength(5f), new SvgLength(10f), new SvgLength(2f, SvgLengthUnit.Percent), new SvgLength(8f, SvgLengthUnit.Px) }, dashes);
		Assert.Null(new StyleResolverTests().Single("stroke-dasharray", "none").StrokeDashArray);
		Assert.Null(new StyleResolverTests().Single("stroke-dasharray", "0 0, 0").StrokeDashArray);
	}

	[Theory]
	[InlineData("5 -1")]
	[InlineData("5,,1")]
	[InlineData("")]
	[InlineData("a b")]
	public void InvalidDashArrayFallsBack(string value)
	{
		ComputedStyle style = this.Chain(new[] { "stroke-dasharray", "3 4" }, new[] { "stroke-dasharray", value });
		Assert.Equal(new[] { new SvgLength(3f), new SvgLength(4f) }, style.StrokeDashArray);
	}

	[Fact]
	public void ParsesKeywordProperties()
	{
		ComputedStyle style = this.Single(
			"visibility", "collapse",
			"display", "block",
			"overflow", "hidden",
			"text-anchor", "middle",
			"direction", "rtl",
			"writing-mode", "tb-rl",
			"color-interpolation", "linearRGB",
			"color-interpolation-filters", "sRGB",
			"shape-rendering", "crispEdges",
			"image-rendering", "optimizeSpeed",
			"vector-effect", "non-scaling-stroke",
			"dominant-baseline", "central",
			"alignment-baseline", "before-edge",
			"kerning", "0");
		Assert.Equal(SvgVisibility.Collapse, style.Visibility);
		Assert.Equal(SvgDisplay.Other, style.Display);
		Assert.Equal(SvgOverflow.Hidden, style.Overflow);
		Assert.Equal(SvgTextAnchor.Middle, style.TextAnchor);
		Assert.Equal(SvgDirection.Rtl, style.Direction);
		Assert.Equal(SvgWritingMode.VerticalRl, style.WritingMode);
		Assert.Equal(SvgColorInterpolation.LinearRgb, style.ColorInterpolation);
		Assert.Equal(SvgColorInterpolation.SRgb, style.ColorInterpolationFilters);
		Assert.False(style.ShapeAntialias);
		Assert.False(style.ImageSmoothing);
		Assert.Equal(SvgVectorEffect.NonScalingStroke, style.VectorEffect);
		Assert.Equal(SvgBaseline.Central, style.DominantBaseline);
		Assert.Equal(SvgBaseline.BeforeEdge, style.AlignmentBaseline);
		Assert.False(style.Kerning);
	}

	[Theory]
	[InlineData("lr-tb", SvgWritingMode.HorizontalTb)]
	[InlineData("rl-tb", SvgWritingMode.HorizontalTb)]
	[InlineData("lr", SvgWritingMode.HorizontalTb)]
	[InlineData("tb", SvgWritingMode.VerticalRl)]
	[InlineData("horizontal-tb", SvgWritingMode.HorizontalTb)]
	[InlineData("vertical-rl", SvgWritingMode.VerticalRl)]
	[InlineData("vertical-lr", SvgWritingMode.VerticalLr)]
	public void ParsesWritingModes(string value, object expected)
	{
		Assert.Equal((SvgWritingMode)expected, this.Single("writing-mode", value).WritingMode);
	}

	[Theory]
	[InlineData("none", SvgDisplay.None)]
	[InlineData("inline", SvgDisplay.Inline)]
	[InlineData("table-cell", SvgDisplay.Other)]
	[InlineData("NONE", SvgDisplay.None)]
	public void ParsesDisplay(string value, object expected)
	{
		Assert.Equal((SvgDisplay)expected, this.Single("display", value).Display);
	}

	[Fact]
	public void DisplayIsNotInherited()
	{
		Assert.Equal(SvgDisplay.Inline, this.Chain(new[] { "display", "none" }, Array.Empty<string>()).Display);
	}

	[Fact]
	public void ParsesReferences()
	{
		ComputedStyle style = this.Single(
			"marker-start", "url(#m1)",
			"marker-mid", "none",
			"marker-end", "url('#m3')",
			"clip-path", "url(#c)",
			"mask", "url(#m)",
			"filter", "url(#f)");
		Assert.Equal("#m1", style.MarkerStart!.Url);
		Assert.Null(style.MarkerMid);
		Assert.Equal("#m3", style.MarkerEnd!.Url);
		Assert.Equal("#c", style.ClipPath!.Url);
		Assert.Equal("#m", style.Mask!.Url);
		Assert.Equal("#f", style.Filter!.Url);
	}

	[Fact]
	public void MarkersInherit()
	{
		Assert.Equal("#m", this.Chain(new[] { "marker-end", "url(#m)" }, Array.Empty<string>()).MarkerEnd!.Url);
	}

	[Fact]
	public void FilterFunctionsAreUnsupported()
	{
		ComputedStyle style = this.Single("filter", "blur(2px)", "clip-path", "circle(50%)");
		Assert.Null(style.Filter);
		Assert.Null(style.ClipPath);
		Assert.True(this.HasWarning(SvgWarningKind.Unsupported));
	}

	[Fact]
	public void ParsesClipRect()
	{
		ComputedStyle style = this.Single("clip", "rect(1px, 2em, auto, 4)", "font-size", "10");
		Assert.Equal(1f, style.ClipRect!.Value.X);
		Assert.Equal(20f, style.ClipRect.Value.Y);
		Assert.True(float.IsNaN(style.ClipRect.Value.Width));
		Assert.Equal(4f, style.ClipRect.Value.Height);

		Assert.Null(new StyleResolverTests().Single("clip", "auto").ClipRect);
		Assert.NotNull(new StyleResolverTests().Single("clip", "rect(1 2 3 4)").ClipRect);
		var invalid = new StyleResolverTests();
		Assert.Null(invalid.Single("clip", "rect(1, 2, 3)").ClipRect);
		Assert.True(invalid.HasWarning(SvgWarningKind.InvalidValue));
	}

	[Theory]
	[InlineData("normal", SvgPaintOrder.FillStrokeMarkers)]
	[InlineData("stroke", SvgPaintOrder.StrokeFillMarkers)]
	[InlineData("markers", SvgPaintOrder.MarkersFillStroke)]
	[InlineData("fill markers", SvgPaintOrder.FillMarkersStroke)]
	[InlineData("stroke markers fill", SvgPaintOrder.StrokeMarkersFill)]
	[InlineData("markers stroke", SvgPaintOrder.MarkersStrokeFill)]
	public void ParsesPaintOrder(string value, object expected)
	{
		Assert.Equal((SvgPaintOrder)expected, this.Single("paint-order", value).PaintOrder);
	}

	[Fact]
	public void RejectsDuplicatePaintOrder()
	{
		Assert.Equal(SvgPaintOrder.FillStrokeMarkers, this.Single("paint-order", "fill fill").PaintOrder);
		Assert.True(this.HasWarning(SvgWarningKind.InvalidValue));
	}

	[Theory]
	[InlineData("10 20", 10f, SvgLengthUnit.Number, 20f, SvgLengthUnit.Number)]
	[InlineData("center", 50f, SvgLengthUnit.Percent, 50f, SvgLengthUnit.Percent)]
	[InlineData("top", 50f, SvgLengthUnit.Percent, 0f, SvgLengthUnit.Percent)]
	[InlineData("right", 100f, SvgLengthUnit.Percent, 50f, SvgLengthUnit.Percent)]
	[InlineData("top left", 0f, SvgLengthUnit.Percent, 0f, SvgLengthUnit.Percent)]
	[InlineData("left bottom", 0f, SvgLengthUnit.Percent, 100f, SvgLengthUnit.Percent)]
	[InlineData("25% 1em 3px", 25f, SvgLengthUnit.Percent, 16f, SvgLengthUnit.Px)]
	[InlineData("10px", 10f, SvgLengthUnit.Px, 50f, SvgLengthUnit.Percent)]
	public void ParsesTransformOrigin(string value, float x, object xu, float y, object yu)
	{
		(SvgLength X, SvgLength Y) origin = this.Single("transform-origin", value).TransformOrigin;
		Assert.Equal(new SvgLength(x, (SvgLengthUnit)xu), origin.X);
		Assert.Equal(new SvgLength(y, (SvgLengthUnit)yu), origin.Y);
	}

	[Theory]
	[InlineData("10 left")]
	[InlineData("top 10")]
	[InlineData("left right")]
	[InlineData("1 2 3%")]
	[InlineData("1 2 3 4")]
	public void RejectsInvalidTransformOrigin(string value)
	{
		Assert.Equal((SvgLength.Zero, SvgLength.Zero), this.Single("transform-origin", value).TransformOrigin);
		Assert.True(this.HasWarning(SvgWarningKind.InvalidValue));
	}

	[Fact]
	public void ParsesStopFloodLightingColors()
	{
		ComputedStyle style = this.Single("stop-color", "rgba(255,0,0,0.5)", "flood-color", "#0f0", "lighting-color", "blue");
		Assert.Equal(Color.FromArgb(128, 255, 0, 0).ToArgb(), style.StopColor.ToArgb());
		Assert.Equal(Color.Lime.ToArgb(), style.FloodColor.ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), style.LightingColor.ToArgb());
		Assert.Equal(Color.White.ToArgb(), new StyleResolverTests().Single().LightingColor.ToArgb());
	}

	// ---- Text ------------------------------------------------------------------------------------------

	[Fact]
	public void TextDecorationAccumulates()
	{
		ComputedStyle style = this.Chain(
			new[] { "text-decoration", "underline" },
			new[] { "text-decoration", "line-through" },
			new[] { "text-decoration", "none" });
		Assert.Equal(SvgTextDecoration.Underline | SvgTextDecoration.LineThrough, style.TextDecoration);
		Assert.Equal(
			SvgTextDecoration.Overline | SvgTextDecoration.Underline,
			new StyleResolverTests().Single("text-decoration", "overline underline red wavy").TextDecoration);
	}

	[Fact]
	public void ParsesBaselineShift()
	{
		Assert.Equal(new SvgLength(StyleComputation.SuperShiftEm * 20f, SvgLengthUnit.Px), this.Single("font-size", "20", "baseline-shift", "super").BaselineShift);
		Assert.Equal(new SvgLength(StyleComputation.SubShiftEm * 10f, SvgLengthUnit.Px), new StyleResolverTests().Single("font-size", "10", "baseline-shift", "sub").BaselineShift);
		Assert.Equal(new SvgLength(50f, SvgLengthUnit.Percent), new StyleResolverTests().Single("baseline-shift", "50%").BaselineShift);
		Assert.Equal(new SvgLength(-3f), new StyleResolverTests().Single("baseline-shift", "-3").BaselineShift);
		Assert.Equal(new SvgLength(8f, SvgLengthUnit.Px), new StyleResolverTests().Single("baseline-shift", "0.5em").BaselineShift);
		Assert.Equal(SvgLength.Zero, new StyleResolverTests().Chain(new[] { "baseline-shift", "5" }, Array.Empty<string>()).BaselineShift);
	}

	[Fact]
	public void ParsesSpacing()
	{
		ComputedStyle style = this.Single("font-size", "10", "letter-spacing", "0.5em", "word-spacing", "3px");
		Assert.Equal(5f, style.LetterSpacing);
		Assert.Equal(3f, style.WordSpacing);
		Assert.Equal(0f, new StyleResolverTests().Chain(new[] { "letter-spacing", "4" }, new[] { "letter-spacing", "normal" }).LetterSpacing);
		Assert.Equal(4f, new StyleResolverTests().Chain(new[] { "letter-spacing", "4" }, new[] { "letter-spacing", "10%" }).LetterSpacing);
	}

	[Fact]
	public void XmlSpaceAndWhiteSpace()
	{
		SvgElement root = this.Root();
		SvgElement text = Add(root, this.Element("text"));
		text.SetAttribute("xml:space", "preserve");
		SvgElement tspan = Add(text, this.Element("tspan"));
		SvgElement reset = Add(text, this.Element("tspan"));
		reset.SetAttribute("xml:space", "default");
		SvgElement css = Add(text, this.Element("tspan", "white-space", "normal"));
		css.SetAttribute("xml:space", "preserve");
		SvgElement pre = Add(root, this.Element("text", "white-space", "pre"));
		this.Resolve();
		Assert.False(root.Style.PreserveWhiteSpace);
		Assert.True(text.Style.PreserveWhiteSpace);
		Assert.True(tspan.Style.PreserveWhiteSpace);
		Assert.False(reset.Style.PreserveWhiteSpace);
		Assert.False(css.Style.PreserveWhiteSpace);
		Assert.True(pre.Style.PreserveWhiteSpace);
	}

	// ---- Fonts -----------------------------------------------------------------------------------------

	[Theory]
	[InlineData("Arial", new[] { "Arial" })]
	[InlineData("Times New Roman, serif", new[] { "Times New Roman", "serif" })]
	[InlineData("'Times New Roman',SERIF", new[] { "Times New Roman", "serif" })]
	[InlineData("\"Sans-Serif\", Sans-Serif", new[] { "Sans-Serif", "sans-serif" })]
	[InlineData("  Gill   Sans ,  MonoSpace ", new[] { "Gill Sans", "monospace" })]
	[InlineData("'a, b', cursive", new[] { "a, b", "cursive" })]
	public void ParsesFontFamily(string value, string[] expected)
	{
		Assert.Equal(expected, this.Single("font-family", value).FontFamily);
	}

	[Theory]
	[InlineData("Arial,")]
	[InlineData(",Arial")]
	[InlineData("Arial,,serif")]
	[InlineData("'Arial' serif")]
	[InlineData("12px")]
	public void RejectsInvalidFontFamily(string value)
	{
		Assert.Equal(new[] { "sans-serif" }, this.Single("font-family", value).FontFamily);
		Assert.True(this.HasWarning(SvgWarningKind.InvalidValue));
	}

	[Theory]
	[InlineData("xx-small", 16f / 1.728f)]
	[InlineData("x-small", 16f / 1.44f)]
	[InlineData("small", 16f / 1.2f)]
	[InlineData("medium", 16f)]
	[InlineData("large", 16f * 1.2f)]
	[InlineData("x-large", 16f * 1.44f)]
	[InlineData("xx-large", 16f * 1.728f)]
	[InlineData("larger", 30f * 1.2f)]
	[InlineData("smaller", 30f / 1.2f)]
	[InlineData("50%", 15f)]
	[InlineData("2em", 60f)]
	[InlineData("2ex", 30f)]
	[InlineData("1rem", 16f)]
	[InlineData("12pt", 16f)]
	[InlineData("1in", 96f)]
	[InlineData("10mm", 37.7953f)]
	[InlineData("24", 24f)]
	[InlineData("24px", 24f)]
	[InlineData("0", 0f)]
	public void FontSizeValues(string value, float expected)
	{
		ComputedStyle style = this.Chain(Array.Empty<string>(), new[] { "font-size", "30" }, new[] { "font-size", value });
		Assert.Equal(expected, style.FontSize, 2);
	}

	[Theory]
	[InlineData("-1")]
	[InlineData("10vw")]
	[InlineData("big")]
	public void InvalidFontSizeInherits(string value)
	{
		Assert.Equal(30f, this.Chain(new[] { "font-size", "30" }, new[] { "font-size", value }).FontSize);
		Assert.True(this.HasWarning(SvgWarningKind.InvalidValue));
	}

	[Fact]
	public void FontSizeEmChains()
	{
		SvgElement root = this.Root("font-size", "10");
		SvgElement a = Add(root, this.Element("g", "font-size", "2em"));
		SvgElement b = Add(a, this.Element("g", "font-size", "150%"));
		SvgElement c = Add(b, this.Element("text", "font-size", "0.5em", "stroke-width", "0.1em", "letter-spacing", "1ex"));
		SvgElement d = Add(c, this.Element("tspan", "font-size", "2rem"));
		SvgElement e = Add(c, this.Element("tspan"));
		this.Resolve();
		Assert.Equal(10f, root.Style.FontSize);
		Assert.Equal(20f, a.Style.FontSize);
		Assert.Equal(30f, b.Style.FontSize);
		Assert.Equal(15f, c.Style.FontSize);
		Assert.Equal(new SvgLength(1.5f, SvgLengthUnit.Px), c.Style.StrokeWidth);
		Assert.Equal(7.5f, c.Style.LetterSpacing);
		Assert.Equal(20f, d.Style.FontSize);

		// Lengths are inherited as computed px values, not re-resolved against the child's font size.
		Assert.Equal(new SvgLength(1.5f, SvgLengthUnit.Px), d.Style.StrokeWidth);
		Assert.Same(c.Style, e.Style);
	}

	[Fact]
	public void RootRemUsesDefaultFontSize()
	{
		SvgElement root = this.Root("font-size", "2rem");
		SvgElement child = Add(root, this.Element("g", "font-size", "0.5rem"));
		this.Resolve();
		Assert.Equal(32f, root.Style.FontSize);
		Assert.Equal(16f, child.Style.FontSize);
	}

	[Theory]
	[InlineData("normal", 700, 400)]
	[InlineData("bold", 400, 700)]
	[InlineData("100", 400, 100)]
	[InlineData("550", 400, 550)]
	[InlineData("1", 400, 1)]
	[InlineData("1000", 400, 1000)]
	[InlineData("bolder", 50, 400)]
	[InlineData("bolder", 100, 400)]
	[InlineData("bolder", 349, 400)]
	[InlineData("bolder", 350, 700)]
	[InlineData("bolder", 400, 700)]
	[InlineData("bolder", 549, 700)]
	[InlineData("bolder", 550, 900)]
	[InlineData("bolder", 700, 900)]
	[InlineData("bolder", 899, 900)]
	[InlineData("bolder", 900, 900)]
	[InlineData("bolder", 950, 950)]
	[InlineData("lighter", 50, 50)]
	[InlineData("lighter", 100, 100)]
	[InlineData("lighter", 349, 100)]
	[InlineData("lighter", 400, 100)]
	[InlineData("lighter", 549, 100)]
	[InlineData("lighter", 550, 400)]
	[InlineData("lighter", 749, 400)]
	[InlineData("lighter", 750, 700)]
	[InlineData("lighter", 900, 700)]
	[InlineData("lighter", 1000, 700)]
	public void FontWeightValues(string value, int parentWeight, int expected)
	{
		ComputedStyle style = this.Chain(new[] { "font-weight", parentWeight.ToString(Globalization.CultureInfo.InvariantCulture) }, new[] { "font-weight", value });
		Assert.Equal(expected, style.FontWeight);
	}

	[Fact]
	public void BolderChains()
	{
		ComputedStyle style = this.Chain(Array.Empty<string>(), new[] { "font-weight", "bolder" }, new[] { "font-weight", "bolder" }, new[] { "font-weight", "lighter" });
		Assert.Equal(700, style.FontWeight);
	}

	[Theory]
	[InlineData("0")]
	[InlineData("1001")]
	[InlineData("heavy")]
	public void InvalidFontWeightInherits(string value)
	{
		Assert.Equal(700, this.Chain(new[] { "font-weight", "bold" }, new[] { "font-weight", value }).FontWeight);
	}

	[Fact]
	public void ParsesFontStyleVariantStretch()
	{
		ComputedStyle style = this.Single("font-style", "italic", "font-variant", "small-caps", "font-stretch", "condensed");
		Assert.Equal(SvgFontStyle.Italic, style.FontStyle);
		Assert.True(style.FontSmallCaps);
		Assert.Equal(75f, style.FontStretch);
		Assert.Equal(SvgFontStyle.Oblique, new StyleResolverTests().Single("font-style", "oblique 10deg").FontStyle);
		Assert.False(new StyleResolverTests().Chain(new[] { "font-variant", "small-caps" }, new[] { "font-variant", "normal" }).FontSmallCaps);
		Assert.Equal(150f, new StyleResolverTests().Single("font-stretch", "150%").FontStretch);
		Assert.Equal(112.5f, new StyleResolverTests().Single("font-stretch", "wider").FontStretch);
		Assert.Equal(87.5f, new StyleResolverTests().Single("font-stretch", "narrower").FontStretch);
		Assert.Equal(200f, new StyleResolverTests().Chain(new[] { "font-stretch", "ultra-expanded" }, new[] { "font-stretch", "wider" }).FontStretch);
	}

	[Theory]
	[InlineData("ultra-condensed", 50f)]
	[InlineData("extra-condensed", 62.5f)]
	[InlineData("semi-condensed", 87.5f)]
	[InlineData("normal", 100f)]
	[InlineData("semi-expanded", 112.5f)]
	[InlineData("expanded", 125f)]
	[InlineData("extra-expanded", 150f)]
	[InlineData("ultra-expanded", 200f)]
	public void FontStretchKeywords(string value, float expected)
	{
		Assert.Equal(expected, this.Single("font-stretch", value).FontStretch);
	}

	// ---- Keyword table: every property accepts inherit / initial / unset -------------------------------

	public static IEnumerable<object[]> AllProperties()
	{
		foreach (SvgPropertyInfo info in SvgProperties.All)
		{
			yield return new object[] { info.Name };
		}
	}

	[Theory]
	[MemberData(nameof(AllProperties))]
	public void CssWideKeywordsAreAcceptedForEveryProperty(string name)
	{
		foreach (string keyword in new[] { "inherit", "initial", "unset" })
		{
			var test = new StyleResolverTests();
			test.Chain(Array.Empty<string>(), new[] { name, keyword });
			Assert.Empty(test.document.Warnings);
		}
	}

	[Theory]
	[MemberData(nameof(AllProperties))]
	public void InitialValuesFromThePropertyTableParse(string name)
	{
		SvgPropertyInfo info = SvgProperties.Get(name)!;
		if (info.Initial.Length == 0)
		{
			return;
		}

		ComputedStyle viaText = this.Single(name, info.Initial);
		Assert.Empty(this.document.Warnings);
		ComputedStyle viaKeyword = new StyleResolverTests().Single(name, "initial");
		Assert.Equal(viaKeyword with { Color = Color.Empty, Fill = SvgPaint.None, StopColor = Color.Empty, FloodColor = Color.Empty, LightingColor = Color.Empty }, viaText with { Color = Color.Empty, Fill = SvgPaint.None, StopColor = Color.Empty, FloodColor = Color.Empty, LightingColor = Color.Empty });
	}

	// ---- Builder ---------------------------------------------------------------------------------------

	[Fact]
	public void BuilderCopiesEveryProperty()
	{
		var style = new ComputedStyle
		{
			Color = Color.Red,
			Fill = SvgPaint.None,
			FillOpacity = 0.1f,
			FillRule = SvgFillRule.EvenOdd,
			Stroke = SvgPaint.Black,
			StrokeOpacity = 0.2f,
			StrokeWidth = new SvgLength(7f),
			StrokeLineCap = SvgLineCap.Round,
			StrokeLineJoin = SvgLineJoin.Bevel,
			StrokeMiterLimit = 9f,
			StrokeDashArray = new[] { new SvgLength(1f) },
			StrokeDashOffset = new SvgLength(2f),
			ClipRule = SvgFillRule.EvenOdd,
			Visibility = SvgVisibility.Hidden,
			FontFamily = new[] { "x" },
			FontSize = 3f,
			FontStyle = SvgFontStyle.Italic,
			FontWeight = 100,
			FontSmallCaps = true,
			FontStretch = 50f,
			TextAnchor = SvgTextAnchor.End,
			LetterSpacing = 1f,
			WordSpacing = 2f,
			Direction = SvgDirection.Rtl,
			WritingMode = SvgWritingMode.VerticalLr,
			Kerning = false,
			MarkerStart = new SvgUrlReference("#a"),
			MarkerMid = new SvgUrlReference("#b"),
			MarkerEnd = new SvgUrlReference("#c"),
			PaintOrder = SvgPaintOrder.MarkersStrokeFill,
			ColorInterpolation = SvgColorInterpolation.Auto,
			ColorInterpolationFilters = SvgColorInterpolation.SRgb,
			ShapeAntialias = false,
			ImageSmoothing = false,
			PreserveWhiteSpace = true,
			Display = SvgDisplay.None,
			Opacity = 0.3f,
			ClipPath = new SvgUrlReference("#d"),
			Mask = new SvgUrlReference("#e"),
			Filter = new SvgUrlReference("#f"),
			Overflow = SvgOverflow.Scroll,
			ClipRect = new RectangleF(1, 2, 3, 4),
			StopColor = Color.Green,
			StopOpacity = 0.4f,
			FloodColor = Color.Blue,
			FloodOpacity = 0.5f,
			LightingColor = Color.Gray,
			StopColorIsCurrentColor = true,
			FloodColorIsCurrentColor = true,
			LightingColorIsCurrentColor = true,
			TextDecoration = SvgTextDecoration.Overline,
			DominantBaseline = SvgBaseline.Hanging,
			AlignmentBaseline = SvgBaseline.Middle,
			BaselineShift = new SvgLength(5f),
			VectorEffect = SvgVectorEffect.NonScalingStroke,
			TransformOrigin = (new SvgLength(1f), new SvgLength(2f)),
		};

		// Guard against new ComputedStyle members that the builder does not know about.
		foreach (Reflection.PropertyInfo property in typeof(ComputedStyle).GetProperties())
		{
			if (property.CanWrite && property.GetIndexParameters().Length == 0)
			{
				Assert.NotEqual(property.GetValue(ComputedStyle.Initial), property.GetValue(style));
			}
		}

		var builder = new StyleBuilder();
		builder.Reset(style, style);
		Assert.Equal(style, builder.Build());
	}
}
