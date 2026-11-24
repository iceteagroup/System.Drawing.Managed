// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;

namespace System.Drawing.Interop.Screen;

/// <summary>
/// Reads a rectangle of the desktop into 32 bpp pixels: the screen capture of <c>Graphics.CopyFromScreen</c> outside
/// Windows.
/// </summary>
internal interface IScreenCaptureBackend
{
	/// <summary>Gets the name of the backend, for messages ("X11", "macOS").</summary>
	string Name { get; }

	/// <summary>
	/// Reads the pixels of <paramref name="source"/>, in the backend's screen coordinates, into
	/// <paramref name="pixels"/>: <c>source.Width * source.Height</c> opaque <see cref="PixelFormat.Format32bppArgb"/>
	/// values, row by row. Pixels of the rectangle that no screen covers are opaque black.
	/// </summary>
	/// <param name="source">The rectangle, not empty.</param>
	/// <param name="pixels">The pixels, filled with opaque black on entry.</param>
	/// <exception cref="PlatformNotSupportedException">The desktop cannot be captured.</exception>
	/// <exception cref="UnauthorizedAccessException">The user did not allow screen capture (macOS).</exception>
	void Capture(Rectangle source, Span<uint> pixels);
}
