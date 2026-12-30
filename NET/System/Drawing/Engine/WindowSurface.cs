// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;

namespace System.Drawing.Engine;

/// <summary>Shows pictures of a <see cref="PixelAccelerator"/> in a window.</summary>
internal abstract class WindowSurface : IDisposable
{
	/// <summary>Shows a picture.</summary>
	/// <returns><see cref="PresentResult.InMemory"/> when the window cannot have it.</returns>
	public abstract PresentResult Show(RemotePixels pixels);

	/// <inheritdoc/>
	public abstract void Dispose();
}
