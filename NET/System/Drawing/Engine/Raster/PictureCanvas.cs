// Copyright (c) Ice Tea Group LLC.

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
internal abstract class PictureCanvas : RemotePixels
{
	/// <summary>Starts a shape.</summary>
	/// <param name="paint">The colours, or <see langword="null"/> for a solid colour. Not used after <see cref="End"/>.</param>
	/// <param name="solid">The solid colour, premultiplied.</param>
	/// <param name="opaque">Whether every colour is opaque.</param>
	/// <param name="copy">Whether the colours replace the pixels instead of being blended over them.</param>
	/// <param name="gamma">Whether to blend in linear light (<see cref="GammaMath"/>).</param>
	public abstract void Begin(IPaintSource? paint, uint solid, bool opaque, bool copy, bool gamma);

	/// <summary>Adds a rectangle with one coverage.</summary>
	public abstract void Fill(int x, int y, int width, int height, byte coverage);

	/// <summary>Adds a rectangle with a coverage for every pixel, in rows <paramref name="stride"/> bytes apart.</summary>
	public abstract void Mask(int x, int y, int width, int height, ReadOnlySpan<byte> coverage, int stride);

	/// <summary>Adds a glyph to blend by channel (<see cref="Compositor.BlendTextMask"/>); its colour is solid.</summary>
	/// <param name="glyph">The glyph.</param>
	public abstract void Text(in TextMask glyph);

	/// <summary>Completes the shape.</summary>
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
