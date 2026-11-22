// Copyright (c) Ice Tea Group LLC.

extern alias sdc;

using System.ComponentModel;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using Gdi = sdc::System.Drawing;

namespace System.Drawing;

/// <summary>
/// The GDI bitmap handles (HBITMAP) of <see cref="Bitmap"/> and <see cref="Image"/>.
/// </summary>
public partial class Bitmap
{
	/// <summary>Creates a <see cref="Bitmap"/> from a bitmap resource of a Windows module.</summary>
	/// <param name="hinstance">The handle of the module (an executable or a DLL) that contains the resource.</param>
	/// <param name="bitmapName">The name of the resource.</param>
	/// <returns>The <see cref="Bitmap"/> this method creates.</returns>
	/// <exception cref="PlatformNotSupportedException">Not on Windows: module resources are read through GDI+.</exception>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common and
	/// is obsolete (warning SDM0002): window, device context and GDI handles are real only on
	/// Windows.</para></remarks>
#if NET
	[Obsolete(Compatibility.HandleMessage, DiagnosticId = Compatibility.DiagnosticId)]
#else
	[Obsolete(Compatibility.HandleMessage)]
#endif
	public static Bitmap FromResource(IntPtr hinstance, string bitmapName)
	{
		Arguments.ThrowIfNull(bitmapName);
		if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
		{
			throw new PlatformNotSupportedException("Bitmap resources of Windows modules are read only on Windows.");
		}

		SystemDrawingCommon.Require("bitmap resources (Bitmap.FromResource)");
		return FromResourceCore(hinstance, bitmapName);
	}

	/// <summary>Creates a GDI bitmap (HBITMAP) from this <see cref="Bitmap"/>, over light gray where it is transparent.</summary>
	/// <returns>The handle. On Windows the caller frees it with the GDI <c>DeleteObject</c> function.</returns>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common and
	/// is obsolete (warning SDM0002): window, device context and GDI handles are real only on
	/// Windows.</para></remarks>
#if NET
	[Obsolete(Compatibility.HandleMessage, DiagnosticId = Compatibility.DiagnosticId)]
#else
	[Obsolete(Compatibility.HandleMessage)]
#endif
	[EditorBrowsable(EditorBrowsableState.Advanced)]
	public IntPtr GetHbitmap() => this.GetHbitmap(Color.LightGray);

	/// <summary>Creates a GDI bitmap (HBITMAP) from this <see cref="Bitmap"/>.</summary>
	/// <param name="background">The color the bitmap is blended over where it is transparent.</param>
	/// <returns>The handle. On Windows the caller frees it with the GDI <c>DeleteObject</c> function.</returns>
	/// <exception cref="ArgumentException">The bitmap is too large for GDI (32767 pixels or more on a side).</exception>
	/// <remarks>
	/// <para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common and is
	/// obsolete (warning SDM0002): window, device context and GDI handles are real only on Windows.</para>
	/// <para>
	/// On Windows, when System.Drawing.Common is part of the application, the handle is a real GDI bitmap.
	/// </para>
	/// <para>
	/// Elsewhere there is no GDI: the handle is one that SDM resolves again (<see cref="Image.FromHbitmap(IntPtr)"/>)
	/// but native code cannot use. Since the GDI <c>DeleteObject</c> function never reaches SDM, only the most recent
	/// 256 such handles (bitmap, font and region handles together) stay valid.
	/// </para>
	/// </remarks>
#if NET
	[Obsolete(Compatibility.HandleMessage, DiagnosticId = Compatibility.DiagnosticId)]
#else
	[Obsolete(Compatibility.HandleMessage)]
#endif
	[EditorBrowsable(EditorBrowsableState.Advanced)]
	public IntPtr GetHbitmap(Color background)
	{
		if (this.Width >= short.MaxValue || this.Height >= short.MaxValue)
		{
			throw new ArgumentException("Parameter is not valid.");
		}

		if (OperatingSystem.IsWindowsVersionAtLeast(6, 1) && SystemDrawingCommon.IsAvailable)
		{
			return this.GetHbitmapCore(background);
		}

		Bitmap copy = new(this.Width, this.Height, PixelFormat.Format32bppRgb);
		try
		{
			copy.SetResolution(this.HorizontalResolution, this.VerticalResolution);
			using (Graphics graphics = Graphics.FromImage(copy))
			{
				graphics.Clear(Color.FromArgb(255, background));
				graphics.DrawImage(this, new Rectangle(0, 0, this.Width, this.Height), 0, 0, this.Width, this.Height, GraphicsUnit.Pixel);
			}

			return StandInHandles.Add(copy);
		}
		catch
		{
			copy.Dispose();
			throw;
		}
	}

	[SupportedOSPlatform("windows6.1")]
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static Bitmap FromResourceCore(IntPtr hinstance, string bitmapName)
	{
		using Gdi.Bitmap native = Gdi.Bitmap.FromResource(hinstance, bitmapName);
		return GdiPixels.FromGdi(native);
	}

	[SupportedOSPlatform("windows6.1")]
	[MethodImpl(MethodImplOptions.NoInlining)]
	private IntPtr GetHbitmapCore(Color background)
	{
		using Gdi.Bitmap native = GdiPixels.ToGdi(this);
		return native.GetHbitmap(background);
	}
}
