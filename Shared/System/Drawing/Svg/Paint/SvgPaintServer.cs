// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Paint;

/// <summary>
/// Evaluates paint servers (linearGradient, radialGradient, pattern) into pixels. Implemented in workstream D2.
/// </summary>
/// <remarks>
/// The renderer computes the shape's coverage itself and multiplies it with the paint returned here,
/// so paint servers never deal with geometry. Gradients are evaluated per pixel in the gradient's own space
/// (gradientUnits, gradientTransform, href inheritance of attributes and stops, spreadMethod pad / reflect / repeat,
/// radial focal point fx/fy and fr, focal point clamped inside the circle per SVG 1.1), with color-interpolation sRGB
/// or linearRGB. Patterns render their tile once (patternUnits, patternContentUnits, viewBox, patternTransform, href
/// inheritance) through <see cref="SvgPaintContext.RenderContent"/> and sample it with wrap-around.
/// </remarks>
internal static class SvgPaintServer
{
	/// <summary>
	/// Returns true when <paramref name="element"/> is a usable paint server (gradient with at least one stop after
	/// href inheritance, or a pattern). With zero stops a gradient paints nothing ("none"); with one stop it is a solid color:
	/// <paramref name="solidColor"/> is then set and no buffer is needed.
	/// </summary>
	/// <remarks>
	/// <para>Exact results:</para>
	/// <list type="bullet">
	/// <item>Not a paint server element (or a cycle / broken element): false, <paramref name="paintsNothing"/> false → use the fallback.</item>
	/// <item>A gradient with zero stops, or a pattern with no content in its href chain: false, <paramref name="paintsNothing"/> true → paint as "none".</item>
	/// <item>A pattern whose width or height is zero, negative or missing: false, <paramref name="paintsNothing"/> false (disabled; W3C pservers-pattern-03 expects the fallback).</item>
	/// <item>A gradient that is known to paint one color (one stop, linear with x1=x2 and y1=y2, radial with r=0): true, <paramref name="solidColor"/> set (stop-opacity folded into its alpha; fill-opacity is not included).</item>
	/// <item>Otherwise true with <paramref name="solidColor"/> = <see cref="Color.Empty"/>: call <see cref="Render"/>.</item>
	/// </list>
	/// </remarks>
	public static bool TryGetSolidColor(SvgElement element, out Color solidColor, out bool paintsNothing)
	{
		// The answer only depends on the (immutable) document, so it is kept on the element: a document with thousands
		// of shapes filled with one gradient resolves the gradient's href chain and stops once, not once per shape and
		// per render.
		if (element.PaintServerInfo is not SolidColorInfo info)
		{
			bool result = ComputeSolidColor(element, out Color color, out bool nothing);
			info = new SolidColorInfo(result, color, nothing);
			element.PaintServerInfo = info;
		}

		solidColor = info.SolidColor;
		paintsNothing = info.PaintsNothing;
		return info.Result;
	}

	private static bool ComputeSolidColor(SvgElement element, out Color solidColor, out bool paintsNothing)
	{
		solidColor = Color.Empty;
		paintsNothing = false;
		if (SvgGradient.Resolve(element, null) is { } gradient)
		{
			if (gradient.Colors.Length == 0)
			{
				paintsNothing = true;
				return false;
			}

			if (gradient.TryGetStaticSolidColor(out Color color))
			{
				solidColor = color;
			}

			return true;
		}

		if (SvgPattern.Resolve(element, null) is { } pattern)
		{
			if (pattern.IsStaticallyDisabled())
			{
				return false;
			}

			if (pattern.ContentElement is null)
			{
				paintsNothing = true;
				return false;
			}

			return true;
		}

		return false;
	}

	/// <summary>
	/// Returns true when <paramref name="element"/> is a gradient with objectBoundingBox gradientUnits (after href
	/// inheritance) and <paramref name="bbox"/> has no width or no height. Such a gradient cannot be used
	/// (SVG 1.1 §13.2.2): the paint's fallback applies, else nothing is painted (W3C pservers-grad-17 / 20).
	/// </summary>
	public static bool IsUnusableForBoundingBox(SvgElement element, RectangleF bbox)
	{
		if (bbox.Width > 0f && bbox.Height > 0f)
		{
			return false;
		}

		return SvgGradient.Resolve(element, null) is { UserSpaceOnUse: false };
	}

	/// <summary>
	/// Renders the paint of <paramref name="server"/> over <paramref name="context"/>.<see cref="SvgPaintContext.DeviceBounds"/>.
	/// Returns null when the server cannot paint (invalid, degenerate objectBoundingBox with zero width/height, which
	/// per spec means "don't render"). The returned buffer is premultiplied and already includes <see cref="SvgPaintContext.Opacity"/>.
	/// </summary>
	public static SvgPixelBuffer? Render(SvgElement server, in SvgPaintContext context)
		=> RenderCore(server, context);

	/// <summary>
	/// Returns the engine paint source of <paramref name="server"/> (see <see cref="SvgGradient.CreateShader"/> and
	/// <see cref="SvgPattern.CreateShader"/>), or null when the server paints nothing.
	/// <paramref name="gradients"/> caches the resolved gradients of one render.
	/// </summary>
	public static SvgSpanShader? CreateShader(SvgElement server, in SvgPaintContext context, Dictionary<SvgElement, SvgGradient?> gradients)
	{
		if (!gradients.TryGetValue(server, out SvgGradient? gradient))
		{
			gradient = SvgGradient.Resolve(server, context.Warn);
			gradients[server] = gradient;
		}

		if (gradient is not null)
		{
			return gradient.CreateShader(context);
		}

		return SvgPattern.Resolve(server, context.Warn) is { } pattern ? pattern.CreateShader(context) : null;
	}

	/// <summary>
	/// Returns a GDI+ brush for a fill or stroke recorded into a metafile, whose records cannot hold an engine shader:
	/// a gradient as a vector <see cref="Drawing2D.LinearGradientBrush"/> or <see cref="Drawing2D.PathGradientBrush"/>
	/// when one paints it exactly over <paramref name="deviceBounds"/>, otherwise (patterns, focal radii, a visible
	/// radial spread) a <see cref="TextureBrush"/> of the shader's raster over those bounds. Null: nothing to paint.
	/// </summary>
	/// <param name="server">The paint server element.</param>
	/// <param name="context">The paint context.</param>
	/// <param name="gradients">The cache of resolved gradients.</param>
	/// <param name="deviceToWorld">The inverse of the world transform of the fill.</param>
	/// <param name="deviceBounds">The device bounds of the painted shape (clipped).</param>
	/// <returns>The brush, owned by the caller, or null.</returns>
	public static Brush? CreateRecordingBrush(SvgElement server, in SvgPaintContext context, Dictionary<SvgElement, SvgGradient?> gradients, Matrix3x2 deviceToWorld, RectangleF deviceBounds)
	{
		if (!(deviceBounds.Width > 0f) || !(deviceBounds.Height > 0f))
		{
			return null;
		}

		if (!gradients.TryGetValue(server, out SvgGradient? gradient))
		{
			gradient = SvgGradient.Resolve(server, context.Warn);
			gradients[server] = gradient;
		}

		if (gradient is not null)
		{
			Brush? brush = gradient.CreateRecordingBrush(context, deviceToWorld, deviceBounds, out bool nothing);
			if (brush is not null || nothing)
			{
				return brush;
			}
		}

		SvgSpanShader? shader = CreateShader(server, context, gradients);
		return shader is null ? null : SvgShaderRaster.ToTextureBrush(shader, deviceBounds, deviceToWorld);
	}

	private static SvgPixelBuffer? RenderCore(SvgElement server, in SvgPaintContext context)
	{
		if (SvgGradient.Resolve(server, context.Warn) is { } gradient)
		{
			return gradient.Render(context);
		}

		if (SvgPattern.Resolve(server, context.Warn) is { } pattern)
		{
			return pattern.Render(context);
		}

		return null;
	}
}

/// <summary>Inputs for <see cref="SvgPaintServer.Render"/>.</summary>
/// <param name="ObjectBoundingBox">The painted element's bounding box in its user space (fill bbox, without stroke).</param>
/// <param name="UserToDevice">Maps the painted element's user space to device pixels.</param>
/// <param name="DeviceBounds">The device pixel rectangle to fill (the shape's device bounds, clipped to the target). Buffer pixel (0,0) is DeviceBounds.Location.</param>
/// <param name="Opacity">fill-opacity or stroke-opacity, multiplied into the result.</param>
/// <param name="Lengths">The painted element's length context (for userSpaceOnUse lengths).</param>
/// <param name="RenderContent">Renders a pattern's content: (pattern element supplying the children, content transform user→tile pixels, tile size in pixels) → tile buffer. Supplied by the renderer.</param>
/// <param name="Warn">Adds a warning.</param>
internal sealed record SvgPaintContext(
	RectangleF ObjectBoundingBox,
	Matrix3x2 UserToDevice,
	Rectangle DeviceBounds,
	float Opacity,
	SvgLengthContext Lengths,
	Func<SvgElement, Matrix3x2, Size, SvgPixelBuffer?> RenderContent,
	Action<SvgWarningKind, string, SvgElement?> Warn)
{
	/// <summary>
	/// Gets the tint of the paint (<see cref="SvgRenderOptions.TintColor"/>): gradient stops take its red, green and
	/// blue with their own alpha. <see cref="Color.Empty"/> keeps the stop colours.
	/// </summary>
	public Color Tint { get; init; }
}

/// <summary>The cached answer of <see cref="SvgPaintServer.TryGetSolidColor"/> for one element (immutable).</summary>
/// <param name="Result">The return value.</param>
/// <param name="SolidColor">The solid colour, or <see cref="Color.Empty"/>.</param>
/// <param name="PaintsNothing">Whether the server paints nothing.</param>
internal sealed record SolidColorInfo(bool Result, Color SolidColor, bool PaintsNothing);
