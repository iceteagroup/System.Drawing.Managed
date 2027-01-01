// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Raster;

/// <summary>
/// The pixels of a bitmap whose drawing goes to the GPU (<see cref="PixelAccelerator.TryOpen"/>): the
/// <see cref="Compositor"/> rasterizes and clips every shape as always, and hands its coverage to the canvas instead of
/// blending it.
/// </summary>
/// <remarks>
/// Between <see cref="Begin"/> and <see cref="End"/> the coverage of one shape arrives, inside the target and with no
/// pixel twice. The canvas draws the shapes in the order they came.
/// </remarks>
internal abstract class PictureCanvas : RemotePixels, IShapeCanvas
{
	/// <inheritdoc/>
	public abstract Rectangle Bounds { get; }

	/// <summary>Gets the number of pixels the shapes covered since the pixels moved out, without those of a clear; those of a blur count several times.</summary>
	public abstract long PaintedPixels { get; }

	/// <inheritdoc/>
	public abstract void Begin(IPaintSource? paint, uint solid, bool opaque, bool copy, bool gamma, bool additive);

	/// <inheritdoc/>
	public abstract void Fill(int x, int y, int width, int height, byte coverage);

	/// <inheritdoc/>
	public abstract void Mask(int x, int y, int width, int height, ReadOnlySpan<byte> coverage, int stride);

	/// <summary>
	/// Makes the next rectangles of the shape, up to <see cref="EndShape"/>, those the GPU calculates the coverage of
	/// <paramref name="shape"/> in. The shape neither replaces pixels nor blends in linear light.
	/// </summary>
	public abstract void BeginShape(in CanvasShape shape);

	/// <summary>Makes the next shape, of one colour, leave its coverage for <see cref="TakeCoverage"/>.</summary>
	public abstract void KeepCoverage();

	/// <summary>Returns the coverage of the shape after <see cref="KeepCoverage"/>, and its bytes.</summary>
	public abstract object? TakeCoverage(out long size);

	/// <summary>Adds the coverage of an earlier shape to one that has none yet.</summary>
	/// <returns><see langword="false"/> when nothing was added: the shape has to be rasterized.</returns>
	public abstract bool TryAddCoverage(object coverage);

	/// <summary>Adds the stroke of a line to the shape, whose colour is opaque and replaces or hides the pixels.</summary>
	/// <param name="lines">The points, in device coordinates.</param>
	/// <param name="style">The pen.</param>
	/// <param name="limit">The pixels that may change.</param>
	public abstract void Stroke(Polylines lines, in CanvasStroke style, Rectangle limit);

	/// <summary>
	/// Makes the next rectangles of the shape, up to <see cref="EndShape"/>, those the GPU blurs a coverage in.
	/// </summary>
	/// <param name="area">The device pixels of the coverage; it is zero outside.</param>
	/// <param name="coverage">The coverage, from the first pixel of the area.</param>
	/// <param name="stride">The bytes between two rows.</param>
	/// <param name="deviation">The standard deviation in pixels.</param>
	/// <returns><see langword="false"/> when it is too large for the GPU.</returns>
	public abstract bool BeginBlur(Rectangle area, ReadOnlySpan<byte> coverage, int stride, float deviation);

	/// <summary>Adds the pixels whose centres are in a parallelogram.</summary>
	/// <param name="corner">A corner, in pixels from the upper left corner of the first one.</param>
	/// <param name="right">The next corner.</param>
	/// <param name="down">The corner on the other side.</param>
	/// <param name="area">The pixels of the target around it.</param>
	public abstract void Box(PointF corner, PointF right, PointF down, Rectangle area);

	/// <summary>Makes the next rectangles have the coverage they are given.</summary>
	public abstract void EndShape();

	/// <summary>Adds a glyph to blend by channel (<see cref="Compositor.BlendTextMask"/>); its colour is solid.</summary>
	/// <param name="glyph">The glyph.</param>
	public abstract void Text(in TextMask glyph);

	/// <summary>Multiplies the pixels by the alpha of a mask of the same size, when the GPU holds that too or it is blank.</summary>
	/// <returns><see langword="false"/> when nothing changed.</returns>
	public abstract bool TryKeepInside(PixelBuffer mask);

	/// <inheritdoc/>
	public abstract void End();
}

/// <summary>A glyph to blend channel by channel, cut to the clip.</summary>
internal readonly ref struct TextMask
{
	/// <summary>Gets the device pixels.</summary>
	public Rectangle Area { get; init; }

	/// <summary>Gets the coverage, <see cref="Channels"/> bytes per pixel, from the first pixel of the area.</summary>
	public ReadOnlySpan<byte> Coverage { get; init; }

	/// <summary>Gets the grayscale coverage, from the first pixel of the area.</summary>
	public ReadOnlySpan<byte> Gray { get; init; }

	/// <summary>Gets the pixels between two rows of the coverages.</summary>
	public int Stride { get; init; }

	/// <summary>Gets the values per pixel, 1 or 3.</summary>
	public int Channels { get; init; }

	/// <summary>Gets a value indicating whether the subpixels are blue, green, red.</summary>
	public bool Bgr { get; init; }

	/// <summary>Gets the tables of the text gamma, or <see langword="null"/>.</summary>
	public TextGammaTable? Gamma { get; init; }

	/// <summary>Gets the table of the enhanced contrast, or <see langword="null"/>.</summary>
	public byte[]? Contrast { get; init; }

	/// <summary>Gets the straight colour.</summary>
	public uint Color { get; init; }
}
