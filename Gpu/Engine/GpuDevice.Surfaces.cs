// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine;
using static System.Drawing.Gpu.Wgpu;

namespace System.Drawing.Gpu;

/// <content>Windows.</content>
internal sealed unsafe partial class GpuDevice
{
	/// <summary>Creates the surface of a window, or returns 0.</summary>
	public static nint CreateSurface(in WindowTarget target)
	{
		SurfaceSource source = target.Kind switch
		{
			WindowTargetKind.MetalLayer => new SurfaceSource { SType = 4, First = target.Handle },
			WindowTargetKind.X11Window => new SurfaceSource { SType = 6, First = target.Display, Second = (ulong)target.Handle },
			WindowTargetKind.WaylandSurface => new SurfaceSource { SType = 7, First = target.Display, Second = (ulong)target.Handle },
			_ => new SurfaceSource { SType = 5, First = target.Display, Second = (ulong)target.Handle },
		};
		SurfaceDescriptor descriptor = new() { Next = &source };
		return wgpuInstanceCreateSurface(instance, &descriptor);
	}

	/// <summary>Prepares a surface for pictures of a size.</summary>
	/// <returns><see langword="false"/> when this device cannot copy pictures to it.</returns>
	/// <exception cref="GpuException">The device failed.</exception>
	public bool Configure(nint surface, int width, int height, bool opaque)
	{
		if (surface == 0)
		{
			return false;
		}

		SurfaceCapabilities can = default;
		_ = wgpuSurfaceGetCapabilities(surface, this.adapter, &can);

		// The window system puts the newest picture on the screen: nobody waits for the screen here.
		int mode = Has(can.PresentModes, can.PresentModeCount, 4) ? 4 : Has(can.PresentModes, can.PresentModeCount, 3) ? 3 : 1;
		int alpha = opaque && Has(can.AlphaModes, can.AlphaModeCount, 1) ? 1
			: Has(can.AlphaModes, can.AlphaModeCount, 2) ? 2
			: Has(can.AlphaModes, can.AlphaModeCount, 3) ? 3 : 0;
		bool fits = Has(can.Formats, can.FormatCount, Bgra8);
		wgpuSurfaceCapabilitiesFreeMembers(can);
		if (!fits)
		{
			return false;
		}

		SurfaceConfiguration settings = new()
		{
			Device = this.device,
			Format = Bgra8,
			Usage = TextureCopyDst,
			Width = (uint)width,
			Height = (uint)height,
			AlphaMode = alpha,
			PresentMode = mode,
		};
		ThrowIfFailed();
		wgpuSurfaceConfigure(surface, &settings);

		// The usages in the capabilities miss copies where these work, so trying is the only way to know. A window that takes no
		// copies leaves the device as it was.
		return Interlocked.Exchange(ref error, null) is null;

		static bool Has(int* items, nuint count, int item)
		{
			for (nuint i = 0; i < count; i++)
			{
				if (items[i] == item)
				{
					return true;
				}
			}

			return false;
		}
	}

	/// <summary>Copies an area of a picture to a configured surface of its size.</summary>
	/// <returns>What happened; <see langword="null"/> when the surface has to be configured again.</returns>
	/// <exception cref="GpuException">The device failed.</exception>
	public SurfaceResult? Present(nint surface, GpuTexture picture, Rectangle area)
	{
		SurfaceTexture next = default;
		wgpuSurfaceGetCurrentTexture(surface, &next);
		if (next.Texture == 0)
		{
			ThrowIfFailed();

			return next.Status switch
			{
				SurfaceOccluded => SurfaceResult.NotVisible,

				// The window system has no memory for a picture now, and would not have it the next time.
				SurfaceTimeout => SurfaceResult.Unavailable,
				_ => null,
			};
		}

		try
		{
			ThrowIfFailed();
			if (next.Status is not (1 or 2))
			{
				return null;
			}

			this.BeginPicture();
			this.Copy(picture, next.Texture, area, Point.Empty);
			this.Submit();
			_ = wgpuSurfacePresent(surface);
			ThrowIfFailed();
			return SurfaceResult.Shown;
		}
		finally
		{
			wgpuTextureRelease(next.Texture);
		}
	}
}
