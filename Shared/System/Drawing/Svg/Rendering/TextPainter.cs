// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Geometry;
using System.Drawing.Svg.Styling;
using System.Drawing.Svg.Text;

namespace System.Drawing.Svg.Rendering;

/// <summary>
/// Renders &lt;text&gt; through <see cref="SvgTextLayout"/>: each run is filled and stroked like a shape with its
/// own style; paint servers use the whole text element's bounding box; decorations use the declaring element's style.
/// Underline and overline paint under the glyphs, line-through over them.
/// </summary>
internal sealed class TextPainter
{
	private readonly RenderContext context;
	private readonly Dictionary<(SvgElement Element, float Width, float Height), IReadOnlyList<SvgTextRun>> layouts = new();

	public TextPainter(RenderContext context)
	{
		this.context = context;
	}

	/// <summary>Renders (or measures) a text element.</summary>
	public void Render(SvgElement element, ComputedStyle style, in RenderState state)
	{
		IReadOnlyList<SvgTextRun> runs = this.Layout(element, style, state);
		if (runs.Count == 0)
		{
			return;
		}

		if (state.Mode == RenderMode.ObjectBBox)
		{
			foreach (SvgTextRun run in runs)
			{
				if (!run.Glyphs.IsEmpty)
				{
					state.Bounds!.Add(this.context.Services.GetPathBounds(run.Glyphs, state.Transform));
				}
			}

			return;
		}

		Dictionary<SvgElement, ComputedStyle>? shadowStyles = state.InShadow ? new Dictionary<SvgElement, ComputedStyle>() : null;
		SvgLengthContext lengths = this.context.Lengths(state, style);

		if (state.Mode == RenderMode.Clip)
		{
			foreach (SvgTextRun run in runs)
			{
				ComputedStyle runStyle = this.GetRunStyle(run, element, style, shadowStyles);
				if (runStyle.Visibility != SvgVisibility.Visible)
				{
					continue;
				}

				foreach (SvgPath? part in new[] { run.Decorations, run.Glyphs, run.LineThrough })
				{
					if (part is { IsEmpty: false })
					{
						this.context.Shapes.FillCoverage(part, SvgFillRule.NonZero, state.Surface!, state.Transform, true);
					}
				}
			}

			return;
		}

		if (state.Mode == RenderMode.DeviceBounds)
		{
			foreach (SvgTextRun run in runs)
			{
				ComputedStyle runStyle = this.GetRunStyle(run, element, style, shadowStyles);
				if (runStyle.Visibility != SvgVisibility.Visible)
				{
					continue;
				}

				this.context.Shapes.MeasureGeometry(run.Glyphs, runStyle, state, lengths);
				if (run.Decorations != null)
				{
					this.context.Shapes.MeasureGeometry(run.Decorations, run.DecorationStyle ?? runStyle, state, lengths);
				}

				if (run.LineThrough != null)
				{
					this.context.Shapes.MeasureGeometry(run.LineThrough, run.LineThroughStyle ?? runStyle, state, lengths);
				}
			}

			return;
		}

		// The text element's bounding box, for objectBoundingBox paint servers.
		var bounds = new BoundsAccumulator();
		foreach (SvgTextRun run in runs)
		{
			if (!run.Glyphs.IsEmpty)
			{
				bounds.Add(this.context.Services.GetPathBounds(run.Glyphs, null));
			}
		}

		RectangleF bbox = bounds.Bounds;
		foreach (SvgTextRun run in runs)
		{
			ComputedStyle runStyle = this.GetRunStyle(run, element, style, shadowStyles);
			if (runStyle.Visibility != SvgVisibility.Visible)
			{
				continue;
			}

			SvgLengthContext runLengths = this.context.Lengths(state, runStyle);
			if (run.Decorations != null && !run.Decorations.IsEmpty)
			{
				ComputedStyle decorationStyle = run.DecorationStyle ?? runStyle;
				this.PaintPath(run.Decorations, run.Source, decorationStyle, state, bbox, this.context.Lengths(state, decorationStyle));
			}

			if (!run.Glyphs.IsEmpty)
			{
				this.PaintPath(run.Glyphs, run.Source, runStyle, state, bbox, runLengths);
			}

			// Line-through paints over the glyphs (CSS Text Decoration 3 §2.5).
			if (run.LineThrough != null && !run.LineThrough.IsEmpty)
			{
				ComputedStyle lineThroughStyle = run.LineThroughStyle ?? runStyle;
				this.PaintPath(run.LineThrough, run.Source, lineThroughStyle, state, bbox, this.context.Lengths(state, lineThroughStyle));
			}
		}
	}

	private void PaintPath(SvgPath path, SvgElement source, ComputedStyle style, in RenderState state, RectangleF bbox, in SvgLengthContext lengths)
	{
		foreach (PaintStep step in ShapePainter.GetPaintSteps(style.PaintOrder))
		{
			if (step == PaintStep.Fill)
			{
				this.context.Shapes.PaintFill(path, source, style with { FillRule = SvgFillRule.NonZero }, state, bbox);
			}
			else if (step == PaintStep.Stroke)
			{
				this.context.Shapes.PaintStroke(path, source, style, state, bbox, lengths);
			}
		}
	}

	private IReadOnlyList<SvgTextRun> Layout(SvgElement element, ComputedStyle style, in RenderState state)
	{
		var key = (element, state.ViewportWidth, state.ViewportHeight);
		if (this.layouts.TryGetValue(key, out IReadOnlyList<SvgTextRun>? cached))
		{
			return cached;
		}

		SvgLengthContext lengths = this.context.Lengths(state, style);
		RenderState captured = state;
		var layoutContext = new SvgTextLayoutContext(
			lengths,
			href => this.ResolvePath(element, href, captured),
			this.context.Options.DefaultFontFamily,
			this.context.Warn,
			href => this.context.ResolveReference(element, href));

		IReadOnlyList<SvgTextRun> runs = this.context.Services.LayoutText(element, layoutContext) ?? Array.Empty<SvgTextRun>();
		this.layouts[key] = runs;
		return runs;
	}

	/// <summary>The geometry of a textPath target in the text's user space (the target's transform applied).</summary>
	private SvgPath? ResolvePath(SvgElement text, string href, in RenderState state)
	{
		SvgElement? target = this.context.ResolveReference(text, href);
		if (target == null || ElementRenderer.Classify(target) != ElementKind.Shape)
		{
			return null;
		}

		SvgPath? path = this.context.Services.BuildShape(target, this.context.Lengths(state, target.Style));
		if (path == null)
		{
			return null;
		}

		Matrix3x2 transform = this.context.GetTransform(target);
		return transform.IsIdentity ? path : this.context.Services.TransformPath(path, transform);
	}

	/// <summary>The style of a run: the layout's, or recomputed along the shadow tree inside a use instance.</summary>
	private ComputedStyle GetRunStyle(SvgTextRun run, SvgElement text, ComputedStyle textStyle, Dictionary<SvgElement, ComputedStyle>? shadowStyles)
	{
		if (shadowStyles == null)
		{
			return run.Style;
		}

		if (ReferenceEquals(run.Source, text))
		{
			return textStyle;
		}

		if (shadowStyles.TryGetValue(run.Source, out ComputedStyle? known))
		{
			return known;
		}

		var chain = new List<SvgElement>();
		for (SvgElement? e = run.Source; e != null && !ReferenceEquals(e, text); e = e.Parent)
		{
			chain.Add(e);
		}

		ComputedStyle current = textStyle;
		for (int i = chain.Count - 1; i >= 0; i--)
		{
			if (!shadowStyles.TryGetValue(chain[i], out ComputedStyle? computed))
			{
				computed = this.context.Services.ComputeStyle(chain[i], current, this.context.StyleDefaults);
				shadowStyles[chain[i]] = computed;
			}

			current = computed;
		}

		return current;
	}
}
