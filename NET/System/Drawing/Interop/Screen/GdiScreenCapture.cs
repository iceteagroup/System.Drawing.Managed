// Copyright (c) Ice Tea Group LLC.

using System.Runtime.Versioning;

namespace System.Drawing.Interop.Screen;

/// <summary>
/// The screen capture of Windows as a backend of the managed path: GDI's <c>BitBlt</c> from the screen into a DIB
/// section. <c>CopyFromScreen</c> uses it on Windows when a <see cref="ScreenCoordinateConverter"/> scales the source
/// (the block is resampled); otherwise it blits to the target's device context directly, with every raster operation.
/// </summary>
[SupportedOSPlatform("windows6.1")]
internal sealed class GdiScreenCapture : IScreenCaptureBackend
{
	/// <summary>Gets the instance.</summary>
	public static GdiScreenCapture Instance { get; } = new();

	/// <inheritdoc/>
	public string Name => "Windows";

	/// <inheritdoc/>
	public void Capture(Rectangle source, Span<uint> pixels) => GdiHandles.CaptureScreen(source, pixels);
}
