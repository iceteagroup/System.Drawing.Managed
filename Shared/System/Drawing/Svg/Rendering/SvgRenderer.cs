// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Svg.Dom;

namespace System.Drawing.Svg.Rendering;

/// <summary>
/// Renders a loaded document onto a <see cref="Graphics"/>.
/// </summary>
/// <remarks>
/// <para>
/// Structure: <see cref="RenderContext"/> holds the per-render state and the modules —
/// <see cref="ElementRenderer"/> (traversal, viewports, switch), <see cref="UseInstantiator"/>,
/// <see cref="ShapePainter"/> (fill / stroke / paint servers), <see cref="MarkerRenderer"/>,
/// <see cref="TextPainter"/>, <see cref="ImageRenderer"/>, <see cref="LayerCompositor"/> (filter, clip, mask, opacity
/// through offscreen layers) and <see cref="ClipMaskBuilder"/>. Other pipeline stages are reached through
/// <see cref="SvgRenderServices"/>.
/// </para>
/// <para>
/// Coordinates: every draw sets the target's world transform to the full user → device matrix (the caller's
/// transform included), so clip and layer bounds are computed in device pixels.
/// </para>
/// </remarks>
internal static class SvgRenderer
{
	/// <summary>
	/// Renders <paramref name="document"/> into <paramref name="viewport"/> (world coordinates of
	/// <paramref name="graphics"/>). The graphics state (transform, clip, settings) is restored afterwards.
	/// Must be thread-safe for concurrent renders of the same document (no mutation of the model).
	/// </summary>
	public static SvgRenderResult Render(SvgDocumentModel document, Graphics graphics, RectangleF viewport, SvgRenderOptions options)
		=> Render(document, graphics, viewport, options, SvgRenderServices.Default);

	/// <summary>
	/// Renders one element of <paramref name="document"/> (and what it refers to) in the user space of the document's
	/// root mapped by the world transform of <paramref name="graphics"/>, without the root's viewport mapping: the glyphs
	/// of an OpenType <c>SVG</c> table, each an element of a document that may hold many. <paramref name="viewport"/>
	/// (user units) resolves percentages.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="element">The element to render.</param>
	/// <param name="graphics">The target.</param>
	/// <param name="viewport">The viewport for percentages, in user units.</param>
	/// <param name="options">The render options.</param>
	/// <returns>The render result.</returns>
	internal static SvgRenderResult RenderElement(SvgDocumentModel document, SvgElement element, Graphics graphics, RectangleF viewport, SvgRenderOptions options)
	{
		var context = new RenderContext(document, options, SvgRenderServices.Default) { RootViewport = viewport };
		SvgElement? root = document.Root;
		if (root == null || !(viewport.Width > 0) || !(viewport.Height > 0))
		{
			return new SvgRenderResult(context.Warnings);
		}

		CompositingMode compositingMode = graphics.CompositingMode;
		SmoothingMode smoothingMode = graphics.SmoothingMode;
		InterpolationMode interpolationMode = graphics.InterpolationMode;
		GraphicsState saved = graphics.Save();
		try
		{
			Matrix3x2 world;
			using (Matrix m = graphics.Transform)
			{
				world = MatrixMath.FromGdi(m);
			}

			graphics.ResetTransform();

			// The visible clip: the clip within the target (an unclipped graphics has an unbounded clip).
			Rectangle visible = MatrixMath.RoundOut(graphics.VisibleClipBounds);
			if (visible.IsEmpty || (long)visible.Width * visible.Height > context.Limits.MaxPixels)
			{
				return new SvgRenderResult(context.Warnings);
			}

			graphics.CompositingMode = CompositingMode.SourceOver;
			var state = new RenderState
			{
				Mode = RenderMode.Paint,
				Surface = new RenderSurface(graphics),
				Transform = world,
				ClipBounds = visible,
				ViewportWidth = viewport.Width,
				ViewportHeight = viewport.Height,
				OpacityFactor = 1f,
				UseWidth = float.NaN,
				UseHeight = float.NaN,
				DocumentRoot = root,
				DocumentViewport = viewport,
			};

			if (context.Enter(element))
			{
				try
				{
					context.Elements.Render(element, element.Style, state);
				}
				finally
				{
					context.Exit(element);
				}
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException and not OperationCanceledException)
		{
			context.Warn(SvgWarningKind.Unsupported, "Rendering stopped: " + ex.GetType().Name + ": " + ex.Message);
		}
		finally
		{
			context.Images.Dispose();
			graphics.Restore(saved);
			graphics.CompositingMode = compositingMode;
			graphics.SmoothingMode = smoothingMode;
			graphics.InterpolationMode = interpolationMode;
		}

		return new SvgRenderResult(context.Warnings);
	}

	/// <summary>Renders with explicit pipeline services (the test seam).</summary>
	internal static SvgRenderResult Render(SvgDocumentModel document, Graphics graphics, RectangleF viewport, SvgRenderOptions options, SvgRenderServices services)
	{
		var context = new RenderContext(document, options, services) { RootViewport = viewport };
		SvgElement? root = document.Root;
		if (root == null || !(viewport.Width > 0) || !(viewport.Height > 0))
		{
			return new SvgRenderResult(context.Warnings);
		}

		CompositingMode compositingMode = graphics.CompositingMode;
		SmoothingMode smoothingMode = graphics.SmoothingMode;
		InterpolationMode interpolationMode = graphics.InterpolationMode;
		GraphicsState saved = graphics.Save();
		try
		{
			Matrix3x2 world;
			using (Matrix m = graphics.Transform)
			{
				world = MatrixMath.FromGdi(m);
			}

			graphics.ResetTransform();
			RectangleF clip = graphics.ClipBounds;
			Rectangle device = MatrixMath.RoundOut(MatrixMath.TransformBounds(viewport, world));
			Rectangle visible = MatrixMath.Intersect(device, MatrixMath.RoundOut(clip));
			if (visible.IsEmpty)
			{
				return new SvgRenderResult(context.Warnings);
			}

			if ((long)visible.Width * visible.Height > context.Limits.MaxPixels)
			{
				context.Warn(SvgWarningKind.LimitExceeded, "The output area exceeds MaxPixels; nothing was rendered.");
				return new SvgRenderResult(context.Warnings);
			}

			graphics.CompositingMode = CompositingMode.SourceOver;
			var state = new RenderState
			{
				Mode = RenderMode.Paint,
				Surface = new RenderSurface(graphics),
				Transform = world,
				ClipBounds = visible,
				ViewportWidth = viewport.Width,
				ViewportHeight = viewport.Height,
				OpacityFactor = 1f,
				UseWidth = float.NaN,
				UseHeight = float.NaN,
				DocumentRoot = root,
				DocumentViewport = viewport,
			};

			if (context.Enter(root))
			{
				try
				{
					context.Elements.Render(root, root.Style, state);
				}
				finally
				{
					context.Exit(root);
				}
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException and not OperationCanceledException)
		{
			context.Warn(SvgWarningKind.Unsupported, "Rendering stopped: " + ex.GetType().Name + ": " + ex.Message);
		}
		finally
		{
			context.Images.Dispose();
			graphics.Restore(saved);
			graphics.CompositingMode = compositingMode;
			graphics.SmoothingMode = smoothingMode;
			graphics.InterpolationMode = interpolationMode;
		}

		return new SvgRenderResult(context.Warnings);
	}
}
