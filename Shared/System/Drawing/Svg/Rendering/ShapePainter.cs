// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Geometry;
using System.Drawing.Svg.Paint;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Rendering;

/// <summary>Kinds of <see cref="ResolvedPaint"/>.</summary>
internal enum ResolvedPaintKind : byte
{
	None,
	Solid,
	Server,
}

/// <summary>
/// A paint ready to draw: a solid color (opacity included), or a paint server with the geometry it is evaluated in.
/// </summary>
/// <param name="Kind">The kind.</param>
/// <param name="Color">The color (Solid), opacity included.</param>
/// <param name="Server">The paint server element (Server).</param>
/// <param name="Opacity">The opacity to apply to the server's paint.</param>
/// <param name="ObjectBoundingBox">The bounding box the server is evaluated against (the painted element's, or the context element's).</param>
/// <param name="ServerToCurrent">Maps the server's user space to the current user space (identity except for context paint).</param>
internal readonly record struct ResolvedPaint(ResolvedPaintKind Kind, Color Color, SvgElement? Server, float Opacity, RectangleF ObjectBoundingBox, Matrix3x2 ServerToCurrent)
{
	public static readonly ResolvedPaint None = new(ResolvedPaintKind.None, Color.Empty, null, 0f, RectangleF.Empty, Matrix3x2.Identity);
}

/// <summary>
/// Paints geometry: fill and stroke in paint-order, solid colors directly through <see cref="Graphics"/>, paint
/// servers through coverage, strokes through SDM <see cref="Pen"/> (caps, joins, miter limit, dashes, pathLength,
/// non-scaling stroke), zero-length subpath caps, and markers.
/// </summary>
internal sealed class ShapePainter
{
	/// <summary>The content renderer of gradients, which never render content (no closure per painted element).</summary>
	private static readonly Func<SvgElement, Matrix3x2, Size, SvgPixelBuffer?> NoContent = static (_, _, _) => null;

	/// <summary>The most pattern tiles kept for reuse by one render.</summary>
	private const int MaxCachedTiles = 16;

	/// <summary>The most pixels kept in cached pattern tiles (the largest single tile).</summary>
	private const int MaxCachedTilePixels = SvgPattern.MaxTilePixels;

	[ThreadStatic]
	private static bool tileCacheDisabled;

	private readonly RenderContext context;
	private readonly Dictionary<TileKey, SvgPixelBuffer> tileCache = new();
	private long cachedTilePixels;

	public ShapePainter(RenderContext context)
	{
		this.context = context;
	}

	/// <summary>
	/// Gets or sets a value indicating whether the renders of the current thread skip the pattern tile cache (a test switch,
	/// to compare a cached render with an uncached one). <see langword="false"/> in production.
	/// </summary>
	internal static bool TileCacheDisabled
	{
		get => tileCacheDisabled;
		set => tileCacheDisabled = value;
	}

	/// <summary>Whether the element can carry markers (SVG 1.1 §11.6: path, line, polyline, polygon).</summary>
	public static bool IsMarkable(SvgElement element) => element.LocalName is "path" or "line" or "polyline" or "polygon";

	/// <summary>Renders (or measures) a basic shape or path.</summary>
	public void RenderShape(SvgElement element, ComputedStyle style, in RenderState state)
	{
		SvgLengthContext lengths = this.context.Lengths(state, style);
		SvgPath? path = this.context.BuildShape(element, lengths, out bool rented);
		if (path == null)
		{
			return;
		}

		try
		{
			if (!path.IsEmpty)
			{
				this.RenderShape(element, style, state, lengths, path);
			}
		}
		finally
		{
			if (rented)
			{
				this.context.ReturnPath(path);
			}
		}
	}

	/// <summary>Renders (or measures) the geometry of a basic shape or path.</summary>
	private void RenderShape(SvgElement element, ComputedStyle style, in RenderState state, in SvgLengthContext lengths, SvgPath path)
	{
		bool visible = style.Visibility == SvgVisibility.Visible;
		switch (state.Mode)
		{
			case RenderMode.ObjectBBox:
				state.Bounds!.Add(this.context.Services.GetPathBounds(path, state.Transform));
				return;
			case RenderMode.Clip:
				if (visible)
				{
					this.FillCoverage(path, style.ClipRule, state.Surface!, state.Transform, style.ShapeAntialias);
				}

				return;
			case RenderMode.DeviceBounds:
				if (visible)
				{
					this.MeasureGeometry(path, style, state, lengths);
				}

				if (IsMarkable(element))
				{
					this.context.Markers.Render(element, style, path, state, lengths);
				}

				return;
		}

		RectangleF bbox = this.context.Services.GetPathBounds(path, null);
		bool markers = IsMarkable(element) && (style.MarkerStart != null || style.MarkerMid != null || style.MarkerEnd != null);
		foreach (PaintStep step in GetPaintSteps(style.PaintOrder))
		{
			switch (step)
			{
				case PaintStep.Fill:
					if (visible)
					{
						this.PaintFill(path, element, style, state, bbox);
					}

					break;
				case PaintStep.Stroke:
					if (visible)
					{
						this.PaintStroke(path, element, style, state, bbox, lengths);
					}

					break;
				case PaintStep.Markers:
					if (markers)
					{
						this.context.Markers.Render(element, style, path, state, lengths);
					}

					break;
			}
		}
	}

	/// <summary>Fills <paramref name="path"/> with the element's fill.</summary>
	public void PaintFill(SvgPath path, SvgElement element, ComputedStyle style, in RenderState state, RectangleF bbox)
	{
		ResolvedPaint paint = this.ResolvePaint(style.Fill, element, style.FillOpacity * state.OpacityFactor, state, bbox, isFill: true);
		if (paint.Kind == ResolvedPaintKind.None)
		{
			return;
		}

		FillMode mode = style.FillRule == SvgFillRule.EvenOdd ? FillMode.Alternate : FillMode.Winding;
		RenderSurface surface = state.Surface!;
		bool antialias = this.Antialias(style);
		// Straight to the engine: no GraphicsPath, brush or matrix per element (see EngineDrawing).
		SvgPath fillPath = FlattenForDevice(path, state.Transform);
		if (paint.Kind == ResolvedPaintKind.Solid)
		{
			surface.SetTransform(state.Transform);
			surface.SetAntialias(antialias);
			this.context.Engine.Fill(surface.Graphics, paint.Color, fillPath, mode);
			return;
		}

		// Gradients and patterns are engine paint sources: no coverage layer.
		using (Brush? serverBrush = this.CreateServerBrush(paint, style, state, state.Transform, fillPath, 0f))
		{
			if (serverBrush != null)
			{
				surface.SetTransform(state.Transform);
				surface.SetAntialias(antialias);
				this.context.Engine.Fill(surface.Graphics, serverBrush, fillPath, mode);
			}

			return;
		}
	}

	/// <summary>Strokes <paramref name="path"/> with the element's stroke.</summary>
	public void PaintStroke(SvgPath path, SvgElement element, ComputedStyle style, in RenderState state, RectangleF bbox, in SvgLengthContext lengths)
	{
		float width = this.context.Resolve(style.StrokeWidth, lengths, SvgLengthAxis.Other);
		if (!(width > 0f) || style.Stroke.Kind == SvgPaintKind.None)
		{
			return;
		}

		ResolvedPaint paint = this.ResolvePaint(style.Stroke, element, style.StrokeOpacity * state.OpacityFactor, state, bbox, isFill: false);
		if (paint.Kind == ResolvedPaintKind.None)
		{
			return;
		}

		// non-scaling-stroke: the stroke is computed in the host (surface pixel) space.
		bool nonScaling = style.VectorEffect == SvgVectorEffect.NonScalingStroke;
		SvgPath strokePath = nonScaling ? this.context.Services.TransformPath(path, state.Transform) : path;
		Matrix3x2 strokeTransform = nonScaling ? Matrix3x2.Identity : state.Transform;

		// Strokes thinner than a device pixel are drawn one pixel wide with proportional coverage (as browsers do).
		// SDM, like GDI+, draws any pen thinner than a device pixel as a full-intensity hairline.
		float deviceScale = nonScaling ? 1f : MatrixMath.MeanScale(state.Transform);
		if (width * deviceScale < 1f && deviceScale > 0f && this.Antialias(style))
		{
			float factor = width * deviceScale;
			width = 1f / deviceScale;
			if (paint.Kind == ResolvedPaintKind.Solid)
			{
				int alpha = (int)Math.Round(paint.Color.A * factor);
				if (alpha <= 0)
				{
					return;
				}

				paint = paint with { Color = Color.FromArgb(alpha, paint.Color.R, paint.Color.G, paint.Color.B) };
			}
			else
			{
				paint = paint with { Opacity = paint.Opacity * factor };
			}
		}

		float[]? dashes = this.GetDashes(element, style, lengths, path, out float dashOffset);
		SvgPath? dots = GetZeroLengthCaps(strokePath, width, style.StrokeLineCap);

		SvgPath drawPath;
		if (dashes != null && style.StrokeLineCap == SvgLineCap.Square && CountDashes(strokePath, dashes) <= MaxSplitDashes)
		{
			// GDI+ has no square dash cap: cut the dashes here and give each one the square line caps.
			drawPath = SplitDashes(FlattenCurves(strokePath, MatrixMath.MaxScale(strokeTransform)), dashes, dashOffset, width);
			dashes = null;
		}
		else
		{
			// SDM flattens curves and tessellates joins and caps in device space.
			drawPath = strokePath;
		}

		RenderSurface surface = state.Surface!;
		bool antialias = this.Antialias(style);
		if (paint.Kind == ResolvedPaintKind.Solid)
		{
			surface.SetTransform(strokeTransform);
			surface.SetAntialias(antialias);
			this.context.Engine.Stroke(surface.Graphics, paint.Color, width, style, dashes, dashOffset, drawPath);
			if (dots != null)
			{
				this.context.Engine.Fill(surface.Graphics, paint.Color, dots, FillMode.Winding);
			}

			return;
		}

		float strokeMargin = width * Math.Max(1f, style.StrokeMiterLimit);
		using (Brush? serverBrush = this.CreateServerBrush(paint, style, state, strokeTransform, drawPath, strokeMargin))
		{
			if (serverBrush != null)
			{
				surface.SetTransform(strokeTransform);
				surface.SetAntialias(antialias);
				this.context.Engine.Stroke(surface.Graphics, serverBrush, width, style, dashes, dashOffset, drawPath);
				if (dots != null)
				{
					this.context.Engine.Fill(surface.Graphics, serverBrush, dots, FillMode.Winding);
				}
			}

			return;
		}
	}

	/// <summary>Fills coverage (opaque white) for clip paths.</summary>
	public void FillCoverage(SvgPath path, SvgFillRule rule, RenderSurface surface, Matrix3x2 transform, bool antialias)
	{
		surface.SetTransform(transform);
		surface.SetAntialias(antialias && this.context.Options.Antialias);
		this.context.Engine.Fill(surface.Graphics, Color.White, path, rule == SvgFillRule.EvenOdd ? FillMode.Alternate : FillMode.Winding);
	}

	/// <summary>Adds the painted extent of the geometry (fill and stroke) to the bounds of a DeviceBounds traversal.</summary>
	public void MeasureGeometry(SvgPath path, ComputedStyle style, in RenderState state, in SvgLengthContext lengths)
	{
		bool fill = style.Fill.Kind != SvgPaintKind.None;
		float width = style.Stroke.Kind != SvgPaintKind.None ? this.context.Resolve(style.StrokeWidth, lengths, SvgLengthAxis.Other) : 0f;
		if (!fill && !(width > 0f))
		{
			return;
		}

		RectangleF bounds = this.context.Services.GetPathBounds(path, state.Transform);
		if (width > 0f)
		{
			float scale = style.VectorEffect == SvgVectorEffect.NonScalingStroke ? 1f : MatrixMath.MaxScale(state.Transform);
			float inflate = width / 2f * StrokeExtent(style) * scale;
			bounds.Inflate(inflate, inflate);
		}

		state.Bounds!.Add(bounds);
	}

	/// <summary>
	/// Resolves a fill or stroke paint: colors, none, context-fill / context-stroke, and url() references with
	/// their fallback (SVG 1.1 §11.2: a broken reference without fallback is an error; we render "none" with a warning).
	/// </summary>
	public ResolvedPaint ResolvePaint(SvgPaint paint, SvgElement element, float opacity, in RenderState state, RectangleF bbox, bool isFill)
	{
		if (!(opacity > 0f))
		{
			return ResolvedPaint.None;
		}

		Matrix3x2 serverToCurrent = Matrix3x2.Identity;
		if (paint.Kind is SvgPaintKind.ContextFill or SvgPaintKind.ContextStroke)
		{
			if (state.Context is not { } context)
			{
				return ResolvedPaint.None;
			}

			paint = paint.Kind == SvgPaintKind.ContextFill ? context.Fill : context.Stroke;
			bbox = context.ObjectBoundingBox;
			serverToCurrent = context.UserToMarker;
			if (paint.Kind is SvgPaintKind.ContextFill or SvgPaintKind.ContextStroke)
			{
				return ResolvedPaint.None;
			}
		}

		switch (paint.Kind)
		{
			case SvgPaintKind.Color:
				return this.Solid(paint.Color, opacity);
			case SvgPaintKind.Url:
				return this.ResolveServer(paint, element, opacity, bbox, serverToCurrent);
			default:
				return ResolvedPaint.None;
		}
	}

	/// <summary>
	/// Paints a paint server through a coverage: the server's pixels over the shape's device bounds are multiplied by
	/// the coverage that <paramref name="drawCoverage"/> renders (white on a transparent layer), then composited.
	/// </summary>
	public void PaintWithServer(in ResolvedPaint paint, SvgElement element, ComputedStyle style, in RenderState state, RectangleF deviceBounds, Action<RenderSurface, Matrix3x2> drawCoverage)
	{
		if (state.Surface == null)
		{
			return;
		}

		deviceBounds.Inflate(1f, 1f);
		Rectangle bounds = MatrixMath.Intersect(MatrixMath.RoundOut(deviceBounds), state.ClipBounds);
		if (bounds.IsEmpty || !this.context.Layers.CheckLayerSize(bounds, element))
		{
			return;
		}

		SvgElement server = paint.Server!;
		if (!this.context.Enter(server))
		{
			return;
		}

		SvgPixelBuffer? buffer;
		try
		{
			RenderState captured = state;
			var paintContext = new SvgPaintContext(
				paint.ObjectBoundingBox,
				paint.ServerToCurrent * state.Transform,
				bounds,
				paint.Opacity,
				this.context.Lengths(state, style),
				(patternElement, contentTransform, tileSize) => this.RenderPatternContent(patternElement, contentTransform, tileSize, captured),
				this.context.Warn)
			{
				Tint = this.context.Tint,
			};
			buffer = this.context.Services.RenderPaint(server, paintContext);
		}
		finally
		{
			this.context.Exit(server);
		}

		if (buffer == null || buffer.Width != bounds.Width || buffer.Height != bounds.Height)
		{
			return;
		}

		float[] coverage = this.context.ClipMasks.RenderCoverage(bounds, state.Transform, drawCoverage);
		LayerCompositor.MultiplyByCoverage(buffer, coverage);
		SvgArrays.ReturnExact(coverage);
		LayerCompositor.Composite(state.Surface, buffer, bounds);
	}

	/// <summary>
	/// Returns a brush that paints the paint server of <paramref name="paint"/> through the engine compositor, or null
	/// when the server paints nothing (an invalid gradient or pattern, a reference cycle).
	/// </summary>
	/// <remarks>
	/// A graphics that records a metafile gets a GDI+ brush instead (<see cref="SvgPaintServer.CreateRecordingBrush"/>):
	/// EMF+ records cannot hold an engine shader. <paramref name="worldTransform"/> is the transform the fill or stroke is
	/// drawn with, <paramref name="path"/> its path in that space and <paramref name="margin"/> the
	/// stroke's reach beyond them.
	/// </remarks>
	private Brush? CreateServerBrush(in ResolvedPaint paint, ComputedStyle style, in RenderState state, Matrix3x2 worldTransform, SvgPath path, float margin)
	{
		SvgElement server = paint.Server!;
		if (state.Surface == null || !this.context.Enter(server))
		{
			return null;
		}

		try
		{
			var paintContext = new SvgPaintContext(
				paint.ObjectBoundingBox,
				paint.ServerToCurrent * state.Transform,
				state.ClipBounds,
				paint.Opacity,
				this.context.Lengths(state, style),
				server.Is("pattern") ? this.PatternContent(state) : NoContent,
				this.context.WarnAction)
			{
				Tint = this.context.Tint,
			};
			if (state.Surface.Graphics.Recorder is not null)
			{
				RectangleF userBounds = path.GetBounds();
				userBounds.Inflate(margin, margin);
				RectangleF deviceBounds = DeviceBounds(userBounds, worldTransform);
				if (!state.ClipBounds.IsEmpty)
				{
					deviceBounds.Intersect(state.ClipBounds);
				}

				return Matrix3x2.Invert(worldTransform, out Matrix3x2 deviceToWorld)
					? SvgPaintServer.CreateRecordingBrush(server, paintContext, this.context.Gradients, deviceToWorld, deviceBounds)
					: null;
			}

			SvgSpanShader? shader = SvgPaintServer.CreateShader(server, paintContext, this.context.Gradients);
			return shader == null ? null : new SvgShaderBrush(shader);
		}
		finally
		{
			this.context.Exit(server);
		}
	}

	/// <summary>The device bounds of a user-space rectangle under a transform (its four corners).</summary>
	private static RectangleF DeviceBounds(RectangleF rect, Matrix3x2 transform)
	{
		Vector2 a = Vector2.Transform(new Vector2(rect.Left, rect.Top), transform);
		Vector2 b = Vector2.Transform(new Vector2(rect.Right, rect.Top), transform);
		Vector2 c = Vector2.Transform(new Vector2(rect.Right, rect.Bottom), transform);
		Vector2 d = Vector2.Transform(new Vector2(rect.Left, rect.Bottom), transform);
		float minX = MathF.Min(MathF.Min(a.X, b.X), MathF.Min(c.X, d.X));
		float minY = MathF.Min(MathF.Min(a.Y, b.Y), MathF.Min(c.Y, d.Y));
		float maxX = MathF.Max(MathF.Max(a.X, b.X), MathF.Max(c.X, d.X));
		float maxY = MathF.Max(MathF.Max(a.Y, b.Y), MathF.Max(c.Y, d.Y));
		return RectangleF.FromLTRB(MathF.Floor(minX) - 1, MathF.Floor(minY) - 1, MathF.Ceiling(maxX) + 1, MathF.Ceiling(maxY) + 1);
	}

	/// <summary>The content renderer of a pattern painted in <paramref name="state"/>.</summary>
	private Func<SvgElement, Matrix3x2, Size, SvgPixelBuffer?> PatternContent(in RenderState state)
	{
		RenderState captured = state;
		return (patternElement, contentTransform, tileSize) => this.RenderPatternContent(patternElement, contentTransform, tileSize, captured);
	}

	/// <summary>
	/// Renders a pattern's children into a tile (for <see cref="SvgPaintContext.RenderContent"/>). The same pattern
	/// element with the same content transform, tile size, viewport and tint gives the same pixels, so a tile is
	/// rendered once per render and shared by every shape painted with it (tiles are only read by their consumers), unless
	/// rendering it depended on the reference stack or hit a limit.
	/// </summary>
	public SvgPixelBuffer? RenderPatternContent(SvgElement pattern, Matrix3x2 contentTransform, Size tileSize, in RenderState state)
	{
		if (tileSize.Width <= 0 || tileSize.Height <= 0)
		{
			return null;
		}

		// A tile inside an enable-background scope may read the backdrop: never shared.
		bool cacheable = state.Background == null && !tileCacheDisabled;
		var key = new TileKey(pattern, contentTransform, tileSize, state.ViewportWidth, state.ViewportHeight, this.context.Tint);
		if (cacheable && this.tileCache.TryGetValue(key, out SvgPixelBuffer? cached))
		{
			return cached;
		}

		if (!this.context.Layers.CheckLayerSize(new Rectangle(Point.Empty, tileSize), pattern))
		{
			return null;
		}

		if (!this.context.CountReferenceInstance(pattern))
		{
			return null;
		}

		// Cycles (pattern content painted with the pattern itself) are caught by the Enter in PaintWithServer or CreateServerBrush.
		RenderState tileState = state with
		{
			Mode = RenderMode.Paint,
			Transform = contentTransform,
			InShadow = false,
			Context = null,
			OpacityFactor = 1f,
			UseTarget = null,
		};

		int stackRejections = this.context.StackRejections;
		int limitRejections = this.context.LimitRejections;
		SvgPixelBuffer? tile = this.context.Layers.RenderToBuffer(new Rectangle(Point.Empty, tileSize), tileState, s => this.context.Elements.RenderChildren(pattern, pattern.Style, s));

		// A tile that lost content to a cycle, to the nesting limit (both depend on the references active right now, not on
		// the key) or to a work limit is not what the key stands for: only this consumer gets it.
		if (cacheable && tile != null && stackRejections == this.context.StackRejections && limitRejections == this.context.LimitRejections)
		{
			this.CacheTile(key, tile);
		}

		return tile;
	}

	private void CacheTile(in TileKey key, SvgPixelBuffer tile)
	{
		long pixels = (long)tile.Width * tile.Height;
		if (this.tileCache.Count >= MaxCachedTiles || this.cachedTilePixels + pixels > MaxCachedTilePixels)
		{
			// Simple and bounded: start over (the tile in use stays alive with its consumer).
			this.tileCache.Clear();
			this.cachedTilePixels = 0;
		}

		if (pixels <= MaxCachedTilePixels)
		{
			this.tileCache[key] = tile;
			this.cachedTilePixels += pixels;
		}
	}

	/// <summary>Identifies a rendered pattern tile within one render.</summary>
	private readonly record struct TileKey(SvgElement Pattern, Matrix3x2 ContentTransform, Size TileSize, float ViewportWidth, float ViewportHeight, Color Tint);

	/// <summary>
	/// Creates an SDM pen with SVG stroke semantics. GDI+ dash lengths and offset are in multiples of the pen width.
	/// </summary>
	public static Pen CreatePen(Color color, float width, ComputedStyle style, float[]? dashes, float dashOffset)
		=> ConfigurePen(new Pen(color, width), width, style, dashes, dashOffset);

	/// <summary>Creates an SDM pen with SVG stroke semantics that paints with <paramref name="brush"/>.</summary>
	public static Pen CreatePen(Brush brush, float width, ComputedStyle style, float[]? dashes, float dashOffset)
		=> ConfigurePen(new Pen(brush, width), width, style, dashes, dashOffset);

	private static Pen ConfigurePen(Pen pen, float width, ComputedStyle style, float[]? dashes, float dashOffset)
	{
		GetPenStyle(style, out LineCap cap, out DashCap dashCap, out LineJoin join, out float miterLimit);

		// GDI+ has no square dash cap: PaintStroke cuts square-capped dashes itself (see SplitDashes).
		pen.SetLineCap(cap, cap, dashCap);
		pen.LineJoin = join;
		pen.MiterLimit = miterLimit;

		if (dashes != null)
		{
			var pattern = new float[dashes.Length];
			ToPenDashes(dashes, width, pattern);
			pen.DashPattern = pattern;
			pen.DashOffset = dashOffset / width;
		}

		return pen;
	}

	/// <summary>The GDI+ pen settings of the SVG stroke properties of <paramref name="style"/>.</summary>
	/// <param name="style">The style.</param>
	/// <param name="cap">The line cap of both ends.</param>
	/// <param name="dashCap">The dash cap.</param>
	/// <param name="join">The line join.</param>
	/// <param name="miterLimit">The miter limit (at least 1).</param>
	internal static void GetPenStyle(ComputedStyle style, out LineCap cap, out DashCap dashCap, out LineJoin join, out float miterLimit)
	{
		cap = style.StrokeLineCap switch
		{
			SvgLineCap.Round => LineCap.Round,
			SvgLineCap.Square => LineCap.Square,
			_ => LineCap.Flat,
		};

		dashCap = style.StrokeLineCap == SvgLineCap.Round ? DashCap.Round : DashCap.Flat;
		join = style.StrokeLineJoin switch
		{
			SvgLineJoin.Round => LineJoin.Round,
			SvgLineJoin.Bevel => LineJoin.Bevel,

			// SVG miter falls back to bevel beyond the limit (GDI+ MiterClipped); SVG 2 miter-clip clips (GDI+ Miter).
			SvgLineJoin.MiterClip => LineJoin.Miter,

			// arcs (SVG 2) is approximated by round.
			SvgLineJoin.Arcs => LineJoin.Round,
			_ => LineJoin.MiterClipped,
		};
		miterLimit = Math.Max(1f, style.StrokeMiterLimit);
	}

	/// <summary>Converts a dash array in user units into a GDI+ dash pattern (multiples of the pen width) in <paramref name="pattern"/>.</summary>
	/// <param name="dashes">The dash array.</param>
	/// <param name="width">The pen width.</param>
	/// <param name="pattern">The pattern, as long as <paramref name="dashes"/>.</param>
	internal static void ToPenDashes(float[] dashes, float width, float[] pattern)
	{
		for (int i = 0; i < dashes.Length; i++)
		{
			// Zero-length dashes are legal in SVG (dots with round caps); GDI+ needs positive entries.
			pattern[i] = Math.Max(dashes[i], 1e-4f * width) / width;
		}
	}

	/// <summary>
	/// The resolved dash array in user units (odd lists repeated, scaled by pathLength), or null for a solid stroke.
	/// <paramref name="offset"/> is the dash offset in user units, normalized into [0, pattern length).
	/// </summary>
	public float[]? GetDashes(SvgElement element, ComputedStyle style, in SvgLengthContext lengths, SvgPath path, out float offset)
	{
		offset = 0f;
		IReadOnlyList<SvgLength>? array = style.StrokeDashArray;
		if (array == null || array.Count == 0)
		{
			return null;
		}

		int count = array.Count % 2 == 1 ? array.Count * 2 : array.Count;
		var dashes = new float[count];
		double total = 0;
		for (int i = 0; i < count; i++)
		{
			float value = this.context.Resolve(array[i % array.Count], lengths, SvgLengthAxis.Other);
			if (value < 0 || float.IsNaN(value))
			{
				// A negative value is an error: the stroke is solid.
				this.context.Warn(SvgWarningKind.InvalidValue, "Negative value in stroke-dasharray; the stroke is drawn solid.", element);
				return null;
			}

			dashes[i] = value;
			total += value;
		}

		if (!(total > 0))
		{
			return null;
		}

		float scale = this.context.Services.GetPathLengthScale(element, path);
		if (float.IsPositiveInfinity(scale))
		{
			// pathLength="0": every non-zero distance is infinite, so the first non-zero entry covers the path.
			return dashes[0] > 0 ? null : [0f, 1e7f];
		}

		if (!(scale > 0f) || float.IsNaN(scale))
		{
			scale = 1f;
		}

		if (scale != 1f)
		{
			for (int i = 0; i < dashes.Length; i++)
			{
				dashes[i] *= scale;
			}

			total *= scale;
		}

		double off = this.context.Resolve(style.StrokeDashOffset, lengths, SvgLengthAxis.Other) * scale;
		off %= total;
		if (off < 0)
		{
			off += total;
		}

		offset = (float)off;
		return dashes;
	}

	/// <summary>
	/// The dots or squares that round / square caps produce on zero-length subpaths (SVG 1.1 implementation notes,
	/// SVG 2 §13.5.2). Lone movetos do not produce caps. Returns null when there are none.
	/// </summary>
	public static SvgPath? GetZeroLengthCaps(SvgPath path, float width, SvgLineCap cap)
	{
		if (cap == SvgLineCap.Butt)
		{
			return null;
		}

		SvgPath? result = null;
		ReadOnlySpan<SvgPathCommand> commands = path.CommandSpan;
		ReadOnlySpan<Vector2> points = path.PointSpan;
		int p = 0;
		int i = 0;
		while (i < commands.Length)
		{
			if (commands[i] != SvgPathCommand.MoveTo)
			{
				i++;
				continue;
			}

			Vector2 start = points[p++];
			i++;
			bool hasSegment = false;
			bool zero = true;
			while (i < commands.Length && commands[i] != SvgPathCommand.MoveTo)
			{
				switch (commands[i])
				{
					case SvgPathCommand.LineTo:
						zero &= points[p] == start;
						p++;
						break;
					case SvgPathCommand.CubicTo:
						zero &= points[p] == start && points[p + 1] == start && points[p + 2] == start;
						p += 3;
						break;
				}

				hasSegment = true;
				i++;
			}

			if (hasSegment && zero)
			{
				result ??= new SvgPath();
				float h = width / 2f;
				if (cap == SvgLineCap.Square)
				{
					result.MoveTo(new Vector2(start.X - h, start.Y - h));
					result.LineTo(new Vector2(start.X + h, start.Y - h));
					result.LineTo(new Vector2(start.X + h, start.Y + h));
					result.LineTo(new Vector2(start.X - h, start.Y + h));
					result.Close();
				}
				else
				{
					AddCircle(result, start, h);
				}
			}
		}

		return result;
	}

	/// <summary>Appends a circle as four cubic Béziers.</summary>
	public static void AddCircle(SvgPath path, Vector2 center, float r)
	{
		const float K = 0.5522847498f;
		float k = r * K;
		float cx = center.X, cy = center.Y;
		path.MoveTo(new Vector2(cx + r, cy));
		path.CubicTo(new Vector2(cx + r, cy + k), new Vector2(cx + k, cy + r), new Vector2(cx, cy + r));
		path.CubicTo(new Vector2(cx - k, cy + r), new Vector2(cx - r, cy + k), new Vector2(cx - r, cy));
		path.CubicTo(new Vector2(cx - r, cy - k), new Vector2(cx - k, cy - r), new Vector2(cx, cy - r));
		path.CubicTo(new Vector2(cx + k, cy - r), new Vector2(cx + r, cy - k), new Vector2(cx + r, cy));
		path.Close();
	}

	/// <summary>
	/// Replaces the curves of <paramref name="path"/> by lines when <paramref name="toDevice"/> magnifies it.
	/// Used for fills only. SDM flattens curves in device space, to the GDI+ flatness of 0.25 device
	/// pixels with adaptive subdivision, so its chords often lie close to 0.25 px inside a convex curve; the uniform
	/// subdivision here usually stays well within <see cref="FlattenTolerance"/>, which keeps magnified fills closer
	/// to the exact outline (W3C coords-trans-08-t, metadata-example-01-t). Strokes and clip paths are left to SDM:
	/// they score the same or better without it. Returns <paramref name="path"/> itself when no flattening is needed.
	/// </summary>
	public static SvgPath FlattenForDevice(SvgPath path, Matrix3x2 toDevice)
	{
		float scale = MatrixMath.MaxScale(toDevice);
		if (!(scale > 1f) || float.IsInfinity(scale))
		{
			return path;
		}

		ReadOnlySpan<SvgPathCommand> commands = path.CommandSpan;
		bool hasCurve = false;
		for (int i = 0; i < commands.Length; i++)
		{
			if (commands[i] == SvgPathCommand.CubicTo)
			{
				hasCurve = true;
				break;
			}
		}

		return hasCurve ? FlattenCurves(path, scale) : path;
	}

	/// <summary>
	/// Returns a copy of <paramref name="path"/> with every curve replaced by lines, within
	/// <see cref="FlattenTolerance"/> device pixels when the path is drawn magnified by <paramref name="scale"/>.
	/// </summary>
	public static SvgPath FlattenCurves(SvgPath path, float scale)
	{
		if (!(scale > 0f) || float.IsInfinity(scale))
		{
			scale = 1f;
		}

		ReadOnlySpan<SvgPathCommand> commands = path.CommandSpan;
		ReadOnlySpan<Vector2> points = path.PointSpan;
		var result = new SvgPath();
		Vector2 current = Vector2.Zero;
		Vector2 start = Vector2.Zero;
		int p = 0;
		for (int i = 0; i < commands.Length; i++)
		{
			switch (commands[i])
			{
				case SvgPathCommand.MoveTo:
					current = points[p++];
					start = current;
					result.MoveTo(current);
					break;
				case SvgPathCommand.LineTo:
					current = points[p++];
					result.LineTo(current);
					break;
				case SvgPathCommand.CubicTo:
					Vector2 c1 = points[p], c2 = points[p + 1], end = points[p + 2];
					p += 3;

					// Wang's formula: n segments keep the chord error under the tolerance.
					float dd = Math.Max((current - (2f * c1) + c2).Length(), (c1 - (2f * c2) + end).Length()) * scale;
					int n = (int)Math.Ceiling(Math.Sqrt(0.75 * dd / FlattenTolerance));
					n = Math.Min(Math.Max(n, 1), MaxFlattenSegments);
					for (int k = 1; k < n; k++)
					{
						float t = (float)k / n;
						float u = 1f - t;
						result.LineTo((u * u * u * current) + (3f * u * u * t * c1) + (3f * u * t * t * c2) + (t * t * t * end));
					}

					result.LineTo(end);
					current = end;
					break;
				case SvgPathCommand.Close:
					result.Close();
					current = start;
					break;
			}
		}

		return result;
	}

	/// <summary>
	/// Cuts a path made of lines only (see <see cref="FlattenCurves"/>) into its dashes: one open subpath per dash,
	/// so that each dash gets the stroke's line caps (GDI+ has no square dash cap). The dash pattern restarts on
	/// every subpath; on a closed subpath, a dash that runs through the start point is kept in one piece, and a
	/// subpath without gaps stays closed. Zero-length dashes become a tiny segment along the path, so that square
	/// and round caps still have a direction.
	/// </summary>
	/// <param name="path">The flattened path.</param>
	/// <param name="dashes">The dash array (even length, non-negative, positive sum), in path units.</param>
	/// <param name="offset">The dash offset, in [0, sum of the dash array).</param>
	/// <param name="width">The stroke width, which sizes the segment of zero-length dashes.</param>
	public static SvgPath SplitDashes(SvgPath path, float[] dashes, float offset, float width)
	{
		var result = new SvgPath();
		ReadOnlySpan<SvgPathCommand> commands = path.CommandSpan;
		ReadOnlySpan<Vector2> points = path.PointSpan;
		var vertices = new List<Vector2>();
		var pieces = new List<List<Vector2>>();
		float epsilon = Math.Max(width, 1e-3f) * 1e-3f;
		int p = 0;
		int i = 0;
		while (i < commands.Length)
		{
			if (commands[i] != SvgPathCommand.MoveTo)
			{
				// Drawing without a MoveTo continues from the origin (cannot happen for parsed paths).
				vertices.Clear();
				vertices.Add(Vector2.Zero);
			}
			else
			{
				vertices.Clear();
				vertices.Add(points[p++]);
				i++;
			}

			bool closed = false;
			while (i < commands.Length && commands[i] != SvgPathCommand.MoveTo)
			{
				switch (commands[i])
				{
					case SvgPathCommand.LineTo:
						vertices.Add(points[p++]);
						break;
					case SvgPathCommand.CubicTo:
						// Not expected (the path is flattened): keep the end point.
						vertices.Add(points[p + 2]);
						p += 3;
						break;
					case SvgPathCommand.Close:
						closed = true;
						vertices.Add(vertices[0]);
						break;
				}

				i++;
				if (closed)
				{
					break;
				}
			}

			if (vertices.Count < 2)
			{
				continue;
			}

			DashSubpath(vertices, closed, dashes, offset, epsilon, pieces, result);
		}

		return result;
	}

	private static void DashSubpath(List<Vector2> vertices, bool closed, float[] dashes, float offset, float epsilon, List<List<Vector2>> pieces, SvgPath result)
	{
		pieces.Clear();

		// Find where the offset falls in the pattern.
		int index = 0;
		float position = offset;
		int guard = 0;
		while ((position > dashes[index] || (position == dashes[index] && dashes[index] > 0f)) && guard++ < 4 * dashes.Length)
		{
			position -= dashes[index];
			index = (index + 1) % dashes.Length;
		}

		float remaining = dashes[index] - position;
		bool on = index % 2 == 0;
		bool startsOn = on;
		bool interrupted = false;
		List<Vector2>? piece = on ? [vertices[0]] : null;
		Vector2 direction = Vector2.UnitX;

		for (int v = 1; v < vertices.Count; v++)
		{
			Vector2 a = vertices[v - 1];
			Vector2 b = vertices[v];
			float length = Vector2.Distance(a, b);
			if (!(length > 0f))
			{
				continue;
			}

			direction = (b - a) / length;
			float t = 0f;
			int steps = 0;
			while (length - t > remaining && steps++ < MaxDashesPerSegment)
			{
				t += remaining;
				Vector2 point = a + (direction * t);
				if (on)
				{
					EndPiece(piece!, point, direction, epsilon, pieces);
					piece = null;
					interrupted = true;
				}
				else
				{
					piece = [point];
				}

				on = !on;
				index = (index + 1) % dashes.Length;
				remaining = dashes[index];
			}

			remaining -= length - t;
			if (on)
			{
				piece!.Add(b);
			}
		}

		if (on)
		{
			if (closed && startsOn && !interrupted)
			{
				// No gap anywhere: the subpath stays closed (joins instead of caps at the start).
				result.MoveTo(piece![0]);
				for (int k = 1; k < piece.Count - 1; k++)
				{
					result.LineTo(piece[k]);
				}

				result.Close();
				return;
			}

			if (closed && startsOn && pieces.Count > 0)
			{
				// The last dash continues into the first one through the start point.
				List<Vector2> first = pieces[0];
				for (int k = 1; k < first.Count; k++)
				{
					piece!.Add(first[k]);
				}

				pieces[0] = piece!;
			}
			else
			{
				EndPiece(piece!, piece![piece.Count - 1], direction, epsilon, pieces);
			}
		}

		foreach (List<Vector2> dash in pieces)
		{
			result.MoveTo(dash[0]);
			for (int k = 1; k < dash.Count; k++)
			{
				result.LineTo(dash[k]);
			}
		}
	}

	private static void EndPiece(List<Vector2> piece, Vector2 end, Vector2 direction, float epsilon, List<List<Vector2>> pieces)
	{
		if (piece[piece.Count - 1] != end)
		{
			piece.Add(end);
		}

		if (piece.Count == 1)
		{
			// A zero-length dash: a tiny segment gives the caps their direction.
			piece.Add(end + (direction * epsilon));
		}

		pieces.Add(piece);
	}

	/// <summary>An estimate of the number of dashes on <paramref name="path"/>.</summary>
	private static double CountDashes(SvgPath path, float[] dashes)
	{
		double total = 0;
		for (int i = 0; i < dashes.Length; i++)
		{
			total += dashes[i];
		}

		return total > 0 ? Math.Ceiling(path.GetLength() / total) * (dashes.Length / 2) : double.PositiveInfinity;
	}

	/// <summary>The maximum number of dashes that <see cref="PaintStroke"/> cuts itself (beyond, the dashes get flat caps).</summary>
	private const int MaxSplitDashes = 20000;

	/// <summary>The maximum number of dashes cut from one segment (a guard against degenerate patterns).</summary>
	private const int MaxDashesPerSegment = 100000;

	/// <summary>The maximum chord error of <see cref="FlattenForDevice"/>, in device pixels.</summary>
	private const float FlattenTolerance = 0.3f;

	/// <summary>The maximum number of lines per curve of <see cref="FlattenForDevice"/>.</summary>
	private const int MaxFlattenSegments = 1024;

	/// <summary>The paint steps in the order of the paint-order property.</summary>
	public static PaintStep[] GetPaintSteps(SvgPaintOrder order) => order switch
	{
		SvgPaintOrder.FillMarkersStroke => FillMarkersStroke,
		SvgPaintOrder.StrokeFillMarkers => StrokeFillMarkers,
		SvgPaintOrder.StrokeMarkersFill => StrokeMarkersFill,
		SvgPaintOrder.MarkersFillStroke => MarkersFillStroke,
		SvgPaintOrder.MarkersStrokeFill => MarkersStrokeFill,
		_ => FillStrokeMarkers,
	};

	private static readonly PaintStep[] FillStrokeMarkers = [PaintStep.Fill, PaintStep.Stroke, PaintStep.Markers];
	private static readonly PaintStep[] FillMarkersStroke = [PaintStep.Fill, PaintStep.Markers, PaintStep.Stroke];
	private static readonly PaintStep[] StrokeFillMarkers = [PaintStep.Stroke, PaintStep.Fill, PaintStep.Markers];
	private static readonly PaintStep[] StrokeMarkersFill = [PaintStep.Stroke, PaintStep.Markers, PaintStep.Fill];
	private static readonly PaintStep[] MarkersFillStroke = [PaintStep.Markers, PaintStep.Fill, PaintStep.Stroke];
	private static readonly PaintStep[] MarkersStrokeFill = [PaintStep.Markers, PaintStep.Stroke, PaintStep.Fill];

	/// <summary>How far a stroke can extend beyond the geometry, in half stroke widths (miter joins, square caps).</summary>
	private static float StrokeExtent(ComputedStyle style)
	{
		float extent = style.StrokeLineCap == SvgLineCap.Square ? 1.4143f : 1f;
		if (style.StrokeLineJoin is SvgLineJoin.Miter or SvgLineJoin.MiterClip)
		{
			extent = Math.Max(extent, style.StrokeMiterLimit);
		}

		return extent;
	}

	private ResolvedPaint Solid(Color color, float opacity)
	{
		color = SvgTint.Apply(color, this.context.Tint);
		int alpha = (int)Math.Round(color.A * Math.Min(1f, opacity));
		if (alpha <= 0)
		{
			return ResolvedPaint.None;
		}

		return new ResolvedPaint(ResolvedPaintKind.Solid, Color.FromArgb(alpha, color.R, color.G, color.B), null, 1f, RectangleF.Empty, Matrix3x2.Identity);
	}

	private bool Antialias(ComputedStyle style) => style.ShapeAntialias && this.context.Options.Antialias;

	private ResolvedPaint ResolveServer(SvgPaint paint, SvgElement element, float opacity, RectangleF bbox, Matrix3x2 serverToCurrent)
	{
		SvgElement? server = this.context.ResolveReference(paint.Origin ?? element, paint.Url);
		bool isServer = server != null && (server.Is("linearGradient") || server.Is("radialGradient") || server.Is("pattern"));
		if (isServer && SvgPaintServer.IsUnusableForBoundingBox(server!, bbox))
		{
			// An objectBoundingBox gradient on an element without width or height: the fallback, else none.
			return paint.Fallback is { Kind: SvgPaintKind.Color } usable ? this.Solid(usable.Color, opacity) : ResolvedPaint.None;
		}

		if (isServer)
		{
			if (this.context.Services.TryGetSolidColor(server!, out Color solid, out bool paintsNothing))
			{
				if (paintsNothing)
				{
					return ResolvedPaint.None;
				}

				if (!solid.IsEmpty)
				{
					return this.Solid(solid, opacity);
				}

				return new ResolvedPaint(ResolvedPaintKind.Server, Color.Empty, server!, opacity, bbox, serverToCurrent);
			}

			if (paintsNothing)
			{
				return ResolvedPaint.None;
			}
		}

		// Broken or invalid reference: the fallback, else none.
		if (paint.Fallback is { } fallback)
		{
			return fallback.Kind == SvgPaintKind.Color ? this.Solid(fallback.Color, opacity) : ResolvedPaint.None;
		}

		this.context.Warn(SvgWarningKind.BrokenReference, $"The paint reference \"{paint.Url}\" is not a valid paint server; nothing is painted.", element);
		return ResolvedPaint.None;
	}
}

/// <summary>A painting step of paint-order.</summary>
internal enum PaintStep : byte
{
	Fill,
	Stroke,
	Markers,
}
