// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Rendering;

/// <summary>
/// Applies an element's effects (filter, clip-path, mask, group opacity) in that order (SVG 1.1 §14, Filter Effects),
/// rendering through offscreen layers at device resolution when needed, and compositing them back.
/// </summary>
internal sealed partial class LayerCompositor
{
	private const float NearInteger = 0.05f;

	private readonly RenderContext context;

	public LayerCompositor(RenderContext context)
	{
		this.context = context;
	}

	/// <summary>
	/// Renders an element with its effects. <paramref name="state"/> is in the element's user space (its transform applied).
	/// </summary>
	public void RenderWithEffects(SvgElement element, ComputedStyle style, in RenderState state, ElementKind kind)
	{
		float opacity = style.Opacity;
		if (!(opacity > 0f))
		{
			return;
		}

		SvgElement? filter = this.ResolveEffect(element, style.Filter, "filter", "filter");
		SvgElement? clipPath = this.ResolveEffect(element, style.ClipPath, "clipPath", "clip-path");
		SvgElement? mask = this.ResolveEffect(element, style.Mask, "mask", "mask");

		if (filter == null && clipPath == null && mask == null && opacity >= 1f)
		{
			this.context.Elements.RenderContent(element, style, state, kind);
			return;
		}

		// A clip-path that is one rectangle can be applied as a plain clip on the parent: clipping multiplies the
		// final result, so it commutes with the filter / mask / opacity steps that come before it.
		if (clipPath != null && this.context.ClipMasks.TryGetRectangle(clipPath, element, style, state, out RectangleF clipRect))
		{
			this.RenderClippedToRect(clipRect, element, style, state, kind, opacity, filter, mask);
			return;
		}

		this.RenderLayered(element, style, state, kind, opacity, filter, clipPath, mask);
	}

	/// <summary>
	/// Renders an element whose clip-path is one rectangle (see <see cref="RenderWithEffects"/>). A method of its own,
	/// so that the closure is only allocated for such elements, not for every element that RenderWithEffects sees.
	/// </summary>
	private void RenderClippedToRect(RectangleF clipRect, SvgElement element, ComputedStyle style, in RenderState state, ElementKind kind, float opacity, SvgElement? filter, SvgElement? mask)
		=> this.ClipToRect(clipRect, state, s => this.RenderLayered(element, style, s, kind, opacity, filter, null, mask));

	/// <summary>
	/// Measures an element with its effects (DeviceBounds mode): the filter region replaces the content bounds.
	/// </summary>
	public void MeasureWithEffects(SvgElement element, ComputedStyle style, in RenderState state, ElementKind kind)
	{
		if (!(style.Opacity > 0f))
		{
			return;
		}

		SvgElement? filter = this.ResolveEffect(element, style.Filter, "filter", null);
		if (filter != null)
		{
			RectangleF? bbox = this.context.Elements.GetObjectBBox(element, style, state);
			RectangleF? region = this.GetFilterRegion(filter, element, style, state, bbox);
			if (region is { } r)
			{
				state.Bounds!.Add(MatrixMath.TransformBounds(r, state.Transform));
			}

			return;
		}

		this.context.Elements.RenderContent(element, style, state, kind);
	}

	/// <summary>
	/// Runs <paramref name="content"/> clipped to a rectangle given in the user space of <paramref name="state"/>.
	/// Uses a plain graphics clip when the rectangle is pixel aligned on the device, otherwise an antialiased coverage layer.
	/// </summary>
	public void ClipToRect(RectangleF rect, in RenderState state, Action<RenderState> content)
	{
		switch (state.Mode)
		{
			case RenderMode.ObjectBBox:
			case RenderMode.Clip:
				content(state);
				return;
			case RenderMode.DeviceBounds:
			{
				var inner = new BoundsAccumulator();
				content(state with { Bounds = inner });
				if (!inner.IsEmpty)
				{
					RectangleF clip = MatrixMath.TransformBounds(rect, state.Transform);
					RectangleF result = RectangleF.Intersect(inner.Bounds, clip);
					if (result.Width >= 0 && result.Height >= 0 && inner.Bounds.IntersectsWith(clip))
					{
						state.Bounds!.Add(result);
					}
				}

				return;
			}
		}

		if (!(rect.Width > 0) || !(rect.Height > 0))
		{
			return;
		}

		RectangleF device = MatrixMath.TransformBounds(rect, state.Transform);
		if (MatrixMath.IsAxisAligned(state.Transform) && IsNearInteger(device))
		{
			var pixels = Rectangle.FromLTRB((int)Math.Round(device.Left), (int)Math.Round(device.Top), (int)Math.Round(device.Right), (int)Math.Round(device.Bottom));
			Rectangle visible = MatrixMath.Intersect(pixels, state.ClipBounds);
			if (visible.IsEmpty)
			{
				return;
			}

			Graphics g = state.Surface!.Graphics;
			GraphicsState saved = g.Save();
			try
			{
				g.ResetTransform();
				g.IntersectClip(visible);
				content(state with { ClipBounds = visible });
			}
			finally
			{
				g.Restore(saved);
			}

			return;
		}

		// Rotated / skewed / fractional: render into a layer and multiply with the rectangle's coverage.
		Rectangle bounds = MatrixMath.Intersect(MatrixMath.RoundOut(device), state.ClipBounds);
		if (bounds.IsEmpty || !this.CheckLayerSize(bounds, null))
		{
			return;
		}

		using SvgLayer layer = this.RenderToLayer(bounds, state, content);
		float[] coverage = this.context.ClipMasks.RenderCoverage(bounds, state.Transform, (surface, transform) =>
		{
			using GraphicsPath path = new GraphicsPath();
			path.AddRectangle(rect);
			surface.SetTransform(transform);
			surface.SetAntialias(true);
			using var white = new SolidBrush(Color.White);
			surface.Graphics.FillPath(white, path);
		});

		layer.Multiply(coverage);
		SvgArrays.ReturnExact(coverage);
		layer.Composite(state.Surface!, bounds);
	}

	/// <summary>
	/// Renders <paramref name="content"/> into a new layer covering <paramref name="bounds"/> and returns its pixels as
	/// a premultiplied float buffer (for filters and other float consumers).
	/// </summary>
	public SvgPixelBuffer? RenderToBuffer(Rectangle bounds, in RenderState state, Action<RenderState> content)
	{
		using SvgLayer layer = this.RenderToLayer(bounds, state, content);
		return layer.ToBuffer();
	}

	/// <summary>
	/// Renders <paramref name="content"/> into a new layer covering <paramref name="bounds"/> (pixels of <paramref name="state"/>'s surface)
	/// and returns its premultiplied pixels. The layer's graphics is disposed before its pixels are read.
	/// </summary>
	public SvgLayer RenderToLayer(Rectangle bounds, in RenderState state, Action<RenderState> content)
	{
		var layer = new SvgLayer(bounds.Width, bounds.Height);
		using (Graphics graphics = Graphics.FromImage(layer.Bitmap))
		{
			var surface = new RenderSurface(graphics);
			RenderState layerState = state with
			{
				Mode = RenderMode.Paint,
				Surface = surface,
				Bounds = null,
				Transform = state.Transform * Matrix3x2.CreateTranslation(-bounds.X, -bounds.Y),
				ClipBounds = new Rectangle(0, 0, bounds.Width, bounds.Height),
				SurfaceOffset = new Point(state.SurfaceOffset.X + bounds.X, state.SurfaceOffset.Y + bounds.Y),
			};

			content(layerState);
		}

		return layer;
	}

	/// <summary>Returns true when a layer of this size is allowed; otherwise warns.</summary>
	public bool CheckLayerSize(Rectangle bounds, SvgElement? element)
	{
		long pixels = (long)bounds.Width * bounds.Height;
		if (pixels <= 0)
		{
			return false;
		}

		if (pixels > this.context.Limits.MaxPixels)
		{
			this.context.Warn(SvgWarningKind.LimitExceeded, $"An offscreen layer of {bounds.Width}×{bounds.Height} pixels exceeds MaxPixels; the content was skipped.", element);
			return false;
		}

		return this.context.CountLayerPixels(pixels, element);
	}

	/// <summary>Draws a premultiplied buffer onto a surface at a pixel position (source-over, honouring the surface clip).</summary>
	public static void Composite(RenderSurface surface, SvgPixelBuffer buffer, Rectangle at)
	{
		if (buffer.Width == 0 || buffer.Height == 0)
		{
			return;
		}

		using SvgLayer layer = SvgLayer.FromBuffer(buffer);
		layer.Composite(surface, at);
	}

	/// <summary>Multiplies every channel of a premultiplied buffer by a coverage (one float per pixel).</summary>
	public static void MultiplyByCoverage(SvgPixelBuffer buffer, float[] coverage)
	{
		float[] data = buffer.Data;
		int count = Math.Min(coverage.Length, buffer.Width * buffer.Height);
		for (int i = 0, o = 0; i < count; i++, o += 4)
		{
			float c = coverage[i];
			if (c >= 1f)
			{
				continue;
			}

			data[o] *= c;
			data[o + 1] *= c;
			data[o + 2] *= c;
			data[o + 3] *= c;
		}
	}

	/// <summary>Computes the filter region in user space, or null when it is empty (the element is then not rendered).</summary>
	public RectangleF? GetFilterRegion(SvgElement filter, SvgElement element, ComputedStyle style, in RenderState state, RectangleF? bbox)
	{
		SvgFilterContext filterContext = this.CreateFilterContext(new SvgPixelBuffer(0, 0), state.Transform, element, style, state, bbox, Rectangle.Empty);
		RectangleF? region = this.context.Services.GetFilterRegion(filter, filterContext);
		if (region is not { } r || !(r.Width > 0) || !(r.Height > 0))
		{
			return null;
		}

		return r;
	}

	private static bool IsNearInteger(RectangleF rect)
		=> Near(rect.Left) && Near(rect.Top) && Near(rect.Right) && Near(rect.Bottom);

	private static bool Near(float v) => Math.Abs(v - Math.Round(v)) < NearInteger;

	/// <summary>Whether group opacity can be folded into the paint of a single painting operation.</summary>
	private bool CanFoldOpacity(SvgElement element, ComputedStyle style, ElementKind kind)
	{
		if (kind == ElementKind.Image)
		{
			return true;
		}

		if (kind != ElementKind.Shape)
		{
			return false;
		}

		bool fill = style.Fill.Kind != SvgPaintKind.None;
		bool stroke = style.Stroke.Kind != SvgPaintKind.None;
		if (fill && stroke)
		{
			return false;
		}

		bool markable = element.LocalName is "path" or "line" or "polyline" or "polygon";
		return !(markable && (style.MarkerStart != null || style.MarkerMid != null || style.MarkerEnd != null));
	}

	private void RenderLayered(SvgElement element, ComputedStyle style, in RenderState state, ElementKind kind, float opacity, SvgElement? filter, SvgElement? clipPath, SvgElement? mask)
	{
		if (filter == null && clipPath == null && mask == null)
		{
			if (opacity >= 1f)
			{
				this.context.Elements.RenderContent(element, style, state, kind);
				return;
			}

			if (this.CanFoldOpacity(element, style, kind))
			{
				this.context.Elements.RenderContent(element, style, state with { OpacityFactor = state.OpacityFactor * opacity }, kind);
				return;
			}
		}

		if (state.Surface == null)
		{
			return;
		}

		RectangleF? bbox = null;
		bool bboxComputed = false;
		RectangleF? GetBBox(in RenderState s)
		{
			if (!bboxComputed)
			{
				bbox = this.context.Elements.GetObjectBBox(element, style, s);
				bboxComputed = true;
			}

			return bbox;
		}

		Rectangle bounds;
		if (filter != null)
		{
			RectangleF? region = this.GetFilterRegion(filter, element, style, state, GetBBox(state));
			if (region == null)
			{
				return;
			}

			bounds = MatrixMath.RoundOut(MatrixMath.TransformBounds(region.Value, state.Transform));

			// A filter whose result is a local function of its input (blur, offset, colour operations, ...) needs the
			// source only over the visible area plus the distance pixels can travel through the chain.
			SvgFilterContext reachContext = this.CreateFilterContext(new SvgPixelBuffer(0, 0), state.Transform, element, style, state, GetBBox(state), Rectangle.Empty);
			if (SvgFilterEngine.EstimateReach(filter, reachContext) is int reach)
			{
				Rectangle needed = state.ClipBounds;
				needed.Inflate(reach, reach);
				bounds = MatrixMath.Intersect(bounds, needed);
			}

			if ((long)bounds.Width * bounds.Height > this.context.Limits.MaxPixels)
			{
				// Too large: keep only what is visible, plus a margin for blur and offsets.
				Rectangle visible = state.ClipBounds;
				visible.Inflate(256, 256);
				bounds = MatrixMath.Intersect(bounds, visible);
			}
		}
		else
		{
			RectangleF? measured = this.context.Elements.MeasureContent(element, style, state, kind);
			if (measured == null)
			{
				return;
			}

			RectangleF m = measured.Value;
			m.Inflate(1f, 1f);
			bounds = MatrixMath.Intersect(MatrixMath.RoundOut(m), state.ClipBounds);
		}

		if (bounds.IsEmpty || !this.CheckLayerSize(bounds, element))
		{
			return;
		}

		SvgLayer layer = this.RenderToLayer(bounds, state, s => this.context.Elements.RenderContent(element, style, s, kind));
		try
		{
			this.ApplyEffects(ref layer, element, style, state, bounds, opacity, filter, clipPath, mask, GetBBox);
		}
		finally
		{
			layer.Dispose();
		}
	}

	/// <summary>Applies filter, clip-path, mask and opacity to a layer (in that order) and composites it.</summary>
	private void ApplyEffects(ref SvgLayer layer, SvgElement element, ComputedStyle style, in RenderState state, Rectangle bounds, float opacity, SvgElement? filter, SvgElement? clipPath, SvgElement? mask, BBoxGetter getBBox)
	{
		Matrix3x2 layerTransform = state.Transform * Matrix3x2.CreateTranslation(-bounds.X, -bounds.Y);

		if (filter != null)
		{
			if (!this.context.Enter(filter))
			{
				return;
			}

			try
			{
				// The float copy of the layer is made only if a primitive reads SourceGraphic in sRGB; the linearRGB
				// copy comes straight from the layer's bytes.
				SvgLayer source8 = layer;
				SvgPixelBuffer source = SvgPixelBuffer.Lazy(layer.Width, layer.Height, source8.CopyTo);
				SvgFilterContext filterContext = this.CreateFilterContext(source, layerTransform, element, style, state, getBBox(state), bounds) with
				{
					SourceGraphicLinear = source8.ToLinearBuffer,
					SourceAlpha = source8.ToAlphaBuffer,
					AllowLinearOutput = true,
				};
				SvgPixelBuffer? buffer = this.context.Services.ApplyFilter(filter, filterContext);
				if (!ReferenceEquals(buffer, source))
				{
					source.Release();
				}

				if (buffer == null || buffer.Width != bounds.Width || buffer.Height != bounds.Height)
				{
					// An invalid filter disables the element (Filter Effects 1).
					return;
				}

				layer.Dispose();
				layer = SvgLayer.FromBuffer(buffer);
				buffer.Release();
			}
			finally
			{
				this.context.Exit(filter);
			}
		}

		if (clipPath != null)
		{
			float[]? coverage = this.context.ClipMasks.BuildClipCoverage(clipPath, element, style, state, bounds, getBBox(state));
			if (coverage == null)
			{
				return;
			}

			layer.Multiply(coverage);
			SvgArrays.ReturnExact(coverage);
		}

		if (mask != null)
		{
			float[]? coverage = this.context.ClipMasks.BuildMask(mask, element, style, state, bounds, getBBox(state));
			if (coverage == null)
			{
				return;
			}

			layer.Multiply(coverage);
			SvgArrays.ReturnExact(coverage);
		}

		layer.Multiply(opacity);
		layer.Composite(state.Surface!, bounds);
	}

	private delegate RectangleF? BBoxGetter(in RenderState state);

	/// <summary>Creates the filter inputs; <paramref name="bounds"/> is the filter layer in the pixels of <paramref name="state"/>'s surface.</summary>
	private SvgFilterContext CreateFilterContext(SvgPixelBuffer source, Matrix3x2 userToDevice, SvgElement element, ComputedStyle style, in RenderState state, RectangleF? bbox, Rectangle bounds)
	{
		SvgLengthContext lengths = this.context.Lengths(state, style);
		RenderState captured = state;
		return new SvgFilterContext(
			source,
			userToDevice,
			bbox ?? RectangleF.Empty,
			lengths,
			(href, subregion) => this.context.Images.RenderFilterImage(element, href, subregion, null, captured, userToDevice, source.Width, source.Height),
			this.context.Limits.MaxBlurDeviation,
			this.context.Warn)
		{
			RenderImageWithAspectRatio = (href, subregion, preserveAspectRatio) =>
				this.context.Images.RenderFilterImage(element, href, subregion, preserveAspectRatio, captured, userToDevice, source.Width, source.Height),
			RenderBackground = () => this.RenderBackground(captured, bounds),
			RenderPaint = stroke => this.RenderFilterPaint(element, style, captured, bounds, bbox, stroke),
			Tint = this.context.Tint,
		};
	}

	/// <summary>
	/// Resolves a url() effect reference. Broken references and references to the wrong element type are ignored
	/// with a warning (CSS Masking 1, Filter Effects 1: the property behaves as if not specified).
	/// </summary>
	private SvgElement? ResolveEffect(SvgElement element, SvgUrlReference? reference, string localName, string? property)
	{
		if (reference == null)
		{
			return null;
		}

		SvgElement? target = this.context.ResolveReference(element, reference.Url);
		if (target != null && target.Is(localName))
		{
			return target;
		}

		if (property != null)
		{
			this.context.Warn(SvgWarningKind.BrokenReference, $"The {property} reference \"{reference.Url}\" does not point to a <{localName}> element and was ignored.", element);
		}

		return null;
	}
}
