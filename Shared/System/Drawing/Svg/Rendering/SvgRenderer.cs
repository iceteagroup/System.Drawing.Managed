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
		catch (Exception ex) when (ex is not OutOfMemoryException)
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
