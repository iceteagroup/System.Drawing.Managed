// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Filters;

/// <summary>
/// Applies a &lt;filter&gt; element. Implemented in workstream G.
/// </summary>
/// <remarks>
/// <para>
/// Follows Filter Effects Module Level 1 (and SVG 1.1 chapter 15 where Filter Effects 1 is silent). The work is done
/// by <see cref="SvgFilterRun"/>: it resolves the href chain of the filter, the filter region, every primitive
/// subregion and input, converts inputs between sRGB and linearRGB per <c>color-interpolation-filters</c>, and runs
/// the primitives of the primary filter primitive tree on premultiplied float buffers over the device pixel grid.
/// </para>
/// <para>
/// Lengths in primitive units (stdDeviation, dx/dy, radius, scale, kernelUnitLength, light positions) are converted to
/// device pixels with the scale factors of <see cref="SvgFilterContext.UserToDevice"/> (the lengths of the images of
/// the user x and y unit vectors). When the user-to-device transform rotates or skews, the device grid is not
/// aligned with user space and this is an approximation (feOffset uses the full linear transform and is exact).
/// </para>
/// </remarks>
internal static class SvgFilterEngine
{
	/// <summary>
	/// Computes the filter region of <paramref name="filter"/> for an element, in the element's user space
	/// (filterUnits, x/y/width/height with defaults -10%/-10%/120%/120%, href inheritance).
	/// Returns null when the region is empty (the element is then not rendered).
	/// </summary>
	public static RectangleF? GetFilterRegion(SvgElement filter, in SvgFilterContext context)
	{
		SvgFilterChain chain = SvgFilterChain.Resolve(filter, context.Warn);
		return chain.ComputeRegion(context.ObjectBoundingBox, context.Lengths, context.Warn);
	}

	/// <summary>
	/// Runs the filter primitives. <see cref="SvgFilterContext.SourceGraphic"/> covers the filter region in
	/// device pixels (<see cref="SvgFilterContext.UserToDevice"/> maps user space to its pixel grid).
	/// Returns the result over the same pixel grid, or null for an invalid filter (the element is then not rendered,
	/// per spec). Unknown primitives make the filter invalid.
	/// </summary>
	public static SvgPixelBuffer? Apply(SvgElement filter, in SvgFilterContext context) => new SvgFilterRun(filter, context).Run();

	/// <summary>See <see cref="SvgFilterRun.EstimateReach"/>; <see cref="SvgFilterContext.SourceGraphic"/> is not read.</summary>
	public static int? EstimateReach(SvgElement filter, in SvgFilterContext context) => new SvgFilterRun(filter, context).EstimateReach();
}

/// <summary>Inputs for <see cref="SvgFilterEngine"/>.</summary>
/// <param name="SourceGraphic">The element rendered without filter, over the filter region's pixel grid (premultiplied sRGB).</param>
/// <param name="UserToDevice">Maps the filtered element's user space to <see cref="SourceGraphic"/> pixel coordinates.</param>
/// <param name="ObjectBoundingBox">The element's bounding box in user space (for objectBoundingBox units).</param>
/// <param name="Lengths">The length context of the filtered element.</param>
/// <param name="RenderImage">Renders an &lt;feImage&gt; href (URL or "#id") into a buffer over the same pixel grid, mapped to the given user-space subregion; null when it can't be resolved.</param>
/// <param name="MaxBlurDeviation">The blur limit from <see cref="SvgLimits.MaxBlurDeviation"/>.</param>
/// <param name="Warn">Adds a warning.</param>
internal sealed record SvgFilterContext(
	SvgPixelBuffer SourceGraphic,
	Matrix3x2 UserToDevice,
	RectangleF ObjectBoundingBox,
	SvgLengthContext Lengths,
	Func<string, RectangleF, SvgPixelBuffer?> RenderImage,
	float MaxBlurDeviation,
	Action<SvgWarningKind, string, SvgElement?> Warn)
{
	/// <summary>
	/// Gets an optional variant of <see cref="RenderImage"/> that also receives the &lt;feImage&gt;
	/// <c>preserveAspectRatio</c> attribute text (null when absent, meaning "xMidYMid meet"), to fit a raster or
	/// external SVG image into the user-space subregion. When null, <see cref="RenderImage"/> is used.
	/// </summary>
	public Func<string, RectangleF, string?, SvgPixelBuffer?>? RenderImageWithAspectRatio { get; init; }

	/// <summary>
	/// Gets an optional callback that renders the SVG 1.1 BackgroundImage input (the accumulated background of the
	/// nearest ancestor with <c>enable-background: new</c>) over the <see cref="SourceGraphic"/> pixel grid
	/// (premultiplied sRGB). It returns null when there is no such ancestor; the input is then transparent black.
	/// </summary>
	public Func<SvgPixelBuffer?>? RenderBackground { get; init; }

	/// <summary>
	/// Gets an optional callback that renders the FillPaint (argument false) or StrokePaint (true) input: the
	/// element's fill or stroke paint, with its opacity, over the whole <see cref="SourceGraphic"/> pixel grid
	/// (premultiplied sRGB). It returns null for "none"; the input is then transparent black.
	/// </summary>
	public Func<bool, SvgPixelBuffer?>? RenderPaint { get; init; }

	/// <summary>
	/// Gets an optional source of <see cref="SourceGraphic"/> already converted to linearRGB, for the pixels of the
	/// given rectangle (zero elsewhere), so the filter does not convert a float copy. The caller computes it with the
	/// same arithmetic as the filter's own conversion.
	/// </summary>
	public Func<Rectangle, SvgPixelBuffer>? SourceGraphicLinear { get; init; }

	/// <summary>
	/// Gets a value indicating whether the result may be returned in linearRGB (<see cref="SvgPixelBuffer.IsLinear"/>
	/// set) when the last primitive works in linearRGB, leaving the conversion to the caller.
	/// </summary>
	public bool AllowLinearOutput { get; init; }

	/// <summary>
	/// Gets an optional source of the SourceAlpha input (black with the alpha of <see cref="SourceGraphic"/>) for the
	/// pixels of the given rectangle (zero elsewhere), so the filter does not read a float copy of the source.
	/// </summary>
	public Func<Rectangle, SvgPixelBuffer>? SourceAlpha { get; init; }

	/// <summary>
	/// Gets the tint (<see cref="SvgRenderOptions.TintColor"/>) that flood-color and lighting-color take, with their own
	/// alpha; <see cref="Color.Empty"/> keeps their colours.
	/// </summary>
	public Color Tint { get; init; }
}
