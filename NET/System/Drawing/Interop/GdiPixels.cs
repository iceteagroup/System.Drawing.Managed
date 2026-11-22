// Copyright (c) Ice Tea Group LLC.

extern alias sdc;

using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Gdi = sdc::System.Drawing;

namespace System.Drawing;

/// <summary>
/// Exact pixel copies between SDM bitmaps and System.Drawing.Common (GDI+) bitmaps, and the GDI block transfer, for
/// the members that hand out or take Windows handles. Callers check <see cref="SystemDrawingCommon.Require"/> first.
/// </summary>
/// <remarks>
/// The copies go through <c>LockBits</c> in 32bpp formats, so they keep every pixel and the resolution (the conversion
/// operators of <see cref="Image"/> go through an encoded image instead, and cache it).
/// </remarks>
[SupportedOSPlatform("windows6.1")]
internal static unsafe class GdiPixels
{
	/// <summary>The raster operation of <see cref="BitBlt"/> that copies the source.</summary>
	internal const uint SrcCopy = 0x00CC0020;

	/// <summary>Copies <paramref name="bitmap"/> into a new GDI+ bitmap of <paramref name="format"/>.</summary>
	/// <param name="bitmap">The bitmap.</param>
	/// <param name="format">A 32bpp format: <see cref="PixelFormat.Format32bppArgb"/> or <see cref="PixelFormat.Format32bppRgb"/>.</param>
	/// <returns>The GDI+ bitmap.</returns>
	[MethodImpl(MethodImplOptions.NoInlining)]
	internal static Gdi.Bitmap ToGdi(Bitmap bitmap, PixelFormat format = PixelFormat.Format32bppArgb)
	{
		int width = bitmap.Width;
		int height = bitmap.Height;
		Gdi.Bitmap native = new(width, height, (Gdi.Imaging.PixelFormat)format);
		try
		{
			native.SetResolution(bitmap.HorizontalResolution, bitmap.VerticalResolution);
			Rectangle rect = new(0, 0, width, height);
			BitmapData source = bitmap.LockBits(rect, ImageLockMode.ReadOnly, format);
			try
			{
				Gdi.Imaging.BitmapData target = native.LockBits(new Rectangle(0, 0, width, height), Gdi.Imaging.ImageLockMode.WriteOnly, (Gdi.Imaging.PixelFormat)format);
				try
				{
					CopyRows(source.Scan0, source.Stride, target.Scan0, target.Stride, width * 4, height);
				}
				finally
				{
					native.UnlockBits(target);
				}
			}
			finally
			{
				bitmap.UnlockBits(source);
			}

			return native;
		}
		catch
		{
			native.Dispose();
			throw;
		}
	}

	/// <summary>Copies a GDI+ bitmap into a new SDM bitmap.</summary>
	/// <param name="native">The GDI+ bitmap.</param>
	/// <returns>The bitmap: 32bpp RGB when <paramref name="native"/> has no alpha (a bitmap from a GDI handle), else 32bpp ARGB.</returns>
	[MethodImpl(MethodImplOptions.NoInlining)]
	internal static Bitmap FromGdi(Gdi.Bitmap native)
	{
		int width = native.Width;
		int height = native.Height;
		PixelFormat format = Gdi.Image.IsAlphaPixelFormat(native.PixelFormat) ? PixelFormat.Format32bppArgb : PixelFormat.Format32bppRgb;
		Bitmap bitmap = new(width, height, format);
		try
		{
			bitmap.SetResolution(native.HorizontalResolution, native.VerticalResolution);
			Gdi.Imaging.BitmapData source = native.LockBits(new Rectangle(0, 0, width, height), Gdi.Imaging.ImageLockMode.ReadOnly, (Gdi.Imaging.PixelFormat)format);
			try
			{
				BitmapData target = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, format);
				try
				{
					CopyRows(source.Scan0, source.Stride, target.Scan0, target.Stride, width * 4, height);
				}
				finally
				{
					bitmap.UnlockBits(target);
				}
			}
			finally
			{
				native.UnlockBits(source);
			}

			return bitmap;
		}
		catch
		{
			bitmap.Dispose();
			throw;
		}
	}

	/// <summary>The GDI <c>BitBlt</c> function.</summary>
	/// <param name="hdc">The target device context.</param>
	/// <param name="x">The left of the target rectangle.</param>
	/// <param name="y">The top of the target rectangle.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="hdcSource">The source device context.</param>
	/// <param name="sourceX">The left of the source rectangle.</param>
	/// <param name="sourceY">The top of the source rectangle.</param>
	/// <param name="rop">The raster operation (<see cref="SrcCopy"/>).</param>
	/// <returns>True on success.</returns>
	[DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	internal static extern bool BitBlt(IntPtr hdc, int x, int y, int width, int height, IntPtr hdcSource, int sourceX, int sourceY, uint rop);

	private static void CopyRows(IntPtr source, int sourceStride, IntPtr target, int targetStride, int rowBytes, int height)
	{
		byte* s = (byte*)source;
		byte* t = (byte*)target;
		for (int y = 0; y < height; y++)
		{
			Buffer.MemoryCopy(s + ((long)y * sourceStride), t + ((long)y * targetStride), rowBytes, rowBytes);
		}
	}
}
