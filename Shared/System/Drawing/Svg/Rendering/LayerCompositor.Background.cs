// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Rendering;

/// <summary>
/// The place of an element in its parent container while rendering inside an <c>enable-background: new</c> scope
/// (SVG 1.1 §15.13): the container, the state its children are rendered with, and the index of the child being
/// rendered. The chain of frames up to the nearest container with <c>enable-background: new</c> says what the
/// accumulated background image contains when the child is reached: the children before it, in every container of
/// the chain.
/// </summary>
/// <param name="Container">The container element.</param>
/// <param name="ContainerStyle">The container's computed style (the parent style of its children).</param>
/// <param name="ChildState">The state the container's children are rendered with.</param>
/// <param name="Index">The index, in <see cref="SvgElement.Children"/> of the container, of the child being rendered.</param>
/// <param name="IsNew">Whether the container has <c>enable-background: new</c> (the background starts empty there).</param>
/// <param name="Parent">The frame of the container in its own parent, or null.</param>
internal sealed record BackgroundFrame(SvgElement Container, ComputedStyle ContainerStyle, RenderState ChildState, int Index, bool IsNew, BackgroundFrame? Parent)
{
	/// <summary>
	/// Returns true when the element's <c>enable-background</c> property is <c>new</c> (optionally followed by the
	/// x y width height of the background region, which is not used).
	/// </summary>
	public static bool StartsNewBackground(SvgElement element)
	{
		if (!element.Specified.TryGetValue("enable-background", out string? value))
		{
			return false;
		}

		string text = value.Trim();
		return text.Length >= 3
			&& string.Compare(text, 0, "new", 0, 3, StringComparison.OrdinalIgnoreCase) == 0
			&& (text.Length == 3 || char.IsWhiteSpace(text[3]));
	}
}

/// <summary>The inputs of filter primitives that come from outside the filtered element: BackgroundImage, FillPaint, StrokePaint.</summary>
internal sealed partial class LayerCompositor
{
	/// <summary>How deep BackgroundImage computations may nest (a sibling re-rendered for a background may need its own background).</summary>
	private const int MaxBackgroundDepth = 2;

	private int backgroundDepth;

	/// <summary>
	/// Renders the SVG 1.1 BackgroundImage of an element over a layer: the content of the nearest ancestor with
	/// <c>enable-background: new</c> that comes before the element, re-rendered without the effects (opacity, filter,
	/// clipping, masking) of the containers between that ancestor and the element. Returns null when no ancestor
	/// starts a new background (the input is then transparent black).
	/// </summary>
	/// <param name="state">The element's state (its user space on the surface it is composited onto).</param>
	/// <param name="bounds">The layer, in the pixels of <paramref name="state"/>'s surface.</param>
	public SvgPixelBuffer? RenderBackground(in RenderState state, Rectangle bounds)
	{
		var frames = new List<BackgroundFrame>();
		for (BackgroundFrame? frame = state.Background; frame != null; frame = frame.Parent)
		{
			frames.Add(frame);
			if (frame.IsNew)
			{
				break;
			}
		}

		if (frames.Count == 0 || !frames[frames.Count - 1].IsNew || bounds.Width <= 0 || bounds.Height <= 0)
		{
			return null;
		}

		if (this.backgroundDepth >= MaxBackgroundDepth)
		{
			this.context.NoteStackRejection();
			this.context.Warn(SvgWarningKind.LimitExceeded, "BackgroundImage is nested too deeply; it was treated as transparent.", frames[0].Container);
			return null;
		}

		this.backgroundDepth++;
		try
		{
			return this.RenderToBuffer(bounds, state, layer =>
			{
				for (int k = frames.Count - 1; k >= 0; k--)
				{
					BackgroundFrame frame = frames[k];
					RenderState childState = frame.ChildState;
					Matrix3x2 shift = Matrix3x2.CreateTranslation(
						childState.SurfaceOffset.X - layer.SurfaceOffset.X,
						childState.SurfaceOffset.Y - layer.SurfaceOffset.Y);
					RenderState s = childState with
					{
						Mode = RenderMode.Paint,
						Surface = layer.Surface,
						Bounds = null,
						Transform = childState.Transform * shift,
						ClipBounds = layer.ClipBounds,
						SurfaceOffset = layer.SurfaceOffset,
					};

					IReadOnlyList<SvgNode> children = frame.Container.Children;
					for (int i = 0; i < frame.Index && i < children.Count; i++)
					{
						if (children[i] is SvgElement child)
						{
							RenderState sibling = s with { Background = new BackgroundFrame(frame.Container, frame.ContainerStyle, s, i, frame.IsNew, frame.Parent) };
							this.context.Elements.Render(child, this.context.Elements.GetStyle(child, frame.ContainerStyle, s), sibling);
						}
					}
				}
			});
		}
		finally
		{
			this.backgroundDepth--;
		}
	}

	/// <summary>
	/// Renders the FillPaint or StrokePaint filter input over a layer: an infinite plane painted with the element's
	/// fill or stroke paint (color or paint server, with fill-opacity / stroke-opacity). Returns null for "none".
	/// </summary>
	/// <param name="element">The filtered element.</param>
	/// <param name="style">Its style.</param>
	/// <param name="state">The element's state (its user space on the surface it is composited onto).</param>
	/// <param name="bounds">The layer, in the pixels of <paramref name="state"/>'s surface.</param>
	/// <param name="bbox">The element's bounding box (for objectBoundingBox paint servers).</param>
	/// <param name="stroke">True for StrokePaint.</param>
	public SvgPixelBuffer? RenderFilterPaint(SvgElement element, ComputedStyle style, in RenderState state, Rectangle bounds, RectangleF? bbox, bool stroke)
	{
		if (bounds.Width <= 0 || bounds.Height <= 0)
		{
			return null;
		}

		SvgPaint paint = stroke ? style.Stroke : style.Fill;
		float opacity = stroke ? style.StrokeOpacity : style.FillOpacity;
		if (paint.Kind == SvgPaintKind.None || !(opacity > 0f))
		{
			return null;
		}

		RectangleF box = bbox ?? RectangleF.Empty;
		ShapePainter shapes = this.context.Shapes;
		return this.RenderToBuffer(bounds, state, layer =>
		{
			ResolvedPaint resolved = shapes.ResolvePaint(paint, element, opacity, layer, box, isFill: !stroke);
			RenderSurface surface = layer.Surface!;
			var all = new Rectangle(0, 0, bounds.Width, bounds.Height);
			switch (resolved.Kind)
			{
				case ResolvedPaintKind.Solid:
				{
					surface.SetPixelSpace();
					using var brush = new SolidBrush(resolved.Color);
					surface.Graphics.FillRectangle(brush, all);
					break;
				}

				case ResolvedPaintKind.Server:
					shapes.PaintWithServer(resolved, element, style, layer, new RectangleF(all.X, all.Y, all.Width, all.Height), (s, transform) =>
					{
						// The coverage is the whole layer (the plane is infinite).
						s.SetPixelSpace();
						using var white = new SolidBrush(Color.White);
						s.Graphics.FillRectangle(white, new Rectangle(-2, -2, all.Width + 4, all.Height + 4));
					});
					break;
			}
		});
	}
}
