// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Geometry;
using System.Drawing.Svg.Paint;
using System.Drawing.Svg.Styling;
using System.Drawing.Svg.Text;

namespace System.Drawing.Svg.Rendering;

/// <summary>Parses a value; returns false when the text is invalid.</summary>
/// <typeparam name="T">The value type.</typeparam>
/// <param name="text">The text to parse.</param>
/// <param name="value">The parsed value.</param>
/// <returns>True on success.</returns>
internal delegate bool SvgTryParse<T>(string? text, out T value);

/// <summary>Builds the geometry of a shape element (see <see cref="SvgShapeBuilder.Build(SvgElement, in SvgLengthContext)"/>).</summary>
internal delegate SvgPath? SvgBuildShape(SvgElement element, in SvgLengthContext context);

/// <summary>See <see cref="SvgPaintServer.TryGetSolidColor"/>.</summary>
internal delegate bool SvgTryGetSolidColor(SvgElement element, out Color solidColor, out bool paintsNothing);

/// <summary>See <see cref="SvgPaintServer.Render"/>.</summary>
internal delegate SvgPixelBuffer? SvgRenderPaint(SvgElement server, in SvgPaintContext context);

/// <summary>See <see cref="SvgFilterEngine.GetFilterRegion"/>.</summary>
internal delegate RectangleF? SvgGetFilterRegion(SvgElement filter, in SvgFilterContext context);

/// <summary>See <see cref="SvgFilterEngine.Apply"/>.</summary>
internal delegate SvgPixelBuffer? SvgApplyFilter(SvgElement filter, in SvgFilterContext context);

/// <summary>
/// The operations the renderer needs from the other pipeline stages (styling, geometry, paint servers,
/// filters, text). <see cref="Default"/> binds them to the real implementations.
/// </summary>
/// <remarks>
/// This is the renderer's only seam: unit tests replace single operations with fakes, so the renderer can be
/// tested before (and independently from) the other stages. The instance is immutable and shared across threads.
/// </remarks>
internal sealed class SvgRenderServices
{
	/// <summary>Gets the services bound to the real pipeline stages.</summary>
	public static SvgRenderServices Default { get; } = new SvgRenderServices();

	/// <summary>Gets the length resolver (<see cref="SvgValueParser.ResolveLength"/>).</summary>
	public Func<SvgLength, SvgLengthContext, SvgLengthAxis, float> ResolveLength { get; init; } = static (length, context, axis) => SvgValueParser.ResolveLength(length, context, axis);

	/// <summary>Gets the length parser (<see cref="SvgValueParser.TryParseLength"/>).</summary>
	public SvgTryParse<SvgLength> TryParseLength { get; init; } = SvgValueParser.TryParseLength;

	/// <summary>Gets the number parser (<see cref="SvgValueParser.TryParseNumber"/>).</summary>
	public SvgTryParse<float> TryParseNumber { get; init; } = SvgValueParser.TryParseNumber;

	/// <summary>Gets the style resolver for shadow instances (<see cref="StyleResolver.Compute"/>).</summary>
	public Func<SvgElement, ComputedStyle, StyleDefaults, ComputedStyle> ComputeStyle { get; init; } = StyleResolver.Compute;

	/// <summary>Gets the transform list parser (<see cref="SvgGeometryParser.ParseTransform"/>).</summary>
	public Func<string?, Matrix3x2?> ParseTransform { get; init; } = SvgGeometryParser.ParseTransform;

	/// <summary>Gets the viewBox parser (<see cref="SvgGeometryParser.ParseViewBox"/>).</summary>
	public Func<string?, RectangleF?> ParseViewBox { get; init; } = SvgGeometryParser.ParseViewBox;

	/// <summary>Gets the preserveAspectRatio parser (<see cref="SvgGeometryParser.ParsePreserveAspectRatio"/>).</summary>
	public Func<string?, SvgPreserveAspectRatio> ParsePreserveAspectRatio { get; init; } = SvgGeometryParser.ParsePreserveAspectRatio;

	/// <summary>Gets the viewBox to viewport mapping (<see cref="SvgPreserveAspectRatio.GetTransform"/>).</summary>
	public Func<SvgPreserveAspectRatio, RectangleF, RectangleF, Matrix3x2> ViewBoxTransform { get; init; } = static (par, viewBox, viewport) => par.GetTransform(viewBox, viewport);

	/// <summary>Gets the shape builder (<see cref="SvgShapeBuilder.Build(SvgElement, in SvgLengthContext)"/>).</summary>
	public SvgBuildShape BuildShape { get; init; } = SvgShapeBuilder.Build;

	/// <summary>Gets <see cref="SvgPath.ToGraphicsPath"/>.</summary>
	public Func<SvgPath, FillMode, GraphicsPath> ToGraphicsPath { get; init; } = static (path, mode) => path.ToGraphicsPath(mode);

	/// <summary>Gets <see cref="SvgPath.Transform"/>.</summary>
	public Func<SvgPath, Matrix3x2, SvgPath> TransformPath { get; init; } = static (path, matrix) => path.Transform(matrix);

	/// <summary>Gets <see cref="SvgPath.GetBounds"/>.</summary>
	public Func<SvgPath, Matrix3x2?, RectangleF> GetPathBounds { get; init; } = static (path, matrix) => path.GetBounds(matrix);

	/// <summary>Gets <see cref="SvgPath.GetLength"/>.</summary>
	public Func<SvgPath, float> GetPathLength { get; init; } = static path => path.GetLength();

	/// <summary>Gets <see cref="SvgShapeBuilder.GetPathLengthScale"/>.</summary>
	public Func<SvgElement, SvgPath, float> GetPathLengthScale { get; init; } = SvgShapeBuilder.GetPathLengthScale;

	/// <summary>Gets <see cref="SvgPath.GetVertices"/>.</summary>
	public Func<SvgPath, IReadOnlyList<SvgPathVertex>> GetPathVertices { get; init; } = static path => path.GetVertices();

	/// <summary>Gets <see cref="SvgPaintServer.TryGetSolidColor"/>.</summary>
	public SvgTryGetSolidColor TryGetSolidColor { get; init; } = SvgPaintServer.TryGetSolidColor;

	/// <summary>Gets <see cref="SvgPaintServer.Render"/>.</summary>
	public SvgRenderPaint RenderPaint { get; init; } = SvgPaintServer.Render;

	/// <summary>Gets <see cref="SvgFilterEngine.GetFilterRegion"/>.</summary>
	public SvgGetFilterRegion GetFilterRegion { get; init; } = SvgFilterEngine.GetFilterRegion;

	/// <summary>Gets <see cref="SvgFilterEngine.Apply"/>.</summary>
	public SvgApplyFilter ApplyFilter { get; init; } = SvgFilterEngine.Apply;

	/// <summary>Gets <see cref="SvgTextLayout.Layout"/>.</summary>
	public Func<SvgElement, SvgTextLayoutContext, IReadOnlyList<SvgTextRun>> LayoutText { get; init; } = SvgTextLayout.Layout;

	/// <summary>Gets the loader for SVG documents embedded as <c>data:</c> URIs in &lt;image&gt; (<see cref="SvgDocumentLoader.LoadNested"/>).</summary>
	public Func<Stream, SvgLoadOptions, Uri, SvgDocumentModel> LoadNestedDocument { get; init; } = SvgDocumentLoader.LoadNested;
}
