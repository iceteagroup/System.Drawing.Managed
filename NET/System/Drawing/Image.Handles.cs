// Copyright (c) Ice Tea Group LLC.

extern alias sdc;

using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using Gdi = sdc::System.Drawing;

namespace System.Drawing;

/// <summary>
/// <see cref="FromHbitmap(IntPtr)"/>: bitmaps from GDI bitmap handles (HBITMAP).
/// </summary>
public partial class Image
{
	/// <summary>Creates a <see cref="Bitmap"/> from a GDI bitmap handle (HBITMAP).</summary>
	/// <param name="hbitmap">A handle from <see cref="Bitmap.GetHbitmap()"/> or, on Windows, any GDI bitmap handle.</param>
	/// <returns>The <see cref="Bitmap"/> this method creates: a copy, 32 bits per pixel without alpha.</returns>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common and
	/// is obsolete (warning SDM0002): window, device context and GDI handles are real only on
	/// Windows.</para></remarks>
#if NET
	[Obsolete(Compatibility.HandleMessage, DiagnosticId = Compatibility.DiagnosticId)]
#else
	[Obsolete(Compatibility.HandleMessage)]
#endif
	public static Bitmap FromHbitmap(IntPtr hbitmap) => FromHbitmap(hbitmap, IntPtr.Zero);

	/// <summary>Creates a <see cref="Bitmap"/> from a GDI bitmap handle (HBITMAP) and a palette handle.</summary>
	/// <param name="hbitmap">A handle from <see cref="Bitmap.GetHbitmap()"/> or, on Windows, any GDI bitmap handle.</param>
	/// <param name="hpalette">A GDI palette for a bitmap of 8 bits per pixel or less, or <see cref="IntPtr.Zero"/>.</param>
	/// <returns>The <see cref="Bitmap"/> this method creates: a copy, 32 bits per pixel without alpha.</returns>
	/// <exception cref="ArgumentException"><paramref name="hbitmap"/> is not a bitmap handle.</exception>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common and
	/// is obsolete (warning SDM0002): window, device context and GDI handles are real only on
	/// Windows.</para></remarks>
#if NET
	[Obsolete(Compatibility.HandleMessage, DiagnosticId = Compatibility.DiagnosticId)]
#else
	[Obsolete(Compatibility.HandleMessage)]
#endif
	public static Bitmap FromHbitmap(IntPtr hbitmap, IntPtr hpalette)
	{
		if (StandInHandles.TryGet<Bitmap>(hbitmap, out var standIn))
		{
			lock (standIn)
			{
				return standIn.Clone(new Rectangle(0, 0, standIn.Width, standIn.Height), PixelFormat.Format32bppRgb);
			}
		}

		if (OperatingSystem.IsWindowsVersionAtLeast(6, 1) && !StandInHandles.IsStandIn(hbitmap) && SystemDrawingCommon.IsAvailable)
		{
			return FromHbitmapCore(hbitmap, hpalette);
		}

		// GDI+ parity: unverified (the exception GDI+ gives for a handle that is not a bitmap).
		throw new ArgumentException("Parameter is not valid.", nameof(hbitmap));
	}

	[SupportedOSPlatform("windows6.1")]
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static Bitmap FromHbitmapCore(IntPtr hbitmap, IntPtr hpalette)
	{
		using Gdi.Bitmap native = Gdi.Image.FromHbitmap(hbitmap, hpalette);
		return GdiPixels.FromGdi(native);
	}
}
