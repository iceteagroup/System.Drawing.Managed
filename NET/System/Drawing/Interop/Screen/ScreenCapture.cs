// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.ComponentModel;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace System.Drawing.Interop.Screen;

/// <summary>
/// The platform independent part of <c>Graphics.CopyFromScreen</c> outside Windows: the validation of the operation,
/// the choice of the backend, and the copy of the captured pixels into the target bitmap.
/// </summary>
internal static class ScreenCapture
{
	/// <summary>Opaque black in <see cref="PixelFormat.Format32bppArgb"/>.</summary>
	internal const uint OpaqueBlack = 0xFF000000;

	/// <summary>
	/// Gets or sets a backend that replaces the platform's, on every platform Windows included (tests only).
	/// </summary>
	internal static IScreenCaptureBackend? BackendOverride { get; set; }

	/// <summary>
	/// Throws the <see cref="InvalidEnumArgumentException"/> of System.Drawing.Common for a value that is not one of
	/// the members of <see cref="CopyPixelOperation"/> (combinations such as <c>SourceCopy | CaptureBlt</c> included).
	/// </summary>
	/// <param name="operation">The operation.</param>
	internal static void ValidateOperation(CopyPixelOperation operation)
	{
		switch (operation)
		{
			case CopyPixelOperation.Blackness:
			case CopyPixelOperation.NotSourceErase:
			case CopyPixelOperation.NotSourceCopy:
			case CopyPixelOperation.SourceErase:
			case CopyPixelOperation.DestinationInvert:
			case CopyPixelOperation.PatInvert:
			case CopyPixelOperation.SourceInvert:
			case CopyPixelOperation.SourceAnd:
			case CopyPixelOperation.MergePaint:
			case CopyPixelOperation.MergeCopy:
			case CopyPixelOperation.SourceCopy:
			case CopyPixelOperation.SourcePaint:
			case CopyPixelOperation.PatCopy:
			case CopyPixelOperation.PatPaint:
			case CopyPixelOperation.Whiteness:
			case CopyPixelOperation.CaptureBlt:
			case CopyPixelOperation.NoMirrorBitmap:
				return;
			default:
				throw new InvalidEnumArgumentException("copyPixelOperation", (int)operation, typeof(CopyPixelOperation));
		}
	}

	/// <summary>
	/// Throws a <see cref="NotSupportedException"/> for the operations the managed backends cannot reproduce: every
	/// operation but <see cref="CopyPixelOperation.SourceCopy"/>. The raster operations combine the screen with the
	/// destination (or with the brush of a GDI device context) through GDI's bitwise rules, which have no meaning on
	/// an alpha bitmap without a device context.
	/// </summary>
	/// <param name="operation">A valid operation.</param>
	internal static void ThrowIfUnsupported(CopyPixelOperation operation)
	{
		if (operation != CopyPixelOperation.SourceCopy)
		{
			throw new NotSupportedException(
				$"CopyFromScreen supports only CopyPixelOperation.SourceCopy outside Windows; CopyPixelOperation.{operation} is not supported.");
		}
	}

	/// <summary>
	/// Returns the backend of the current platform: the test override, else <see cref="ScreenCaptureProvider.Current"/>,
	/// else X11 or the Wayland desktop portal on Linux and FreeBSD, ScreenCaptureKit (or the CoreGraphics window list
	/// before macOS 14) on macOS.
	/// </summary>
	/// <returns>The backend.</returns>
	/// <exception cref="PlatformNotSupportedException">The platform has no screen capture and no provider is set, or the
	/// session has no desktop that can be captured (no display).</exception>
	internal static IScreenCaptureBackend GetBackend() => GetBackend(Environment.GetEnvironmentVariable);

	/// <summary>Returns the backend, reading the session from <paramref name="environment"/>.</summary>
	/// <param name="environment">Reads an environment variable.</param>
	/// <returns>The backend.</returns>
	internal static IScreenCaptureBackend GetBackend(Func<string, string?> environment)
	{
		if (BackendOverride is { } backend)
		{
			return backend;
		}

		if (ScreenCaptureProvider.Current is { } provider)
		{
			return new ScreenCaptureProvider.Backend(provider);
		}

#if NETFRAMEWORK
		throw new PlatformNotSupportedException(NoCaptureMessage());
#else
		if (OperatingSystem.IsMacOS())
		{
			return MacScreenCapture.Instance;
		}

		if (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD())
		{
			X11Session session = X11Session.Detect(environment);
			return session.Kind switch
			{
				X11SessionKind.X11 => new X11ScreenCapture(session.Display!),
				X11SessionKind.Wayland => new WaylandPortalCapture(environment("DBUS_SESSION_BUS_ADDRESS")),
				_ => throw new PlatformNotSupportedException(session.Message),
			};
		}

		throw new PlatformNotSupportedException(NoCaptureMessage());
#endif
	}

	/// <summary>
	/// Captures a rectangle of the screen with <paramref name="backend"/> and writes it into <paramref name="target"/>:
	/// the source rectangle at (<paramref name="sourceX"/>, <paramref name="sourceY"/>) lands with its upper-left
	/// corner at (<paramref name="destinationX"/>, <paramref name="destinationY"/>) of the bitmap, clipped to the
	/// bitmap. Only the part of the source that lands in the bitmap is captured.
	/// </summary>
	/// <param name="backend">The backend.</param>
	/// <param name="target">The bitmap.</param>
	/// <param name="sourceX">The x-coordinate of the source, in screen coordinates.</param>
	/// <param name="sourceY">The y-coordinate of the source, in screen coordinates.</param>
	/// <param name="destinationX">The x-coordinate of the destination, in pixels of the bitmap.</param>
	/// <param name="destinationY">The y-coordinate of the destination, in pixels of the bitmap.</param>
	/// <param name="size">The size of the block.</param>
	internal static void CopyToBitmap(IScreenCaptureBackend backend, Bitmap target, int sourceX, int sourceY, long destinationX, long destinationY, Size size)
	{
		if (size.Width <= 0 || size.Height <= 0)
		{
			return;
		}

		// The destination in the bitmap, clipped (64 bit: the coordinates and the size may overflow int).
		long left = Math.Max(destinationX, 0L);
		long top = Math.Max(destinationY, 0L);
		long right = Math.Min((long)destinationX + size.Width, target.Width);
		long bottom = Math.Min((long)destinationY + size.Height, target.Height);
		if (right <= left || bottom <= top)
		{
			return;
		}

		int width = (int)(right - left);
		int height = (int)(bottom - top);
		long captureX = sourceX + (left - destinationX);
		long captureY = sourceY + (top - destinationY);

		uint[] pixels = ArrayPool<uint>.Shared.Rent(width * height);
		try
		{
			Span<uint> span = pixels.AsSpan(0, width * height);
			span.Fill(OpaqueBlack);

			// A source beyond the range of int coordinates is outside every screen: black.
			if (captureX >= int.MinValue && captureX + width - 1 <= int.MaxValue && captureY >= int.MinValue && captureY + height - 1 <= int.MaxValue)
			{
				backend.Capture(new Rectangle((int)captureX, (int)captureY, width, height), span);
			}

			Write(target, new Rectangle((int)left, (int)top, width, height), span);
		}
		finally
		{
			ArrayPool<uint>.Shared.Return(pixels);
		}
	}

	/// <summary>Returns the message of a platform without screen capture (Android, iOS, browsers) and no provider.</summary>
	/// <returns>The message.</returns>
	private static string NoCaptureMessage()
		=> $"CopyFromScreen has no screen capture on {RuntimeInformation.OSDescription}: the operating system gives applications no access "
			+ "to the screen. A host that draws the application's windows (WinForms-NT) supplies them through "
			+ "System.Drawing.ScreenCaptureProvider.Current; Windows, macOS, and Linux and FreeBSD (X11 or Wayland) capture the screen themselves.";

	/// <summary>Writes opaque 32 bpp pixels into a rectangle of a bitmap of any (non-indexed) pixel format.</summary>
	/// <param name="target">The bitmap.</param>
	/// <param name="rect">The rectangle, inside the bitmap.</param>
	/// <param name="pixels">The pixels, <c>rect.Width</c> per row.</param>
	private static unsafe void Write(Bitmap target, Rectangle rect, ReadOnlySpan<uint> pixels)
	{
		// The lock converts to the format of the bitmap on unlock (24 bpp, 16 bpp, premultiplied, 48/64 bpp, ...).
		BitmapData data = target.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
		try
		{
			for (int y = 0; y < rect.Height; y++)
			{
				var row = new Span<uint>((byte*)data.Scan0 + ((long)y * data.Stride), rect.Width);
				pixels.Slice(y * rect.Width, rect.Width).CopyTo(row);
			}
		}
		finally
		{
			target.UnlockBits(data);
		}
	}
}
