// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine;

/// <summary>Shows pictures of a <see cref="PixelAccelerator"/> in a window.</summary>
internal abstract class WindowSurface : IDisposable
{
	/// <summary>Shows a picture.</summary>
	/// <returns><see cref="SurfaceResult.Unavailable"/> when the window cannot have it.</returns>
	public abstract SurfaceResult Show(RemotePixels pixels);

	/// <inheritdoc/>
	public abstract void Dispose();
}
