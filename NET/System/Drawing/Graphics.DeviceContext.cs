// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
/// <remarks>
/// The device context members (<see cref="IDeviceContext"/>) and <see cref="GetNearestColor"/>.
/// </remarks>
public partial class Graphics : IDeviceContext
{
	// The Windows device context of GetHdc, until ReleaseHdc.
	private DeviceContextSession? deviceContext;

	/// <summary>
	/// Gets the handle to the device context associated with this <see cref="Graphics"/>.
	/// </summary>
	/// <returns>Handle to the device context associated with this <see cref="Graphics"/>.</returns>
	/// <exception cref="PlatformNotSupportedException">Not on Windows: device contexts exist only there.</exception>
	/// <exception cref="InvalidOperationException">A device context is already taken and not released.</exception>
	/// <exception cref="NotSupportedException">The graphics draws on an image that is neither a bitmap nor a metafile
	/// being recorded.</exception>
	/// <remarks>
	/// <para>
	/// On Windows the pixels of the target image are copied into a 32 bits-per-pixel DIB section whose device context
	/// is returned, and copied back by <see cref="ReleaseHdc()"/>: GDI drawing done on the handle in between lands in
	/// the image, opaque (GDI has no alpha); the pixels GDI did not change keep their alpha. Like GDI+, the device
	/// context does not apply the world transformation or the clip of this <see cref="Graphics"/>, and this
	/// <see cref="Graphics"/> must not be used until the handle is released.
	/// </para>
	/// <para>
	/// A graphics that records into a metafile (a print preview page, for example) returns the device context of a GDI
	/// enhanced metafile whose frame is the drawing surface: <see cref="ReleaseHdc()"/> records what GDI drew on it
	/// (TextRenderer, GDI calls) as an EMF image over the surface. Its device units are the pixels of the printer for
	/// the pages of the Windows printing backend, as with GDI+, otherwise those of the display (96 dpi with the default
	/// settings), mapped onto the surface.
	/// </para>
	/// </remarks>
	// GDI+ parity: unverified (the alpha GDI+ gives the pixels GDI draws on the handle, and those it does not change).
	public IntPtr GetHdc()
	{
		this.ThrowIfDisposed();
		if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
		{
			throw new PlatformNotSupportedException("Device contexts (HDC) exist only on Windows.");
		}

		if (this.deviceContext is not null)
		{
			throw new InvalidOperationException("Object is currently in use elsewhere.");
		}

		if (this.recorder is Pdf.Writing.PdfPageRecorder)
		{
			throw new NotSupportedException("A device context is not available for a Graphics that draws a PDF page.");
		}

		if (this.recorder is not null)
		{
			this.deviceContext = DeviceContextSession.OpenRecording(this);
			return this.deviceContext.Hdc;
		}

		if (this.image is not Bitmap bitmap)
		{
			throw new NotSupportedException("A device context is available only for a Graphics that draws on a Bitmap or records a Metafile.");
		}

		this.deviceContext = DeviceContextSession.Open(bitmap);
		return this.deviceContext.Hdc;
	}

	/// <summary>
	/// Releases a device context handle obtained by a previous call to the <see cref="GetHdc"/> method of this
	/// <see cref="Graphics"/>.
	/// </summary>
	/// <remarks>Nothing happens when no device context is taken.</remarks>
	public void ReleaseHdc()
	{
		DeviceContextSession? session = this.deviceContext;
		if (session is null)
		{
			return;
		}

		this.deviceContext = null;
		if (OperatingSystem.IsWindowsVersionAtLeast(6, 1))
		{
			session.Close();
		}
	}

	/// <summary>
	/// Releases a device context handle obtained by a previous call to the <see cref="GetHdc"/> method of this
	/// <see cref="Graphics"/>.
	/// </summary>
	/// <param name="hdc">Handle to a device context obtained by a previous call to <see cref="GetHdc"/>.</param>
	/// <exception cref="ArgumentException"><paramref name="hdc"/> is not the handle <see cref="GetHdc"/> returned.</exception>
	public void ReleaseHdc(IntPtr hdc)
	{
		if (this.deviceContext is { } session && session.Hdc != hdc)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(hdc));
		}

		this.ReleaseHdc();
	}

	/// <summary>
	/// Releases a handle to a device context.
	/// </summary>
	/// <param name="hdc">Handle to a device context.</param>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public void ReleaseHdcInternal(IntPtr hdc) => this.ReleaseHdc(hdc);

	/// <summary>
	/// Gets the nearest color to the specified <see cref="Color"/> structure.
	/// </summary>
	/// <param name="color"><see cref="Color"/> structure for which to find a match.</param>
	/// <returns>
	/// A <see cref="Color"/> structure that represents the nearest color to the one specified with the
	/// <paramref name="color"/> parameter, as an unnamed ARGB value: on a 16 bits-per-pixel RGB target
	/// (<see cref="PixelFormat.Format16bppRgb555"/>, <see cref="PixelFormat.Format16bppRgb565"/>) the color quantized to
	/// the target's channels and made opaque; on the other targets (24, 32, 48 and 64 bits per pixel) the color itself,
	/// alpha included.
	/// </returns>
	/// <remarks>
	/// The 16 bits-per-pixel quantization keeps the high bits of each channel without replicating them into the low
	/// bits (5 bits: <c>v &amp; 0xF8</c>, 6 bits: <c>v &amp; 0xFC</c>), so red <c>#FFFF0000</c> becomes <c>#FFF80000</c>.
	/// GDI+ maps the color to the halftone palette only for 8 bits-per-pixel display device contexts, which this
	/// library does not create (<c>Graphics.FromHdc</c> is not supported).
	/// </remarks>
	// GDI+ parity: verified by the misc/get-nearest-color-* goldens (System.Drawing.Common 9.0.23, 10 formats).
	// Format16bppArgb1555 and Format16bppGrayScale have no golden and keep the color.
	public Color GetNearestColor(Color color)
	{
		this.ThrowIfDisposed();
		int argb = color.ToArgb();
		PixelFormat format = this.image is Bitmap ? this.image.PixelFormat : PixelFormat.Format32bppArgb;
		return format switch
		{
			PixelFormat.Format16bppRgb555 => Color.FromArgb(unchecked((int)0xFF000000) | (argb & 0xF8F8F8)),
			PixelFormat.Format16bppRgb565 => Color.FromArgb(unchecked((int)0xFF000000) | (argb & 0xF8FCF8)),
			_ => Color.FromArgb(argb),
		};
	}

	/// <summary>Releases a device context still taken when this graphics is disposed.</summary>
	private void ReleaseDeviceContextOnDispose() => this.ReleaseHdc();

	/// <summary>
	/// A DIB section with the pixels of the target image and its device context, between <see cref="GetHdc"/> and
	/// <see cref="ReleaseHdc()"/>.
	/// </summary>
	private sealed class DeviceContextSession
	{
		private readonly Bitmap? target;
		private readonly object? surface;
		private readonly byte[]? original;
		private readonly Graphics? recording;

		private DeviceContextSession(Bitmap target, object surface, byte[] original, IntPtr hdc)
		{
			this.target = target;
			this.surface = surface;
			this.original = original;
			this.Hdc = hdc;
		}

		private DeviceContextSession(Graphics recording, IntPtr hdc)
		{
			this.recording = recording;
			this.Hdc = hdc;
		}

		/// <summary>Gets the device context handle.</summary>
		public IntPtr Hdc { get; }

		/// <summary>Copies the image into a DIB section and returns the session of its memory device context.</summary>
		/// <param name="target">The image.</param>
		/// <returns>The session.</returns>
		[SupportedOSPlatform("windows6.1")]
		public static unsafe DeviceContextSession Open(Bitmap target)
		{
			int width = target.Width, height = target.Height;
			GdiHandles.DibSurface surface = new(width, height);
			try
			{
				GdiHandles.ReadPixels(target, PixelFormat.Format32bppArgb, surface.Bits);
				byte[] original = new byte[(long)width * height * 4];
				Marshal.Copy((IntPtr)surface.Bits, original, 0, original.Length);
				return new DeviceContextSession(target, surface, original, surface.Hdc);
			}
			catch
			{
				surface.Dispose();
				throw;
			}
		}

		/// <summary>
		/// Creates a GDI enhanced metafile whose frame is the drawing surface of a recording graphics and returns its
		/// device context.
		/// </summary>
		/// <param name="graphics">The recording graphics.</param>
		/// <returns>The session.</returns>
		[SupportedOSPlatform("windows6.1")]
		public static unsafe DeviceContextSession OpenRecording(Graphics graphics)
		{
			RectangleF surface = graphics.SurfaceBounds;
			Printing.Native.Win32Printing.RECT frame = new()
			{
				Left = 0,
				Top = 0,
				Right = (int)MathF.Round(surface.Width * 2540F / graphics.DpiX),
				Bottom = (int)MathF.Round(surface.Height * 2540F / graphics.DpiY),
			};

			// Against the device of the recording when it is known (a printer: GDI then works in its pixels, as with
			// GDI+), otherwise against the display.
			IntPtr reference = graphics.image is Metafile metafile ? metafile.RecordingReferenceHdc : IntPtr.Zero;
			IntPtr hdc = Printing.Native.Win32Printing.CreateEnhMetaFile(reference, null, &frame, null);
			if (hdc == IntPtr.Zero)
			{
				throw new Win32Exception(Marshal.GetLastWin32Error());
			}

			return new DeviceContextSession(graphics, hdc);
		}

		/// <summary>
		/// Copies the DIB section back into the image and frees it: the pixels GDI changed become opaque, the others
		/// keep their alpha.
		/// </summary>
		[SupportedOSPlatform("windows6.1")]
		public unsafe void Close()
		{
			if (this.recording is { } recording)
			{
				this.CloseRecording(recording);
				return;
			}

			var surface = (GdiHandles.DibSurface)this.surface!;
			try
			{
				byte* bits = surface.Bits;
				byte[] original = this.original!;
				fixed (byte* before = original)
				{
					for (long i = 0; i < original.Length; i += 4)
					{
						if (*(uint*)(bits + i) != *(uint*)(before + i))
						{
							bits[i + 3] = 255;
						}
					}
				}

				GdiHandles.WritePixels(this.target!, PixelFormat.Format32bppArgb, bits);
			}
			finally
			{
				surface.Dispose();
			}
		}

		/// <summary>
		/// Closes the GDI metafile of a recording graphics and records it as an image over the drawing surface (in
		/// device pixels: the world transformation does not apply, as for any device context).
		/// </summary>
		/// <param name="recording">The recording graphics.</param>
		[SupportedOSPlatform("windows6.1")]
		private unsafe void CloseRecording(Graphics recording)
		{
			IntPtr hemf = Printing.Native.Win32Printing.CloseEnhMetaFile(this.Hdc);
			if (hemf == IntPtr.Zero)
			{
				return;
			}

			byte[] bytes;
			try
			{
				uint size = Printing.Native.Win32Printing.GetEnhMetaFileBits(hemf, 0, null);
				bytes = new byte[size];
				fixed (byte* p = bytes)
				{
					Printing.Native.Win32Printing.GetEnhMetaFileBits(hemf, size, p);
				}
			}
			finally
			{
				Printing.Native.Win32Printing.DeleteEnhMetaFile(hemf);
			}

			// A metafile with no drawing: the header and EMR_EOF only.
			if (!Imaging.Metafiles.EmfHeader.TryRead(bytes, out Imaging.Metafiles.EmfHeader? header) || header is null || header.Records <= 2)
			{
				return;
			}

			RectangleF surface = recording.SurfaceBounds;
			Matrix3x2 worldToDevice = recording.GetWorldToDevice();
			if (!Matrix3x2.Invert(worldToDevice, out Matrix3x2 deviceToWorld))
			{
				return;
			}

			PointF[] corners =
			[
				Map(surface.Left, surface.Top),
				Map(surface.Right, surface.Top),
				Map(surface.Left, surface.Bottom),
			];
			using Metafile image = new(bytes);
			recording.DrawImage(image, corners);

			PointF Map(float x, float y)
			{
				Vector2 v = Vector2.Transform(new Vector2(x, y), deviceToWorld);
				return new PointF(v.X, v.Y);
			}
		}
	}
}
