// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing.Engine;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Imaging;

/// <summary>
/// Shows bitmaps in a window directly from the GPU, without a copy to memory, while the package
/// <c>IceTeaGroup.SystemDrawing-NT.Gpu</c> holds their pixels there. It is meant for the code that puts finished pictures on
/// the screen; without that package <see cref="TryPresent(Bitmap)"/> never shows anything. This is an extension of
/// System.Drawing.Managed.
/// </summary>
/// <remarks>
/// Use it from one thread at a time, and dispose it before the window or layer goes away. A bitmap over memory of the
/// caller (<c>scan0</c>) keeps its pixels on the GPU from the first call with it: the memory has them only while
/// <see cref="Bitmap.LockBits(Rectangle, ImageLockMode, PixelFormat)"/> locks them.
/// </remarks>
public sealed class WindowPresenter : IDisposable
{
	private readonly WindowTarget target;
	private WindowSurface? surface;
	private bool disposed;

	private WindowPresenter(WindowTarget target) => this.target = target;

	/// <summary>Creates a presenter for a <c>CAMetalLayer</c> of macOS, whose drawable size it sets.</summary>
	/// <param name="layer">The layer. The presenter keeps no reference to it.</param>
	/// <param name="opaque">Whether the layer ignores the alpha of the bitmaps.</param>
	/// <returns>The presenter.</returns>
	/// <exception cref="ArgumentException"><paramref name="layer"/> is zero.</exception>
	public static WindowPresenter ForMetalLayer(IntPtr layer, bool opaque)
		=> new(new WindowTarget(WindowTargetKind.MetalLayer, NotZero(layer, nameof(layer)), IntPtr.Zero, opaque));

	/// <summary>Creates a presenter for a window of the X Window System.</summary>
	/// <param name="display">The connection, a <c>Display</c> of Xlib.</param>
	/// <param name="window">The window.</param>
	/// <param name="opaque">Whether the window ignores the alpha of the bitmaps.</param>
	/// <returns>The presenter.</returns>
	/// <exception cref="ArgumentException"><paramref name="display"/> or <paramref name="window"/> is zero.</exception>
	public static WindowPresenter ForX11Window(IntPtr display, IntPtr window, bool opaque)
		=> new(new WindowTarget(WindowTargetKind.X11Window, NotZero(window, nameof(window)), NotZero(display, nameof(display)), opaque));

	/// <summary>
	/// Creates a presenter for a surface of Wayland. It attaches a buffer and commits the surface for each picture, with
	/// what the caller has set for the next commit. Dispose it before another buffer is attached.
	/// </summary>
	/// <param name="display">The connection, a <c>wl_display</c> of libwayland-client.</param>
	/// <param name="surface">The <c>wl_surface</c>.</param>
	/// <param name="opaque">Whether the surface ignores the alpha of the bitmaps.</param>
	/// <returns>The presenter.</returns>
	/// <exception cref="ArgumentException"><paramref name="display"/> or <paramref name="surface"/> is zero.</exception>
	public static WindowPresenter ForWaylandSurface(IntPtr display, IntPtr surface, bool opaque)
		=> new(new WindowTarget(WindowTargetKind.WaylandSurface, NotZero(surface, nameof(surface)), NotZero(display, nameof(display)), opaque));

	/// <summary>
	/// Creates a presenter for a window of Windows. It shows the bitmaps over what GDI draws in the window, and below its
	/// child windows, until it is disposed.
	/// </summary>
	/// <param name="hwnd">The window.</param>
	/// <param name="opaque">Whether the window ignores the alpha of the bitmaps.</param>
	/// <returns>The presenter.</returns>
	/// <exception cref="ArgumentException"><paramref name="hwnd"/> is zero.</exception>
	public static WindowPresenter ForWin32Window(IntPtr hwnd, bool opaque)
		=> new(new WindowTarget(WindowTargetKind.Win32Window, NotZero(hwnd, nameof(hwnd)), IntPtr.Zero, opaque));

	/// <summary>
	/// Returns whether <see cref="TryPresent(Bitmap)"/> is worth a call for a bitmap: the GPU holds its pixels, or lost them.
	/// </summary>
	/// <param name="bitmap">The bitmap.</param>
	/// <returns><see langword="false"/> when the pixels are in memory.</returns>
	public static bool CanPresent(Bitmap bitmap)
	{
		Arguments.ThrowIfNull(bitmap);
		PixelBuffer pixels = bitmap.RasterForMetadata;
		pixels.IsPresented = true;
		return pixels.Remote is not null || pixels.PixelsLost;
	}

	/// <summary>
	/// Moves pixels of a bitmap within an area, as scrolling does, when the GPU holds them. The pixels that the others leave
	/// keep their colors.
	/// </summary>
	/// <param name="bitmap">The bitmap.</param>
	/// <param name="area">The area: pixels that leave it are dropped.</param>
	/// <param name="dx">The distance to the right.</param>
	/// <param name="dy">The distance down.</param>
	/// <returns><see langword="false"/> when the pixels are in memory, where nothing changed.</returns>
	public static bool TryMovePixels(Bitmap bitmap, Rectangle area, int dx, int dy)
	{
		Arguments.ThrowIfNull(bitmap);
		return bitmap.RasterForMetadata.Remote is not null && bitmap.WritableRaster.Remote is { } remote && remote.TryMove(area, dx, dy);
	}

	/// <summary>Shows a whole bitmap in the window, one pixel of it on one of the window, if the GPU holds its pixels.</summary>
	/// <param name="bitmap">The bitmap. Its pixels stay on the GPU.</param>
	/// <returns>What happened: only after <see cref="PresentResult.Shown"/> the window has the picture.</returns>
	/// <exception cref="ObjectDisposedException">The presenter is disposed.</exception>
	public PresentResult TryPresent(Bitmap bitmap)
	{
		Arguments.ThrowIfNull(bitmap);
		return this.TryPresent(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
	}

	/// <summary>Shows a part of a bitmap, which fills the window, if the GPU holds its pixels.</summary>
	/// <param name="bitmap">The bitmap. Its pixels stay on the GPU.</param>
	/// <param name="area">The part, in pixels of the bitmap: as large as the window.</param>
	/// <returns>What happened: only after <see cref="PresentResult.Shown"/> the window has the picture.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="area"/> is empty or not within the bitmap.</exception>
	/// <exception cref="ObjectDisposedException">The presenter is disposed.</exception>
	public PresentResult TryPresent(Bitmap bitmap, Rectangle area)
	{
		Arguments.ThrowIfNull(bitmap);
		if (area.Width <= 0 || area.Height <= 0 || !new Rectangle(0, 0, bitmap.Width, bitmap.Height).Contains(area))
		{
			throw new ArgumentOutOfRangeException(nameof(area));
		}

		if (this.disposed)
		{
			throw new ObjectDisposedException(nameof(WindowPresenter));
		}

		PixelBuffer pixels = bitmap.RasterForMetadata;
		pixels.IsPresented = true;
		if (pixels.Remote is { } remote && PixelAccelerator.Current is { } accelerator)
		{
			this.surface ??= accelerator.CreateSurface(this.target);
			SurfaceResult result = this.surface.Show(remote, area);
			if (result != SurfaceResult.Unavailable)
			{
				pixels.KeptReads = 0;
				return result == SurfaceResult.Shown ? PresentResult.Shown : PresentResult.NotVisible;
			}
		}

		if (!pixels.PixelsLost)
		{
			return PresentResult.InMemory;
		}

		pixels.PixelsLost = false;
		return PresentResult.PixelsLost;
	}

	/// <summary>Detaches the presenter from the window.</summary>
	public void Dispose()
	{
		this.disposed = true;
		this.surface?.Dispose();
		this.surface = null;
	}

	private static IntPtr NotZero(IntPtr handle, string name) => handle != IntPtr.Zero ? handle : throw new ArgumentException("The handle is zero.", name);
}
