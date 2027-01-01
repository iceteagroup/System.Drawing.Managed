// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
/// <remarks>
/// The members WinForms uses beyond drawing: <see cref="Flush()"/>, <see cref="GetContextInfo(out PointF, out Region?)"/>,
/// <see cref="TransformElements"/> and <see cref="CopyFromScreen(Point, Point, Size, CopyPixelOperation)"/>.
/// </remarks>
public sealed partial class Graphics
{
	/// <summary>
	/// Gets or sets the elements of the world transformation of this <see cref="Graphics"/>, the same transformation
	/// as <see cref="Transform"/> without allocating a <see cref="Matrix"/>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned matrix is not invertible.</exception>
	public Matrix3x2 TransformElements
	{
		get
		{
			this.ThrowIfDisposed();
			return this.TransformElementsCore;
		}

		set
		{
			this.ThrowIfDisposed();
			if (!Matrix3x2.Invert(value, out _))
			{
				// GDI+ rejects a singular world transformation (as the Transform setter).
				throw new ArgumentException("Parameter is not valid.", nameof(value));
			}

			this.SettingRecorder?.SetWorldTransform(value);
			this.TransformElementsCore = value;
		}
	}

	/// <summary>
	/// Forces execution of all pending graphics operations and returns immediately without waiting for the operations
	/// to finish. This library draws synchronously, so there is nothing pending: the call only checks that the
	/// <see cref="Graphics"/> is not disposed.
	/// </summary>
	public void Flush() => this.Flush(FlushIntention.Flush);

	/// <summary>
	/// Forces execution of all pending graphics operations, waiting or not, as specified, to return before the
	/// operations finish. This library draws synchronously, so there is nothing pending: the call only checks that the
	/// <see cref="Graphics"/> is not disposed. Only a graphics card that draws whole pictures works while the program
	/// goes on: <see cref="FlushIntention.Sync"/> waits until it has drawn everything.
	/// </summary>
	/// <param name="intention">Whether the method returns immediately or waits for the operations to finish.</param>
	public void Flush(FlushIntention intention)
	{
		this.ThrowIfDisposed();
		this.FinishCanvas();
		if (intention == FlushIntention.Sync && Engine.DrawingExtras.Used)
		{
			this.compositor?.Target?.Remote?.Finish();
		}

		// A graphics of a device context or a window (Windows) copies what was drawn to it.
		this.FlushDeviceContext();
	}

	/// <summary>
	/// Gets the cumulative graphics context: an array of two objects, the cumulative clip (<see cref="Region"/>, in the
	/// current world coordinates) and the cumulative transformation (<see cref="Matrix"/>).
	/// </summary>
	/// <returns>An <see cref="object"/> array with the <see cref="Region"/> and the <see cref="Matrix"/>.</returns>
	/// <remarks>The values follow the rules of <see cref="GetContextInfo(out PointF, out Region?)"/>.</remarks>
#if NET
	[Obsolete("Use the Graphics.GetContextInfo overloads that accept arguments for better performance and fewer allocations.", DiagnosticId = "SYSLIB0016", UrlFormat = "https://aka.ms/dotnet-warnings/{0}")]
#else
	[Obsolete("Use the Graphics.GetContextInfo overloads that accept arguments for better performance and fewer allocations.")]
#endif
	[EditorBrowsable(EditorBrowsableState.Advanced)]
	public object GetContextInfo()
	{
		this.ThrowIfDisposed();
		return new object[] { this.GetCumulativeClip(), new Matrix(this.GetCumulativeTransform()) };
	}

	/// <summary>
	/// Gets the cumulative offset: the translation of the world transformation and of the enclosing containers.
	/// </summary>
	/// <param name="offset">The cumulative offset.</param>
	/// <remarks>The rule is that of <see cref="GetContextInfo(out PointF, out Region?)"/>.</remarks>
	[EditorBrowsable(EditorBrowsableState.Advanced)]
	public void GetContextInfo(out PointF offset)
	{
		this.ThrowIfDisposed();
		Matrix3x2 transform = this.GetCumulativeTransform();
		offset = new PointF(transform.M31, transform.M32);
	}

	/// <summary>
	/// Gets the cumulative offset and clip region: the translation of the world transformation and of the enclosing
	/// containers, and the clip intersected with the clips of the enclosing containers.
	/// </summary>
	/// <param name="offset">The cumulative offset.</param>
	/// <param name="clip">The cumulative clip region, or <see langword="null"/> if it is infinite.</param>
	/// <remarks>
	/// <para>
	/// The rules, measured on GDI+ (System.Drawing.Common 9 on Windows, corpus case misc/get-context-info):
	/// </para>
	/// <list type="bullet">
	/// <item>The offset is the translation of the world transformation of the current level with the translation of
	/// each saved level prepended: each enclosing container and each <see cref="Save"/> state, with the translation
	/// of the world transformation when it was saved. Inside a container begun under a translation of (3, 4), a local
	/// transformation <c>Translate(10, 20); Scale(2, 2)</c> gives (16, 28), the translation (3, 4) scaled by the local
	/// transformation, not the device offset (13, 24). A Save does not reset the transformation, so its translation
	/// counts twice: <c>Translate(3, 4); Save(); Translate(10, 20); Scale(2, 2)</c> gives (13, 24) + 2 (3, 4) =
	/// (19, 32).</item>
	/// <item>The clip is the clip drawing uses (the containers' clips included) in the current world coordinates,
	/// through the real world to device transformation; an empty clip is an empty rectangle at the device origin
	/// (its bounds are the device origin in world coordinates).</item>
	/// </list>
	/// </remarks>
	[EditorBrowsable(EditorBrowsableState.Advanced)]
	public void GetContextInfo(out PointF offset, out Region? clip)
	{
		this.GetContextInfo(out offset);
		Region cumulative = this.GetCumulativeClip();
		if (cumulative.IsInfinite())
		{
			cumulative.Dispose();
			clip = null;
		}
		else
		{
			clip = cumulative;
		}
	}

	/// <summary>
	/// Returns the transformation of <see cref="GetContextInfo(out PointF, out Region?)"/>: the world transformation
	/// of the current level with the translation of each saved level (containers and Save states) prepended.
	/// </summary>
	/// <returns>The cumulative transformation.</returns>
	private Matrix3x2 GetCumulativeTransform()
	{
		Matrix3x2 transform = this.TransformElementsCore;
		// Every saved level counts, Save states as well as containers (save-only, save-in-container).
		foreach ((MarshalByRefObject _, GraphicsContainer snapshot) in this.stateStack)
		{
			PointF offset = snapshot.TransformOffset;
			transform = Matrix3x2.CreateTranslation(offset.X, offset.Y) * transform;
		}

		return transform;
	}

	/// <summary>
	/// Returns the clip of <see cref="GetContextInfo(out PointF, out Region?)"/>: the clip drawing uses, containers
	/// included, in the current world coordinates.
	/// </summary>
	/// <returns>A new region.</returns>
	private Region GetCumulativeClip()
	{
		Region effective = this.EffectiveClip;

		// GDI+ returns an empty clip as an empty rectangle at the device origin, which the world mapping moves.
		Region clip = effective.IsEmpty() ? new Region(RectangleF.Empty) : effective.Clone();
		if (Matrix3x2.Invert(this.GetWorldToDevice(), out Matrix3x2 inverse))
		{
			clip.Transform(inverse);
		}

		return clip;
	}

	/// <summary>
	/// Performs a bit-block transfer of color data from the screen to the drawing surface of this
	/// <see cref="Graphics"/>, with <see cref="CopyPixelOperation.SourceCopy"/>.
	/// </summary>
	/// <param name="upperLeftSource">The point at the upper-left corner of the source rectangle, in the platform's screen
	/// coordinates, or the host's when <see cref="ScreenCoordinateConverter.Current"/> is set.</param>
	/// <param name="upperLeftDestination">The point at the upper-left corner of the destination rectangle, in device pixels.</param>
	/// <param name="blockRegionSize">The size of the area to be transferred.</param>
	/// <remarks>See <see cref="CopyFromScreen(int, int, int, int, Size, CopyPixelOperation)"/> for the platforms,
	/// the permissions and the coordinates.</remarks>
	/// <exception cref="ArgumentException">The <see cref="Graphics"/> is disposed.</exception>
	/// <exception cref="PlatformNotSupportedException">The desktop cannot be captured: a platform without screen capture
	/// (Android, iOS, browsers), a session without a display, or a Wayland session without the desktop
	/// portal.</exception>
	/// <exception cref="UnauthorizedAccessException">macOS: the application does not have the Screen Recording
	/// permission. Wayland: the user denied the screenshot.</exception>
	/// <exception cref="NotSupportedException">Outside Windows: the target is not a <see cref="Bitmap"/>.</exception>
	public void CopyFromScreen(Point upperLeftSource, Point upperLeftDestination, Size blockRegionSize)
		=> this.CopyFromScreen(upperLeftSource.X, upperLeftSource.Y, upperLeftDestination.X, upperLeftDestination.Y, blockRegionSize, CopyPixelOperation.SourceCopy);

	/// <summary>
	/// Performs a bit-block transfer of color data from the screen to the drawing surface of this
	/// <see cref="Graphics"/>.
	/// </summary>
	/// <param name="upperLeftSource">The point at the upper-left corner of the source rectangle, in the platform's screen
	/// coordinates, or the host's when <see cref="ScreenCoordinateConverter.Current"/> is set.</param>
	/// <param name="upperLeftDestination">The point at the upper-left corner of the destination rectangle, in device pixels.</param>
	/// <param name="blockRegionSize">The size of the area to be transferred.</param>
	/// <param name="copyPixelOperation">How the source colors combine with the destination colors.</param>
	/// <remarks>See <see cref="CopyFromScreen(int, int, int, int, Size, CopyPixelOperation)"/> for the platforms,
	/// the permissions and the coordinates.</remarks>
	/// <exception cref="ArgumentException">The <see cref="Graphics"/> is disposed.</exception>
	/// <exception cref="InvalidEnumArgumentException"><paramref name="copyPixelOperation"/> is not a member of
	/// <see cref="CopyPixelOperation"/>.</exception>
	/// <exception cref="NotSupportedException">Outside Windows, or on Windows with a
	/// <see cref="ScreenCoordinateConverter"/> that changes the size of the source: <paramref name="copyPixelOperation"/>
	/// is not <see cref="CopyPixelOperation.SourceCopy"/>, or the target is not a <see cref="Bitmap"/>.</exception>
	/// <exception cref="PlatformNotSupportedException">The desktop cannot be captured: a platform without screen capture
	/// (Android, iOS, browsers), a session without a display, or a Wayland session without the desktop
	/// portal.</exception>
	/// <exception cref="UnauthorizedAccessException">macOS: the application does not have the Screen Recording
	/// permission. Wayland: the user denied the screenshot.</exception>
	public void CopyFromScreen(Point upperLeftSource, Point upperLeftDestination, Size blockRegionSize, CopyPixelOperation copyPixelOperation)
		=> this.CopyFromScreen(upperLeftSource.X, upperLeftSource.Y, upperLeftDestination.X, upperLeftDestination.Y, blockRegionSize, copyPixelOperation);

	/// <summary>
	/// Performs a bit-block transfer of color data from the screen to the drawing surface of this
	/// <see cref="Graphics"/>, with <see cref="CopyPixelOperation.SourceCopy"/>.
	/// </summary>
	/// <param name="sourceX">The x-coordinate of the point at the upper-left corner of the source rectangle, in the
	/// platform's screen coordinates, or the host's when <see cref="ScreenCoordinateConverter.Current"/> is set.</param>
	/// <param name="sourceY">The y-coordinate of the point at the upper-left corner of the source rectangle, in the
	/// platform's screen coordinates, or the host's when <see cref="ScreenCoordinateConverter.Current"/> is set.</param>
	/// <param name="destinationX">The x-coordinate of the point at the upper-left corner of the destination rectangle, in
	/// device pixels.</param>
	/// <param name="destinationY">The y-coordinate of the point at the upper-left corner of the destination rectangle, in
	/// device pixels.</param>
	/// <param name="blockRegionSize">The size of the area to be transferred.</param>
	/// <remarks>See <see cref="CopyFromScreen(int, int, int, int, Size, CopyPixelOperation)"/> for the platforms,
	/// the permissions and the coordinates.</remarks>
	/// <exception cref="ArgumentException">The <see cref="Graphics"/> is disposed.</exception>
	/// <exception cref="PlatformNotSupportedException">The desktop cannot be captured: a platform without screen capture
	/// (Android, iOS, browsers), a session without a display, or a Wayland session without the desktop
	/// portal.</exception>
	/// <exception cref="UnauthorizedAccessException">macOS: the application does not have the Screen Recording
	/// permission. Wayland: the user denied the screenshot.</exception>
	/// <exception cref="NotSupportedException">Outside Windows: the target is not a <see cref="Bitmap"/>.</exception>
	public void CopyFromScreen(int sourceX, int sourceY, int destinationX, int destinationY, Size blockRegionSize)
		=> this.CopyFromScreen(sourceX, sourceY, destinationX, destinationY, blockRegionSize, CopyPixelOperation.SourceCopy);

	/// <summary>
	/// Performs a bit-block transfer of color data from the screen to the drawing surface of this
	/// <see cref="Graphics"/>.
	/// </summary>
	/// <param name="sourceX">The x-coordinate of the point at the upper-left corner of the source rectangle, in the
	/// platform's screen coordinates, or the host's when <see cref="ScreenCoordinateConverter.Current"/> is set.</param>
	/// <param name="sourceY">The y-coordinate of the point at the upper-left corner of the source rectangle, in the
	/// platform's screen coordinates, or the host's when <see cref="ScreenCoordinateConverter.Current"/> is set.</param>
	/// <param name="destinationX">The x-coordinate of the point at the upper-left corner of the destination rectangle, in
	/// device pixels.</param>
	/// <param name="destinationY">The y-coordinate of the point at the upper-left corner of the destination rectangle, in
	/// device pixels.</param>
	/// <param name="blockRegionSize">The size of the area to be transferred: the size of the source rectangle and of the
	/// destination rectangle.</param>
	/// <param name="copyPixelOperation">How the source colors combine with the destination colors.</param>
	/// <remarks>
	/// <para>
	/// The destination is in device pixels of the target bitmap: the world transformation, the page unit and the clip
	/// do not apply. The part of the block outside the bitmap is dropped; a block with a width or height of zero or less
	/// copies nothing.
	/// </para>
	/// <para>
	/// <b>Windows</b>: GDI's <c>BitBlt</c> from the screen's device context to the device context of
	/// <see cref="GetHdc"/>, with every <see cref="CopyPixelOperation"/>, as System.Drawing.Common does (SDM calls GDI
	/// itself: System.Drawing.Common is not needed). The source is in pixels of the virtual screen, which spans all the
	/// monitors: the monitors left of or above the primary one have negative coordinates, and a process that is not DPI
	/// aware sees them scaled by Windows. The target must be a <see cref="Bitmap"/> or a metafile being recorded.
	/// </para>
	/// <para>
	/// <b>Linux and FreeBSD, X11</b>: the source is read from the root window of the display of <c>DISPLAY</c>
	/// (<c>XGetImage</c>, libX11.so.6 loaded at run time). Its coordinates are physical pixels from the upper-left
	/// corner of the bounding box of all the monitors; they are never negative. A session without a display
	/// (<c>DISPLAY</c> not set: console, SSH, service, container) or an X server that refuses the connection throws a
	/// <see cref="PlatformNotSupportedException"/>.
	/// </para>
	/// <para>
	/// <b>Linux and FreeBSD, Wayland</b> (<c>WAYLAND_DISPLAY</c> set, or <c>XDG_SESSION_TYPE=wayland</c>; XWayland's
	/// <c>DISPLAY</c> is not used, as it shows only the X11 windows): the source is cut from a screenshot of the whole
	/// desktop taken by the Screenshot portal of xdg-desktop-portal (<c>org.freedesktop.portal.Screenshot</c>, over the
	/// D-Bus session bus through GLib's GIO, libgio-2.0.so.0), which GNOME, KDE and wlroots desktops provide. Its
	/// coordinates are pixels of that screenshot, from its upper-left corner. The desktop asks the user for permission
	/// on the first request; a denied or cancelled request throws an <see cref="UnauthorizedAccessException"/>. Each call
	/// takes a full screenshot (tens to hundreds of milliseconds); the portal's file is deleted after it is read. A
	/// session without xdg-desktop-portal or D-Bus throws a <see cref="PlatformNotSupportedException"/>.
	/// </para>
	/// <para>
	/// <b>macOS</b>: the capture uses ScreenCaptureKit on macOS 14 and later and <c>CGWindowListCreateImage</c> before.
	/// The source is in points of the global display space (the coordinates of <c>CGDisplayBounds</c>): (0, 0) is the
	/// upper-left corner of the main display, and the displays left of or above it have negative coordinates. Each point
	/// becomes one pixel of the destination: on a Retina display (backing scale factor 2) a point covers 2 x 2 physical
	/// pixels, which are captured and filtered down to one pixel, so the result has the size of the block whatever the
	/// scale factor of each display. The colors are converted to sRGB. The application needs the Screen Recording
	/// permission (System Settings &gt; Privacy &amp; Security): without it the first call shows the system prompt and
	/// every call throws an <see cref="UnauthorizedAccessException"/> until the permission is granted and the
	/// application restarted. A process without access to the window server (SSH, launch daemon) throws a
	/// <see cref="PlatformNotSupportedException"/>.
	/// </para>
	/// <para>
	/// Outside Windows only <see cref="CopyPixelOperation.SourceCopy"/> is supported: the other operations combine the
	/// screen with the destination or with the brush of a GDI device context, and throw a
	/// <see cref="NotSupportedException"/>. The copied pixels are opaque, the cursor is not captured, the parts of the
	/// source that no monitor covers are black, and the target must be a <see cref="Bitmap"/> (of any non-indexed pixel
	/// format: the pixels are converted).
	/// </para>
	/// <para>
	/// <b>Android, iOS, browsers</b>: the operating system gives applications no access to the screen; the call throws a
	/// <see cref="PlatformNotSupportedException"/>.
	/// </para>
	/// <para>
	/// <b>Host coordinates</b>: the source is in the platform's screen coordinates (above), or the host's when
	/// <see cref="ScreenCoordinateConverter.Current"/> is set (a UI framework in logical units on a scaled screen). The
	/// source rectangle is then mapped with <see cref="ScreenCoordinateConverter.ToPlatform(Rectangle)"/>, that
	/// rectangle of the screen is captured, and it is resampled to <paramref name="blockRegionSize"/> (nearest
	/// neighbour at the centers of the destination pixels: each pixel is the exact color of one screen pixel, never a
	/// blend). The destination and <paramref name="blockRegionSize"/> stay in pixels of the target bitmap. When the
	/// mapped rectangle has the size of the block, only its position changes and the copy is the same as without a
	/// converter (on Windows with every operation); otherwise the rules of the managed path apply on every platform,
	/// Windows included (<see cref="CopyPixelOperation.SourceCopy"/> only, a <see cref="Bitmap"/> target).
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentException">The <see cref="Graphics"/> is disposed.</exception>
	/// <exception cref="InvalidEnumArgumentException"><paramref name="copyPixelOperation"/> is not a member of
	/// <see cref="CopyPixelOperation"/>.</exception>
	/// <exception cref="NotSupportedException">Outside Windows, or on Windows with a
	/// <see cref="ScreenCoordinateConverter"/> that changes the size of the source: <paramref name="copyPixelOperation"/>
	/// is not <see cref="CopyPixelOperation.SourceCopy"/>, or the target is not a <see cref="Bitmap"/>.</exception>
	/// <exception cref="PlatformNotSupportedException">The desktop cannot be captured: a platform without screen capture
	/// (Android, iOS, browsers), a session without a display, or a Wayland session without the desktop
	/// portal.</exception>
	/// <exception cref="UnauthorizedAccessException">macOS: the application does not have the Screen Recording
	/// permission. Wayland: the user denied the screenshot.</exception>
	public void CopyFromScreen(int sourceX, int sourceY, int destinationX, int destinationY, Size blockRegionSize, CopyPixelOperation copyPixelOperation)
	{
		this.ThrowIfDisposed();
		Interop.Screen.ScreenCapture.ValidateOperation(copyPixelOperation);
		bool managed = Interop.Screen.ScreenCapture.BackendOverride is not null || !OperatingSystem.IsWindowsVersionAtLeast(6, 1);

		// Host coordinates: the source rectangle in the platform's coordinates. Of the same size, only the position
		// changes; otherwise the captured block is resampled to the size of the block.
		if (ScreenCoordinateConverter.Current is { } converter && blockRegionSize.Width > 0 && blockRegionSize.Height > 0)
		{
			Rectangle platform = converter.ToPlatform(new Rectangle(sourceX, sourceY, blockRegionSize.Width, blockRegionSize.Height));
			if (platform.Size != blockRegionSize)
			{
				this.CopyFromScreenScaled(platform, destinationX, destinationY, blockRegionSize, copyPixelOperation, managed);
				return;
			}

			(sourceX, sourceY) = (platform.X, platform.Y);
		}

		if (managed || !OperatingSystem.IsWindowsVersionAtLeast(6, 1))
		{
			this.CopyFromScreenManaged(sourceX, sourceY, destinationX, destinationY, blockRegionSize, copyPixelOperation);
			return;
		}

		IntPtr hdc = this.GetHdc();
		try
		{
			GdiHandles.CopyFromScreen(hdc, sourceX, sourceY, destinationX, destinationY, blockRegionSize, (uint)copyPixelOperation);
		}
		finally
		{
			this.ReleaseHdc(hdc);
		}
	}

	/// <summary>
	/// The copy of a source a <see cref="ScreenCoordinateConverter"/> maps to a rectangle of another size: captured with
	/// the backend of the platform (GDI on Windows) and resampled into the target bitmap.
	/// </summary>
	private void CopyFromScreenScaled(Rectangle platform, int destinationX, int destinationY, Size blockRegionSize, CopyPixelOperation copyPixelOperation, bool managed)
	{
		if (copyPixelOperation != CopyPixelOperation.SourceCopy)
		{
			if (managed)
			{
				Interop.Screen.ScreenCapture.ThrowIfUnsupported(copyPixelOperation);
			}

			throw new NotSupportedException(
				$"CopyFromScreen with a ScreenCoordinateConverter that changes the size of the source resamples the block: only CopyPixelOperation.SourceCopy is supported, not CopyPixelOperation.{copyPixelOperation}.");
		}

		if (this.image is not Bitmap bitmap || this.recorder is not null)
		{
			throw new NotSupportedException("CopyFromScreen with a ScreenCoordinateConverter that changes the size of the source needs a Graphics that draws on a Bitmap.");
		}

		Interop.Screen.IScreenCaptureBackend backend = Interop.Screen.ScreenCapture.GetBackend();
		Interop.Screen.ScreenCapture.CopyScaledToBitmap(backend, bitmap, platform, destinationX, (long)destinationY - this.BandTop, blockRegionSize);
	}

	/// <summary>
	/// The copy from the screen outside Windows: validates the operation, captures with the backend of the platform
	/// and writes the pixels into the target bitmap.
	/// </summary>
	private void CopyFromScreenManaged(int sourceX, int sourceY, int destinationX, int destinationY, Size blockRegionSize, CopyPixelOperation copyPixelOperation)
	{
		// The validation of System.Drawing.Common first, then what the managed backends cannot do, both before
		// looking at the session, so they do not depend on the machine.
		Interop.Screen.ScreenCapture.ValidateOperation(copyPixelOperation);
		Interop.Screen.ScreenCapture.ThrowIfUnsupported(copyPixelOperation);
		if (this.image is not Bitmap bitmap || this.recorder is not null)
		{
			throw new NotSupportedException("CopyFromScreen outside Windows needs a Graphics that draws on a Bitmap.");
		}

		Interop.Screen.IScreenCaptureBackend backend = Interop.Screen.ScreenCapture.GetBackend();

		// Device rows of a band of a page start at BandTop.
		Interop.Screen.ScreenCapture.CopyToBitmap(backend, bitmap, sourceX, sourceY, destinationX, (long)destinationY - this.BandTop, blockRegionSize);
	}
}
