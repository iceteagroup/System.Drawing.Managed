// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Rendering;

/// <summary>What a traversal produces.</summary>
internal enum RenderMode : byte
{
	/// <summary>Draws onto <see cref="RenderState.Surface"/>.</summary>
	Paint,

	/// <summary>
	/// Accumulates a conservative bounding box of everything that would be painted, in the space of
	/// <see cref="RenderState.Transform"/> (device pixels for layers): stroke, markers and filter regions included.
	/// </summary>
	DeviceBounds,

	/// <summary>
	/// Accumulates the object bounding box (fill geometry only) in the space of <see cref="RenderState.Transform"/>.
	/// </summary>
	ObjectBBox,

	/// <summary>
	/// Draws clip coverage: shapes and text filled opaque white with clip-rule, no stroke, no effects.
	/// Used for the children of &lt;clipPath&gt;.
	/// </summary>
	Clip,
}

/// <summary>
/// A drawing target: a <see cref="Graphics"/> whose pixel grid is the space that
/// <see cref="RenderState.Transform"/> maps to (the caller's device pixels, or an offscreen layer).
/// </summary>
internal sealed class RenderSurface
{
	/// <summary>
	/// Wraps <paramref name="graphics"/> and selects the browser-like drawing settings on it. The library follows GDI+
	/// by default; the renderer opts in for its own drawing only. The caller's graphics is restored by
	/// <see cref="SvgRenderer"/> (Save/Restore keeps these settings), offscreen layers are discarded.
	/// </summary>
	/// <param name="graphics">The graphics to draw on.</param>
	public RenderSurface(Graphics graphics)
	{
		this.Graphics = graphics;
		// Exact-area antialiasing instead of the GDI+ 8x4 box filter (smoother edges, as browsers draw).
		graphics.UseBoxFilter = false;

		// The image pixel-centre convention that renders closer to browsers than the GDI+ one.
		graphics.ImagePixelConvention = global::System.Drawing.Drawing2D.ImagePixelConvention.Legacy;
	}

	/// <summary>Gets the graphics to draw on.</summary>
	public Graphics Graphics { get; }

	/// <summary>Sets the world transform of the graphics (user space → surface pixels).</summary>
	public void SetTransform(Matrix3x2 matrix)
	{
		// The elements directly, without the two Matrix objects (finalizable) of the Transform setter. The setter's
		// validation is kept: a non-finite or singular matrix throws as Matrix.IsInvertible makes it throw.
		if (!MathCompat.IsFinite(matrix.M11) || !MathCompat.IsFinite(matrix.M12) || !MathCompat.IsFinite(matrix.M21) || !MathCompat.IsFinite(matrix.M22)
			|| !MathCompat.IsFinite(matrix.M31) || !MathCompat.IsFinite(matrix.M32)
			|| !(MathF.Abs((matrix.M11 * matrix.M22) - (matrix.M21 * matrix.M12)) >= float.Epsilon))
		{
			throw new ArgumentException("Parameter is not valid.", nameof(matrix));
		}

		this.Graphics.TransformElements = matrix;
	}

	/// <summary>Sets the world transform to identity, so that coordinates are surface pixels.</summary>
	public void SetPixelSpace() => this.Graphics.ResetTransform();

	/// <summary>Sets the antialiasing mode.</summary>
	public void SetAntialias(bool antialias)
		=> this.Graphics.SmoothingMode = antialias ? SmoothingMode.AntiAlias : SmoothingMode.None;
}

/// <summary>
/// Collects a bounding box (see <see cref="RenderMode.DeviceBounds"/> and <see cref="RenderMode.ObjectBBox"/>).
/// </summary>
internal sealed class BoundsAccumulator
{
	private float minX = float.PositiveInfinity;
	private float minY = float.PositiveInfinity;
	private float maxX = float.NegativeInfinity;
	private float maxY = float.NegativeInfinity;

	/// <summary>Gets a value indicating whether nothing was added.</summary>
	public bool IsEmpty => this.minX > this.maxX || this.minY > this.maxY;

	/// <summary>Gets the union of everything added (empty rectangle when nothing).</summary>
	public RectangleF Bounds => this.IsEmpty ? RectangleF.Empty : RectangleF.FromLTRB(this.minX, this.minY, this.maxX, this.maxY);

	/// <summary>Adds a rectangle. Rectangles with NaN coordinates are ignored; zero-size rectangles count (lines have a bbox).</summary>
	public void Add(RectangleF rect)
	{
		if (float.IsNaN(rect.X) || float.IsNaN(rect.Y) || float.IsNaN(rect.Width) || float.IsNaN(rect.Height) || rect.Width < 0 || rect.Height < 0)
		{
			return;
		}

		this.minX = Math.Min(this.minX, rect.Left);
		this.minY = Math.Min(this.minY, rect.Top);
		this.maxX = Math.Max(this.maxX, rect.Right);
		this.maxY = Math.Max(this.maxY, rect.Bottom);
	}
}

/// <summary>
/// The paint of the element that references a marker, for <c>context-fill</c> / <c>context-stroke</c> (SVG 2).
/// </summary>
/// <param name="Fill">The context element's fill.</param>
/// <param name="Stroke">The context element's stroke.</param>
/// <param name="Style">The context element's style (opacity of the paints).</param>
/// <param name="ObjectBoundingBox">The context element's bounding box in its user space.</param>
/// <param name="UserToMarker">Maps the context element's user space to the marker content's user space (for paint servers).</param>
internal sealed record ContextPaint(SvgPaint Fill, SvgPaint Stroke, ComputedStyle Style, RectangleF ObjectBoundingBox, Matrix3x2 UserToMarker);

/// <summary>
/// The per-element traversal state. Immutable; children get modified copies with <c>with</c>.
/// </summary>
internal readonly record struct RenderState
{
	/// <summary>Gets the traversal mode.</summary>
	public RenderMode Mode { get; init; }

	/// <summary>Gets the drawing target (Paint and Clip modes).</summary>
	public RenderSurface? Surface { get; init; }

	/// <summary>Gets the bounds sink (DeviceBounds and ObjectBBox modes).</summary>
	public BoundsAccumulator? Bounds { get; init; }

	/// <summary>Gets the transform from the current user space to the surface pixels (or the measured space).</summary>
	public Matrix3x2 Transform { get; init; }

	/// <summary>Gets the area of the surface that can still be painted (surface pixels): the surface clipped by every active fast-path clip.</summary>
	public Rectangle ClipBounds { get; init; }

	/// <summary>Gets the width of the nearest viewport in user units (for percentages).</summary>
	public float ViewportWidth { get; init; }

	/// <summary>Gets the height of the nearest viewport in user units (for percentages).</summary>
	public float ViewportHeight { get; init; }

	/// <summary>Gets a value indicating whether the traversal is inside a &lt;use&gt; shadow tree (styles are recomputed with the shadow parent).</summary>
	public bool InShadow { get; init; }

	/// <summary>Gets the context paint for markers, or null.</summary>
	public ContextPaint? Context { get; init; }

	/// <summary>Gets an opacity folded into the paint of a single shape (group opacity optimization), 1 otherwise.</summary>
	public float OpacityFactor { get; init; }

	/// <summary>Gets the element being instantiated as the root of a use shadow tree (its display is ignored for symbols).</summary>
	public SvgElement? UseTarget { get; init; }

	/// <summary>Gets the width of the referencing &lt;use&gt; (user units) for a symbol / svg <see cref="UseTarget"/>, or NaN.</summary>
	public float UseWidth { get; init; }

	/// <summary>Gets the height of the referencing &lt;use&gt; (user units) for a symbol / svg <see cref="UseTarget"/>, or NaN.</summary>
	public float UseHeight { get; init; }

	/// <summary>Gets the outermost &lt;svg&gt; of the document being rendered; it is placed into <see cref="DocumentViewport"/>.</summary>
	public SvgElement? DocumentRoot { get; init; }

	/// <summary>Gets the viewport of <see cref="DocumentRoot"/>, in the current user space.</summary>
	public RectangleF DocumentViewport { get; init; }

	/// <summary>Gets a preserveAspectRatio that overrides the root's own (SVG documents referenced by &lt;image&gt;), or null.</summary>
	public Geometry.SvgPreserveAspectRatio? DocumentPreserveAspectRatio { get; init; }

	/// <summary>
	/// Gets the position, in the parent container's child list, of the element being rendered, with the chain of its
	/// ancestors' positions (for the SVG 1.1 BackgroundImage filter input); null outside an <c>enable-background: new</c> scope.
	/// </summary>
	public BackgroundFrame? Background { get; init; }

	/// <summary>
	/// Gets the position of the pixel origin of <see cref="Surface"/> in the pixels of the outermost surface
	/// (offscreen layers created by <see cref="LayerCompositor.RenderToBuffer"/> are offset by their bounds).
	/// </summary>
	public Point SurfaceOffset { get; init; }

	/// <summary>Gets a value indicating whether the state measures instead of painting.</summary>
	public bool IsMeasuring => this.Mode == RenderMode.DeviceBounds || this.Mode == RenderMode.ObjectBBox;
}
