// Copyright (c) Ice Tea Group LLC.

extern alias sdc;

using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using Gdi = sdc::System.Drawing;

namespace System.Drawing;

/// <summary>
/// The GDI region handles (HRGN) of <see cref="Region"/>.
/// </summary>
/// <remarks>
/// On Windows, when System.Drawing.Common is part of the application, the handles are real GDI regions. Elsewhere
/// <see cref="GetHrgn"/> returns a handle that only <see cref="FromHrgn"/> understands (see the remarks of
/// <see cref="Bitmap.GetHbitmap()"/>); <see cref="ReleaseHrgn"/> frees it.
/// </remarks>
public sealed partial class Region
{
	/// <summary>Creates a <see cref="Region"/> from a GDI region handle (HRGN).</summary>
	/// <param name="hrgn">A handle from <see cref="GetHrgn"/> or, on Windows, any GDI region handle.</param>
	/// <returns>The <see cref="Region"/> this method creates, in the device coordinates of the handle.</returns>
	/// <exception cref="ArgumentException"><paramref name="hrgn"/> is not a region handle.</exception>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common and
	/// is obsolete (warning SDM0002): window, device context and GDI handles are real only on
	/// Windows.</para></remarks>
#if NET
	[Obsolete(Compatibility.HandleMessage, DiagnosticId = Compatibility.DiagnosticId)]
#else
	[Obsolete(Compatibility.HandleMessage)]
#endif
	public static Region FromHrgn(IntPtr hrgn)
	{
		if (StandInHandles.TryGet<Region>(hrgn, out var standIn))
		{
			lock (standIn)
			{
				return standIn.Clone();
			}
		}

		if (OperatingSystem.IsWindowsVersionAtLeast(6, 1) && !StandInHandles.IsStandIn(hrgn) && SystemDrawingCommon.IsAvailable)
		{
			return FromHrgnCore(hrgn);
		}

		throw new ArgumentException("Parameter is not valid.", nameof(hrgn));
	}

	/// <summary>Returns a GDI region handle (HRGN) of this <see cref="Region"/> in the device coordinates of a graphics.</summary>
	/// <param name="g">The <see cref="Graphics"/> whose world and page transformations give the device coordinates.</param>
	/// <returns>The handle, or <see cref="IntPtr.Zero"/> for an infinite region. Free it with <see cref="ReleaseHrgn"/>.</returns>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common and
	/// is obsolete (warning SDM0002): window, device context and GDI handles are real only on Windows.</para><para>A
	/// GDI region is made of whole pixels: the region is approximated by the pixels whose centres it
	/// contains.</para></remarks>
#if NET
	[Obsolete(Compatibility.HandleMessage, DiagnosticId = Compatibility.DiagnosticId)]
#else
	[Obsolete(Compatibility.HandleMessage)]
#endif
	public IntPtr GetHrgn(Graphics g)
	{
		Arguments.ThrowIfNull(g);
		this.ThrowIfDisposed();
		if (this.IsInfinite())
		{
			return IntPtr.Zero;
		}

		Region device = this.Clone();
		try
		{
			using (Matrix toDevice = new(g.GetWorldToDevice()))
			{
				device.Transform(toDevice);
			}

			if (OperatingSystem.IsWindowsVersionAtLeast(6, 1) && SystemDrawingCommon.IsAvailable)
			{
				using (device)
				{
					return GetHrgnCore(device);
				}
			}

			return StandInHandles.Add(device);
		}
		catch
		{
			device.Dispose();
			throw;
		}
	}

	/// <summary>Frees a region handle returned by <see cref="GetHrgn"/>.</summary>
	/// <param name="regionHandle">The handle.</param>
	/// <exception cref="ArgumentNullException"><paramref name="regionHandle"/> is <see cref="IntPtr.Zero"/>.</exception>
	/// <remarks><para><b>Compatibility member.</b> It exists for binary compatibility with System.Drawing.Common and
	/// is obsolete (warning SDM0002): window, device context and GDI handles are real only on
	/// Windows.</para></remarks>
#if NET
	[Obsolete(Compatibility.HandleMessage, DiagnosticId = Compatibility.DiagnosticId)]
#else
	[Obsolete(Compatibility.HandleMessage)]
#endif
	public void ReleaseHrgn(IntPtr regionHandle)
	{
		if (regionHandle == IntPtr.Zero)
		{
			throw new ArgumentNullException(nameof(regionHandle));
		}

		if (StandInHandles.Remove(regionHandle) || StandInHandles.IsStandIn(regionHandle))
		{
			return;
		}

		if (OperatingSystem.IsWindowsVersionAtLeast(6, 1) && SystemDrawingCommon.IsAvailable)
		{
			ReleaseHrgnCore(regionHandle);
		}
	}

	[SupportedOSPlatform("windows6.1")]
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static Region FromHrgnCore(IntPtr hrgn)
	{
		using Gdi.Region native = Gdi.Region.FromHrgn(hrgn);
		using Gdi.Drawing2D.Matrix identity = new();
		Region region = new();
		region.MakeEmpty();
		foreach (RectangleF r in native.GetRegionScans(identity))
		{
			region.Union(new RectangleF(r.X, r.Y, r.Width, r.Height));
		}

		return region;
	}

	[SupportedOSPlatform("windows6.1")]
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static IntPtr GetHrgnCore(Region device)
	{
		using Gdi.Region native = new();
		native.MakeEmpty();
		using (Matrix identity = new())
		{
			foreach (RectangleF r in device.GetRegionScans(identity))
			{
				native.Union(r);
			}
		}

		using Gdi.Bitmap surface = new(1, 1);
		using Gdi.Graphics graphics = Gdi.Graphics.FromImage(surface);
		return native.GetHrgn(graphics);
	}

	[SupportedOSPlatform("windows6.1")]
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void ReleaseHrgnCore(IntPtr hrgn)
	{
		using Gdi.Region native = new();
		native.ReleaseHrgn(hrgn);
	}
}
