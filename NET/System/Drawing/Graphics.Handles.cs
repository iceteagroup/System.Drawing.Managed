// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing.Imaging;
using System.Runtime.Versioning;

namespace System.Drawing;

/// <summary>
/// The <see cref="Graphics"/> of windows and device contexts: <see cref="FromHwnd"/>, <see cref="FromHdc(IntPtr)"/>
/// and <see cref="GetHalftonePalette"/>.
/// </summary>
public partial class Graphics
{
	// The device context a graphics of FromHdc or FromHwnd draws on (Windows), and the image it owns.
	private HdcSurface? hdcSurface;
	private Image? ownedImage;

	/// <summary>Creates a <see cref="Graphics"/> for a window.</summary>
	/// <param name="hwnd">The handle of the window, or <see cref="IntPtr.Zero"/> for a graphics that measures.</param>
	/// <returns>The <see cref="Graphics"/> this method creates.</returns>
	/// <remarks>
	/// <para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common and is
	/// obsolete (warning SDM0002): window, device context and GDI handles are real only on Windows.</para>
	/// <para>
	/// With <see cref="IntPtr.Zero"/> the graphics has the resolution of the screen (the system DPI on Windows, else 96
	/// dpi) for measuring text and converting units, as applications use it; what is drawn on it is discarded.
	/// </para>
	/// <para>
	/// On Windows the graphics of a window draws on a copy of the window's client area that
	/// is copied to the window by <see cref="Flush()"/> and <see cref="Dispose()"/>. Elsewhere there are no window
	/// handles of the system: the graphics is one that measures, as for <see cref="IntPtr.Zero"/>.
	/// </para>
	/// </remarks>
#if NET
	[Obsolete(Compatibility.HandleMessage, DiagnosticId = Compatibility.DiagnosticId)]
#else
	[Obsolete(Compatibility.HandleMessage)]
#endif
	[EditorBrowsable(EditorBrowsableState.Advanced)]
	public static Graphics FromHwnd(IntPtr hwnd) => FromHwndInternal(hwnd);

	/// <summary>Creates a <see cref="Graphics"/> for a window.</summary>
	/// <param name="hwnd">The handle of the window, or <see cref="IntPtr.Zero"/>.</param>
	/// <returns>The <see cref="Graphics"/> this method creates.</returns>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common and
	/// is obsolete (warning SDM0002): window, device context and GDI handles are real only on
	/// Windows.</para><para>See <see cref="FromHwnd"/>.</para></remarks>
#if NET
	[Obsolete(Compatibility.HandleMessage, DiagnosticId = Compatibility.DiagnosticId)]
#else
	[Obsolete(Compatibility.HandleMessage)]
#endif
	[EditorBrowsable(EditorBrowsableState.Advanced)]
	public static Graphics FromHwndInternal(IntPtr hwnd)
	{
		if (hwnd != IntPtr.Zero && OperatingSystem.IsWindowsVersionAtLeast(6, 1))
		{
			return HdcSurface.OpenWindow(hwnd);
		}

		return CreateMeasuring();
	}

	/// <summary>Creates a <see cref="Graphics"/> for a Windows device context.</summary>
	/// <param name="hdc">The handle to the device context.</param>
	/// <returns>The <see cref="Graphics"/> this method creates.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="hdc"/> is <see cref="IntPtr.Zero"/>.</exception>
	/// <exception cref="PlatformNotSupportedException">Not on Windows: device contexts exist only there.</exception>
	/// <remarks>
	/// <para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common and is
	/// obsolete (warning SDM0002): window, device context and GDI handles are real only on Windows.</para>
	/// The graphics draws on a copy of the device context's visible area, at its resolution, that is copied to the device
	/// context by <see cref="Flush()"/> and <see cref="Dispose()"/>; GDI+ draws on the device context directly.
	/// </remarks>
#if NET
	[Obsolete(Compatibility.HandleMessage, DiagnosticId = Compatibility.DiagnosticId)]
#else
	[Obsolete(Compatibility.HandleMessage)]
#endif
	[EditorBrowsable(EditorBrowsableState.Advanced)]
	public static Graphics FromHdc(IntPtr hdc)
		=> hdc == IntPtr.Zero ? throw new ArgumentNullException(nameof(hdc)) : FromHdcInternal(hdc);

	/// <summary>Creates a <see cref="Graphics"/> for a Windows device context.</summary>
	/// <param name="hdc">The handle to the device context.</param>
	/// <returns>The <see cref="Graphics"/> this method creates.</returns>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common and
	/// is obsolete (warning SDM0002): window, device context and GDI handles are real only on
	/// Windows.</para><para>See <see cref="FromHdc(IntPtr)"/>.</para></remarks>
#if NET
	[Obsolete(Compatibility.HandleMessage, DiagnosticId = Compatibility.DiagnosticId)]
#else
	[Obsolete(Compatibility.HandleMessage)]
#endif
	[EditorBrowsable(EditorBrowsableState.Advanced)]
	public static Graphics FromHdcInternal(IntPtr hdc)
	{
		if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
		{
			throw new PlatformNotSupportedException("Device contexts (HDC) exist only on Windows.");
		}

		return HdcSurface.OpenDeviceContext(hdc);
	}

	/// <summary>Creates a <see cref="Graphics"/> for a Windows device context and a device.</summary>
	/// <param name="hdc">The handle to the device context.</param>
	/// <param name="hdevice">The handle to the device (not used: the device context gives the resolution).</param>
	/// <returns>The <see cref="Graphics"/> this method creates.</returns>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common and
	/// is obsolete (warning SDM0002): window, device context and GDI handles are real only on
	/// Windows.</para><para>See <see cref="FromHdc(IntPtr)"/>.</para></remarks>
#if NET
	[Obsolete(Compatibility.HandleMessage, DiagnosticId = Compatibility.DiagnosticId)]
#else
	[Obsolete(Compatibility.HandleMessage)]
#endif
	[EditorBrowsable(EditorBrowsableState.Advanced)]
	public static Graphics FromHdc(IntPtr hdc, IntPtr hdevice) => FromHdc(hdc);

	/// <summary>Returns a handle to the Windows halftone palette.</summary>
	/// <returns>
	/// The handle (shared, never freed). Outside Windows, where there is no GDI, a handle that native code cannot use.
	/// </returns>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common and
	/// is obsolete (warning SDM0002): window, device context and GDI handles are real only on
	/// Windows.</para></remarks>
#if NET
	[Obsolete(Compatibility.HandleMessage, DiagnosticId = Compatibility.DiagnosticId)]
#else
	[Obsolete(Compatibility.HandleMessage)]
#endif
	public static IntPtr GetHalftonePalette()
		=> OperatingSystem.IsWindowsVersionAtLeast(6, 1) ? GdiHandles.HalftonePalette() : StandInHandles.HalftonePalette;

	/// <summary>A graphics on a 1 x 1 bitmap at the resolution of the screen, for measuring.</summary>
	private static Graphics CreateMeasuring()
	{
		float dpi = Font.ScreenDpi();
		Bitmap surface = new(1, 1, PixelFormat.Format32bppArgb);
		try
		{
			surface.SetResolution(dpi, dpi);
			Graphics graphics = FromImage(surface);
			graphics.ownedImage = surface;
			return graphics;
		}
		catch
		{
			surface.Dispose();
			throw;
		}
	}

	/// <summary>Copies what was drawn to the device context of <see cref="FromHdc(IntPtr)"/> or <see cref="FromHwnd"/>.</summary>
	private void FlushDeviceContext()
	{
		if (this.hdcSurface is { } surface && OperatingSystem.IsWindowsVersionAtLeast(6, 1))
		{
			surface.Copy((Bitmap)this.image);
		}
	}

	/// <summary>Copies to the device context a last time and frees the window's device context; disposes an owned image.</summary>
	/// <param name="disposing">True from <see cref="Dispose()"/>.</param>
	private void CloseSurface(bool disposing)
	{
		HdcSurface? surface = this.hdcSurface;
		this.hdcSurface = null;
		if (disposing && surface is not null && OperatingSystem.IsWindowsVersionAtLeast(6, 1))
		{
			surface.Close((Bitmap)this.image);
		}
	}

	/// <summary>Disposes the image the graphics owns (a measuring surface, the copy of a device context).</summary>
	private void DisposeOwnedImage()
	{
		Image? owned = this.ownedImage;
		this.ownedImage = null;
		owned?.Dispose();
	}

	/// <summary>
	/// A Windows device context the graphics draws on through a bitmap copy of its visible area.
	/// </summary>
	[SupportedOSPlatform("windows6.1")]
	private sealed class HdcSurface
	{
		private readonly IntPtr hdc;
		private readonly int width;
		private readonly int height;

		// The window whose device context this is (FromHwnd), released on Close; zero for FromHdc.
		private IntPtr hwnd;

		private HdcSurface(IntPtr hdc, IntPtr hwnd, int width, int height)
		{
			this.hdc = hdc;
			this.hwnd = hwnd;
			this.width = width;
			this.height = height;
		}

		public static Graphics OpenDeviceContext(IntPtr hdc) => Open(hdc, IntPtr.Zero);

		public static Graphics OpenWindow(IntPtr hwnd)
		{
			IntPtr hdc = GdiHandles.GetWindowDC(hwnd);
			try
			{
				return Open(hdc, hwnd);
			}
			catch
			{
				GdiHandles.ReleaseWindowDC(hwnd, hdc);
				throw;
			}
		}

		public void Copy(Bitmap bitmap)
			=> GdiHandles.CopyToDeviceContext(bitmap, PixelFormat.Format32bppRgb, this.hdc, 0, 0, this.width, this.height);

		public void Close(Bitmap bitmap)
		{
			try
			{
				this.Copy(bitmap);
			}
			finally
			{
				if (this.hwnd != IntPtr.Zero)
				{
					GdiHandles.ReleaseWindowDC(this.hwnd, this.hdc);
					this.hwnd = IntPtr.Zero;
				}
			}
		}

		// GDI+ parity: unverified (a printer device context, whose page unit GDI+ sets to 1/100 inch: here the graphics
		// is a display graphics at the printer's resolution).
		private static Graphics Open(IntPtr hdc, IntPtr hwnd)
		{
			// The visible area (the clip box from the origin) and the resolution of the device context.
			GdiHandles.GetDeviceContextBounds(hdc, out int width, out int height, out float dpiX, out float dpiY);
			Bitmap copy = GdiHandles.CopyFromDeviceContext(hdc, width, height);
			try
			{
				copy.SetResolution(dpiX, dpiY);
				Graphics result = FromImage(copy);
				result.ownedImage = copy;
				result.hdcSurface = new HdcSurface(hdc, hwnd, width, height);
				return result;
			}
			catch
			{
				copy.Dispose();
				throw;
			}
		}
	}
}
