// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.Png;

/// <summary>
/// The frames of an animated PNG (<see cref="PngDecoder.OpenAnimation"/>), decoded on demand: one 32bpp ARGB canvas per
/// frame. Requesting the frames in order costs one frame decode each; going back restarts from the first frame. Only
/// the canvas is kept between calls. Not thread-safe.
/// </summary>
internal abstract class PngFrameSource
{
	/// <summary>Initializes a new instance of the <see cref="PngFrameSource"/> class.</summary>
	/// <param name="properties">The property items.</param>
	protected PngFrameSource(List<PropertyEntry> properties) => this.Properties = properties;

	/// <summary>Gets the property items of the file, with the frame delays (1/100 s) and the loop count (0 = forever).</summary>
	public IReadOnlyList<PropertyEntry> Properties { get; }

	/// <summary>Gets the number of frames (more than one).</summary>
	public abstract int FrameCount { get; }

	/// <summary>Decodes a frame.</summary>
	/// <param name="index">The frame index.</param>
	/// <returns>A new buffer.</returns>
	public abstract PixelBuffer DecodeFrame(int index);
}
