// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Rendering;

/// <summary>
/// Renders &lt;use&gt; (SVG 1.1 §5.6): the referenced element is instantiated as a shadow tree whose styles are
/// recomputed with the use element as parent, translated by x/y; symbol and svg targets get the use's width/height.
/// The model is never modified (no re-parenting), so concurrent renders stay safe.
/// </summary>
internal sealed class UseInstantiator
{
	private readonly RenderContext context;

	public UseInstantiator(RenderContext context)
	{
		this.context = context;
	}

	/// <summary>Renders (or measures) the instance of a use element. <paramref name="state"/> includes the use's transform.</summary>
	public void Render(SvgElement use, ComputedStyle style, in RenderState state)
	{
		string? href = use.Href;
		SvgElement? target = this.context.ResolveReference(use, href);
		if (target == null)
		{
			this.context.Warn(SvgWarningKind.BrokenReference, $"The <use> reference \"{href}\" could not be resolved.", use);
			return;
		}

		if (IsAncestorOrSelf(target, use))
		{
			this.context.Warn(SvgWarningKind.Cycle, "A <use> element references one of its ancestors; it was skipped.", use);
			return;
		}

		if (!this.context.Enter(target))
		{
			return;
		}

		try
		{
			SvgLengthContext lengths = this.context.Lengths(state, style);
			float x = this.context.GetLength(use, "x", lengths, SvgLengthAxis.Horizontal, 0f);
			float y = this.context.GetLength(use, "y", lengths, SvgLengthAxis.Vertical, 0f);
			float width = this.GetSize(use, "width", lengths, SvgLengthAxis.Horizontal);
			float height = this.GetSize(use, "height", lengths, SvgLengthAxis.Vertical);

			RenderState instance = state with
			{
				Transform = Matrix3x2.CreateTranslation(x, y) * state.Transform,
				InShadow = true,
				UseTarget = target,
				UseWidth = width,
				UseHeight = height,
				OpacityFactor = 1f,
			};

			ComputedStyle targetStyle = this.context.Services.ComputeStyle(target, style, this.context.StyleDefaults);
			this.context.Elements.Render(target, targetStyle, instance);
		}
		finally
		{
			this.context.Exit(target);
		}
	}

	private static bool IsAncestorOrSelf(SvgElement candidate, SvgElement element)
	{
		for (SvgElement? e = element; e != null; e = e.Parent)
		{
			if (ReferenceEquals(e, candidate))
			{
				return true;
			}
		}

		return false;
	}

	private float GetSize(SvgElement use, string name, in SvgLengthContext lengths, SvgLengthAxis axis)
	{
		string? text = use.GetAttribute(name);
		if (text == null || text.Trim() == "auto")
		{
			return float.NaN;
		}

		return this.context.GetLength(use, name, lengths, axis, float.NaN);
	}
}
