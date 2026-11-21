// Copyright (c) Ice Tea Group LLC.

extern alias sdc;

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using Gdi = sdc::System.Drawing;

namespace System.Drawing;

/// <summary>
/// Provides a graphics buffer for double buffering.
/// </summary>
/// <remarks>
/// Created by <see cref="BufferedGraphicsContext.Allocate(Graphics, Rectangle)"/>. Draw with <see cref="Graphics"/>,
/// then <see cref="Render()"/> copies the buffer to the target. Like GDI's <c>BitBlt</c>, rendering replaces the
/// target pixels (<see cref="CompositingMode.SourceCopy"/>): transparent buffer pixels make the target transparent
/// where it has alpha. One instance must be used by one thread at a time.
/// </remarks>
public sealed class BufferedGraphics : IDisposable
{
	private readonly BufferedGraphicsContext context;
	private readonly Graphics? targetGraphics;
	private readonly IntPtr targetDC;
	private readonly Rectangle targetRectangle;
	private Bitmap? buffer;
	private Graphics? graphics;

	internal BufferedGraphics(BufferedGraphicsContext context, Bitmap buffer, Graphics graphics, Graphics? targetGraphics, IntPtr targetDC, Rectangle targetRectangle)
	{
		this.context = context;
		this.buffer = buffer;
		this.graphics = graphics;
		this.targetGraphics = targetGraphics;
		this.targetDC = targetDC;
		this.targetRectangle = targetRectangle;
	}

	/// <summary>
	/// Gets a <see cref="Drawing.Graphics"/> object that outputs to the graphics buffer.
	/// </summary>
	/// <remarks>It draws in the coordinates of the target: the buffer covers the target rectangle given to Allocate.</remarks>
	/// <exception cref="ObjectDisposedException">The buffer is disposed.</exception>
	public Graphics Graphics => this.graphics ?? throw new ObjectDisposedException(nameof(BufferedGraphics));

	/// <summary>
	/// Releases all resources used by the <see cref="BufferedGraphics"/> object.
	/// </summary>
	/// <remarks>The context keeps its reusable buffer for the next allocation.</remarks>
	public void Dispose()
	{
		Graphics? g = this.graphics;
		Bitmap? b = this.buffer;
		this.graphics = null;
		this.buffer = null;
		g?.Dispose();
		if (b is not null)
		{
			this.context.Release(b);
		}
	}

	/// <summary>
	/// Writes the contents of the graphics buffer to the default device: the <see cref="Drawing.Graphics"/> or the device
	/// context given to Allocate.
	/// </summary>
	public void Render()
	{
		if (this.targetGraphics is not null)
		{
			this.Render(this.targetGraphics);
		}
		else
		{
			this.Render(this.targetDC);
		}
	}

	/// <summary>
	/// Writes the contents of the graphics buffer to the specified <see cref="Drawing.Graphics"/> object.
	/// </summary>
	/// <param name="target">A <see cref="Drawing.Graphics"/> object to which to write the contents of the graphics buffer.</param>
	/// <remarks>
	/// The buffer is copied to the target rectangle in device pixels (the target's world and page transformations do
	/// not apply, nor does its clip, as for GDI's <c>BitBlt</c>), replacing the pixels with the buffer's premultiplied
	/// colors made opaque (pixels never drawn come out black).
	/// </remarks>
	// GDI+ parity: verified by misc/buffered-graphics-render-sourcecopy and -render-target-transform: the buffer lands at
	// the allocated device rectangle whatever the target's transform and clip, and its premultiplied colors come out
	// opaque (untouched pixels black, a half-transparent yellow as olive).
	public void Render(Graphics? target)
	{
		if (target is null || this.buffer is not { } bitmap)
		{
			return;
		}

		GraphicsState state = target.Save();
		try
		{
			target.ResetTransform();
			target.ResetClip();
			target.PageUnit = GraphicsUnit.Pixel;
			target.PageScale = 1F;
			target.InterpolationMode = InterpolationMode.NearestNeighbor;
			target.PixelOffsetMode = PixelOffsetMode.Half;
			Rectangle r = this.targetRectangle;
			var dest = new Rectangle(r.X, r.Y, Math.Max(1, r.Width), Math.Max(1, r.Height));

			// Like the GDI BitBlt of the 32 bpp buffer: its premultiplied colors land opaque, which is the buffer
			// composited over opaque black.
			target.CompositingMode = CompositingMode.SourceCopy;
			target.FillRectangle(Brushes.Black, dest);
			target.CompositingMode = CompositingMode.SourceOver;
			target.DrawImage(bitmap, dest, 0, 0, dest.Width, dest.Height, GraphicsUnit.Pixel);
		}
		finally
		{
			target.Restore(state);
		}
	}

	/// <summary>
	/// Writes the contents of the graphics buffer to the device context associated with the specified handle.
	/// </summary>
	/// <param name="targetDC">The device context to which to write the contents of the graphics buffer.</param>
	/// <exception cref="PlatformNotSupportedException">Not on Windows: device contexts exist only there.</exception>
	public void Render(IntPtr targetDC)
	{
		if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
		{
			throw new PlatformNotSupportedException("Device contexts (HDC) exist only on Windows.");
		}

		if (targetDC == IntPtr.Zero || this.buffer is not { } bitmap)
		{
			return;
		}

		SystemDrawingCommon.Require("device contexts (BufferedGraphics.Render)");
		RenderToDeviceContext(bitmap, targetDC, this.targetRectangle);
	}

	/// <summary>Copies the buffer to a device context through GDI+.</summary>
	[SupportedOSPlatform("windows6.1")]
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static unsafe void RenderToDeviceContext(Bitmap bitmap, IntPtr targetDC, Rectangle targetRectangle)
	{
		int width = Math.Max(1, targetRectangle.Width);
		int height = Math.Max(1, targetRectangle.Height);
		using Gdi.Bitmap native = new(width, height, Gdi.Imaging.PixelFormat.Format32bppPArgb);
		var rect = new Rectangle(0, 0, width, height);
		BitmapData source = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
		try
		{
			Gdi.Imaging.BitmapData dest = native.LockBits(rect, Gdi.Imaging.ImageLockMode.WriteOnly, Gdi.Imaging.PixelFormat.Format32bppPArgb);
			try
			{
				for (int y = 0; y < height; y++)
				{
					new ReadOnlySpan<byte>((byte*)source.Scan0 + ((long)y * source.Stride), width * 4)
						.CopyTo(new Span<byte>((byte*)dest.Scan0 + ((long)y * dest.Stride), width * 4));
				}
			}
			finally
			{
				native.UnlockBits(dest);
			}
		}
		finally
		{
			bitmap.UnlockBits(source);
		}

		using Gdi.Graphics g = Gdi.Graphics.FromHdc(targetDC);
		g.CompositingMode = Gdi.Drawing2D.CompositingMode.SourceCopy;
		g.DrawImage(native, targetRectangle.X, targetRectangle.Y, width, height);
	}
}
