// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Geometry;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Rendering;

/// <summary>The kinds of elements the renderer handles.</summary>
internal enum ElementKind : byte
{
	/// <summary>Not rendered (unknown, non-rendering or resource element).</summary>
	None,
	Svg,
	Group,
	Switch,
	Use,
	Symbol,
	Shape,
	Text,
	Image,

	/// <summary>foreignObject: a valid &lt;switch&gt; candidate that renders nothing.</summary>
	ForeignObject,
}

/// <summary>
/// Walks the element tree: display, conditional processing, transforms, viewports, switch, and dispatch to the
/// painting modules. The same walk measures bounds (see <see cref="RenderMode"/>).
/// </summary>
internal sealed class ElementRenderer
{
	private readonly RenderContext context;

	public ElementRenderer(RenderContext context)
	{
		this.context = context;
	}

	/// <summary>Classifies an element.</summary>
	public static ElementKind Classify(SvgElement element)
	{
		if (!element.IsSvg)
		{
			return ElementKind.None;
		}

		switch (element.LocalName)
		{
			case "svg":
				return ElementKind.Svg;
			case "g":
			case "a":
				return ElementKind.Group;
			case "switch":
				return ElementKind.Switch;
			case "use":
				return ElementKind.Use;
			case "symbol":
				return ElementKind.Symbol;
			case "path":
			case "rect":
			case "circle":
			case "ellipse":
			case "line":
			case "polyline":
			case "polygon":
				return ElementKind.Shape;
			case "text":
				return ElementKind.Text;
			case "image":
				return ElementKind.Image;
			case "foreignObject":
				return ElementKind.ForeignObject;
			default:
				return ElementKind.None;
		}
	}

	/// <summary>
	/// Renders (or measures) an element and its subtree. <paramref name="state"/> is in the parent's user space.
	/// Never throws on document content: failures are recorded as warnings and the element is skipped.
	/// </summary>
	public void Render(SvgElement element, ComputedStyle style, in RenderState state)
	{
		ElementKind kind = Classify(element);
		if (kind == ElementKind.None || kind == ElementKind.ForeignObject)
		{
			return;
		}

		bool isUseTarget = ReferenceEquals(element, state.UseTarget);
		if (kind == ElementKind.Symbol && !isUseTarget)
		{
			// symbol renders only as the target of a use.
			return;
		}

		if (style.Display == SvgDisplay.None && !(isUseTarget && kind == ElementKind.Symbol))
		{
			return;
		}

		if (state.Mode == RenderMode.Clip && kind != ElementKind.Shape && kind != ElementKind.Text && kind != ElementKind.Use)
		{
			// Only shapes, text and use contribute to a clipPath (SVG 1.1 §14.3.5).
			return;
		}

		if (!ConditionalProcessing.Evaluate(element, this.context.Languages))
		{
			return;
		}

		if (state.InShadow && !this.context.CountUseInstance(element))
		{
			return;
		}

		if (!this.context.CountElement(element))
		{
			return;
		}

		try
		{
			Matrix3x2 local = ReferenceEquals(element, state.DocumentRoot) ? Matrix3x2.Identity : this.GetLocalTransform(element, style, state);
			RenderState inner = state with { Transform = local * state.Transform };
			if (MatrixMath.IsDegenerate(inner.Transform))
			{
				// A non-invertible transform: the element is not rendered (SVG 1.1 §7.4).
				return;
			}

			switch (state.Mode)
			{
				case RenderMode.Paint:
					this.context.Layers.RenderWithEffects(element, style, inner, kind);
					break;
				case RenderMode.DeviceBounds:
					this.context.Layers.MeasureWithEffects(element, style, inner, kind);
					break;
				default:
					this.RenderContent(element, style, inner, kind);
					break;
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException and not OperationCanceledException)
		{
			this.context.Warn(SvgWarningKind.Unsupported, "The element could not be rendered: " + ex.GetType().Name + ": " + ex.Message, element);
		}
	}

	/// <summary>
	/// Renders the content of an element (everything except its transform and its effects), in its user space.
	/// </summary>
	public void RenderContent(SvgElement element, ComputedStyle style, in RenderState state, ElementKind kind)
	{
		switch (kind)
		{
			case ElementKind.Group:
				this.RenderChildren(element, style, state);
				break;
			case ElementKind.Switch:
				this.RenderSwitch(element, style, state);
				break;
			case ElementKind.Svg:
			case ElementKind.Symbol:
				this.RenderViewport(element, style, state, kind);
				break;
			case ElementKind.Use:
				this.context.Uses.Render(element, style, state);
				break;
			case ElementKind.Shape:
				this.context.Shapes.RenderShape(element, style, state);
				break;
			case ElementKind.Text:
				this.context.Texts.Render(element, style, state);
				break;
			case ElementKind.Image:
				this.context.Images.Render(element, style, state);
				break;
		}
	}

	/// <summary>Renders the child elements in document order.</summary>
	public void RenderChildren(SvgElement element, ComputedStyle style, in RenderState state)
	{
		RenderState childState = state with { OpacityFactor = 1f, UseTarget = null };
		bool newBackground = state.Mode == RenderMode.Paint && BackgroundFrame.StartsNewBackground(element);
		bool background = state.Mode == RenderMode.Paint && (newBackground || state.Background != null);
		IReadOnlyList<SvgNode> children = element.Children;
		for (int i = 0; i < children.Count; i++)
		{
			if (children[i] is SvgElement child)
			{
				RenderState s = background
					? childState with { Background = new BackgroundFrame(element, style, childState, i, newBackground, state.Background) }
					: childState;
				this.Render(child, this.GetStyle(child, style, state), s);
			}
		}
	}

	/// <summary>The style of <paramref name="child"/>: its own, or recomputed with the shadow parent inside a use instance.</summary>
	public ComputedStyle GetStyle(SvgElement child, ComputedStyle parentStyle, in RenderState state)
		=> state.InShadow ? this.context.Services.ComputeStyle(child, parentStyle, this.context.StyleDefaults) : child.Style;

	/// <summary>
	/// The object bounding box of an element in its own user space (without its transform), or null when it has no geometry.
	/// </summary>
	public RectangleF? GetObjectBBox(SvgElement element, ComputedStyle style, in RenderState state)
	{
		var bounds = new BoundsAccumulator();
		RenderState measure = state with
		{
			Mode = RenderMode.ObjectBBox,
			Surface = null,
			Bounds = bounds,
			Transform = Matrix3x2.Identity,
			OpacityFactor = 1f,
		};

		this.RenderContent(element, style, measure, Classify(element));
		return bounds.IsEmpty ? null : bounds.Bounds;
	}

	/// <summary>
	/// A conservative bounding box, in the pixels of <paramref name="state"/>, of what the element's content paints
	/// (the element's transform is already in <paramref name="state"/>, its own effects are not applied).
	/// </summary>
	public RectangleF? MeasureContent(SvgElement element, ComputedStyle style, in RenderState state, ElementKind kind)
	{
		var bounds = new BoundsAccumulator();
		RenderState measure = state with { Mode = RenderMode.DeviceBounds, Surface = null, Bounds = bounds };
		this.RenderContent(element, style, measure, kind);
		return bounds.IsEmpty ? null : bounds.Bounds;
	}

	/// <summary>The element's transform attribute combined with transform-origin (SVG 2).</summary>
	private Matrix3x2 GetLocalTransform(SvgElement element, ComputedStyle style, in RenderState state)
	{
		if (!element.HasAttribute("transform"))
		{
			return Matrix3x2.Identity;
		}

		Matrix3x2 matrix = this.context.GetTransform(element);
		(SvgLength ox, SvgLength oy) = style.TransformOrigin;
		if (ox.Value == 0 && oy.Value == 0)
		{
			return matrix;
		}

		// transform-box defaults to view-box for SVG elements: percentages refer to the viewport.
		SvgLengthContext lengths = this.context.Lengths(state, style);
		float x = this.context.Resolve(ox, lengths, SvgLengthAxis.Horizontal);
		float y = this.context.Resolve(oy, lengths, SvgLengthAxis.Vertical);
		return Matrix3x2.CreateTranslation(-x, -y) * matrix * Matrix3x2.CreateTranslation(x, y);
	}

	private void RenderSwitch(SvgElement element, ComputedStyle style, in RenderState state)
	{
		IReadOnlyList<SvgNode> children = element.Children;
		for (int i = 0; i < children.Count; i++)
		{
			if (children[i] is SvgElement child && Classify(child) is not ElementKind.None and not ElementKind.Symbol
				&& ConditionalProcessing.Evaluate(child, this.context.Languages))
			{
				this.Render(child, this.GetStyle(child, style, state), state with { OpacityFactor = 1f, UseTarget = null });
				return;
			}
		}
	}

	/// <summary>
	/// Renders an element that establishes a viewport (svg, or a symbol instanced by use): x/y/width/height,
	/// viewBox + preserveAspectRatio, overflow / clip clipping, and the new viewport for percentages.
	/// </summary>
	private void RenderViewport(SvgElement element, ComputedStyle style, in RenderState state, ElementKind kind)
	{
		bool isRoot = ReferenceEquals(element, state.DocumentRoot);
		RectangleF? viewBox = this.context.Services.ParseViewBox(element.GetAttribute("viewBox"));
		SvgPreserveAspectRatio par = this.context.Services.ParsePreserveAspectRatio(element.GetAttribute("preserveAspectRatio"));
		RectangleF viewport;
		bool clip;

		if (isRoot)
		{
			viewport = state.DocumentViewport;
			if (state.DocumentPreserveAspectRatio is { } overridePar)
			{
				// An SVG referenced by <image>: the image's preserveAspectRatio wins (SVG 2 §12.3).
				par = overridePar;
			}

			// Without a viewBox, a document rendered through the API at another size has its absolute intrinsic size
			// mapped to the viewport (a synthesized viewBox). Percentage sizes have no intrinsic dimensions: the content
			// just fills the viewport. An SVG referenced by <image> is not scaled either (SVG 1.1 §5.7, W3C
			// struct-image-18): its root is placed unscaled into the image viewport, which clips it.
			SizeF intrinsic = element.Document.IntrinsicSize;
			if (viewBox == null && state.DocumentPreserveAspectRatio == null && element.Document.HasDefiniteSize && intrinsic.Width > 0 && intrinsic.Height > 0
				&& (Math.Abs(intrinsic.Width - viewport.Width) > 1e-3f || Math.Abs(intrinsic.Height - viewport.Height) > 1e-3f))
			{
				viewBox = new RectangleF(0, 0, intrinsic.Width, intrinsic.Height);
			}

			clip = true;
		}
		else
		{
			SvgLengthContext lengths = this.context.Lengths(state, style);
			float x = this.context.GetLength(element, "x", lengths, SvgLengthAxis.Horizontal, 0f);
			float y = this.context.GetLength(element, "y", lengths, SvgLengthAxis.Vertical, 0f);
			float width = this.GetSize(element, "width", lengths, SvgLengthAxis.Horizontal, state.ViewportWidth);
			float height = this.GetSize(element, "height", lengths, SvgLengthAxis.Vertical, state.ViewportHeight);
			if (ReferenceEquals(element, state.UseTarget))
			{
				if (!float.IsNaN(state.UseWidth))
				{
					width = state.UseWidth;
				}

				if (!float.IsNaN(state.UseHeight))
				{
					height = state.UseHeight;
				}
			}

			viewport = new RectangleF(x, y, width, height);
			clip = style.Overflow != SvgOverflow.Visible;
		}

		if (!(viewport.Width > 0) || !(viewport.Height > 0))
		{
			// Zero disables rendering; negative is an error (also not rendered).
			return;
		}

		Matrix3x2 contentTransform = viewBox is { } vb
			? this.context.Services.ViewBoxTransform(par, vb, viewport)
			: Matrix3x2.CreateTranslation(viewport.X, viewport.Y);
		float viewportWidth = viewBox?.Width ?? viewport.Width;
		float viewportHeight = viewBox?.Height ?? viewport.Height;

		RenderState outer = state with { DocumentRoot = isRoot ? null : state.DocumentRoot, UseTarget = null };
		ElementRenderer self = this;
		void Content(RenderState s)
		{
			RenderState inner = s with
			{
				Transform = contentTransform * s.Transform,
				ViewportWidth = viewportWidth,
				ViewportHeight = viewportHeight,
			};

			if (!MatrixMath.IsDegenerate(inner.Transform))
			{
				self.RenderChildren(element, style, inner);
			}
		}

		if (clip && !(state.Mode == RenderMode.ObjectBBox))
		{
			RectangleF clipRect = isRoot ? viewport : ApplyClipProperty(style, viewport);
			this.context.Layers.ClipToRect(clipRect, outer, Content);
		}
		else
		{
			Content(outer);
		}
	}

	/// <summary>Reads width/height of a viewport element: "auto" or absent → <paramref name="fallback"/> (100%).</summary>
	private float GetSize(SvgElement element, string name, in SvgLengthContext lengths, SvgLengthAxis axis, float fallback)
	{
		string? text = element.GetAttribute(name);
		if (text == null || text.Trim() == "auto")
		{
			return fallback;
		}

		return this.context.GetLength(element, name, lengths, axis, fallback);
	}

	/// <summary>
	/// Applies the <c>clip</c> property: rect(top, right, bottom, left) as offsets from the viewport's top-left corner,
	/// "auto" (NaN) being the viewport edge. <see cref="ComputedStyle.ClipRect"/> stores the values as written:
	/// X = top, Y = right, Width = bottom, Height = left.
	/// </summary>
	private static RectangleF ApplyClipProperty(ComputedStyle style, RectangleF viewport)
	{
		if (style.ClipRect is not { } clip)
		{
			return viewport;
		}

		float top = float.IsNaN(clip.X) ? 0f : clip.X;
		float right = float.IsNaN(clip.Y) ? viewport.Width : clip.Y;
		float bottom = float.IsNaN(clip.Width) ? viewport.Height : clip.Width;
		float left = float.IsNaN(clip.Height) ? 0f : clip.Height;
		return RectangleF.FromLTRB(viewport.X + left, viewport.Y + top, viewport.X + Math.Max(left, right), viewport.Y + Math.Max(top, bottom));
	}
}
