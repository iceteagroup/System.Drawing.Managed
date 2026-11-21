// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public sealed partial class Graphics
{
	/// <summary>
	/// Gets the image this <see cref="Graphics"/> draws on.
	/// </summary>
	internal Image TargetImage => this.image;

	/// <summary>
	/// Gets the pixels this <see cref="Graphics"/> draws into. The metafile player reads and writes the destination
	/// pixels through it to emulate the GDI raster operations (ROP2, ternary ROPs and flood fill), which need the
	/// destination. Drawing is written to the buffer immediately, so it is always current. A graphics that records
	/// into a metafile has no pixels: <see langword="null"/> (the raster operations that read the destination are not
	/// emulated then).
	/// </summary>
	internal PixelBuffer? TargetBuffer => this.recorder is null ? this.image.GetDrawingBuffer() : null;
}
