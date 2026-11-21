// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;

namespace System.Drawing;

/// <summary>
/// Provides methods for creating graphics buffers that can be used for double buffering.
/// </summary>
/// <remarks>
/// <para>
/// A buffer is an offscreen 32 bpp premultiplied ARGB <see cref="Bitmap"/> the size of the target rectangle (its
/// memory comes from the library's bitmap pool). The context keeps the last buffer that fits in
/// <see cref="MaximumBuffer"/> and reuses it for the next <see cref="Allocate(Graphics, Rectangle)"/> that fits in
/// it; a larger request gets a temporary buffer, released when its <see cref="BufferedGraphics"/> is disposed.
/// </para>
/// <para>
/// Every allocated buffer starts transparent: a reused buffer is cleared, so nothing drawn for one caller reaches
/// another (a context, notably <see cref="BufferedGraphicsManager.Current"/>, can be shared by unrelated code).
/// <see cref="Allocate(Graphics, Rectangle)"/> is thread-safe: while the kept buffer is in use, other allocations get
/// temporary buffers.
/// </para>
/// </remarks>
public sealed class BufferedGraphicsContext : IDisposable
{
	private readonly object sync = new();
	private Size maximumBuffer = new(225, 96);

	// The buffer kept for reuse, whether a BufferedGraphics currently uses it, and whether it must be dropped when
	// that BufferedGraphics is disposed (Invalidate, Dispose or a smaller MaximumBuffer while in use).
	private Bitmap? buffer;
	private bool bufferInUse;
	private bool dropWhenReleased;
	private bool isDisposed;

	/// <summary>
	/// Initializes a new instance of the <see cref="BufferedGraphicsContext"/> class.
	/// </summary>
	public BufferedGraphicsContext()
	{
	}

	/// <summary>
	/// Finalizes an instance of the <see cref="BufferedGraphicsContext"/> class.
	/// </summary>
	~BufferedGraphicsContext() => this.Dispose(false);

	/// <summary>
	/// Gets or sets the maximum size of the buffer to use.
	/// </summary>
	/// <exception cref="ArgumentException">The height or width of the size is less than or equal to zero.</exception>
	/// <remarks>
	/// Requests within this size reuse the context's buffer; larger ones get a temporary buffer. Making it smaller than
	/// the kept buffer releases that buffer.
	/// </remarks>
	// GDI+ parity: unverified (the default of 225 x 96; the misc/buffered-graphics-* corpus cases record it).
	public Size MaximumBuffer
	{
		get => this.maximumBuffer;
		set
		{
			if (value.Width <= 0 || value.Height <= 0)
			{
				throw new ArgumentException("The size is not valid: its width and height must be greater than zero.", nameof(value));
			}

			lock (this.sync)
			{
				this.maximumBuffer = value;
				if (this.buffer is { } kept && (kept.Width > value.Width || kept.Height > value.Height))
				{
					this.DropBuffer();
				}
			}
		}
	}

	/// <summary>
	/// Creates a graphics buffer of the specified size for drawing that is then rendered to <paramref name="targetGraphics"/>.
	/// </summary>
	/// <param name="targetGraphics">The <see cref="Graphics"/> that <see cref="BufferedGraphics.Render()"/> draws to.</param>
	/// <param name="targetRectangle">The area of the target the buffer covers, in device pixels.</param>
	/// <returns>
	/// A <see cref="BufferedGraphics"/> whose <see cref="BufferedGraphics.Graphics"/> draws to the buffer, in the
	/// coordinates of the target (the buffer's upper-left pixel is <paramref name="targetRectangle"/>'s location).
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="targetGraphics"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The context is disposed.</exception>
	public BufferedGraphics Allocate(Graphics targetGraphics, Rectangle targetRectangle)
	{
		Arguments.ThrowIfNull(targetGraphics);
		return this.AllocateCore(targetGraphics, IntPtr.Zero, targetRectangle);
	}

	/// <summary>
	/// Creates a graphics buffer of the specified size for drawing that is then rendered to a Windows device context.
	/// </summary>
	/// <param name="targetDC">The device context that <see cref="BufferedGraphics.Render()"/> draws to.</param>
	/// <param name="targetRectangle">The area of the device context the buffer covers, in device pixels.</param>
	/// <returns>A <see cref="BufferedGraphics"/> whose <see cref="BufferedGraphics.Graphics"/> draws to the buffer.</returns>
	/// <exception cref="PlatformNotSupportedException">Not on Windows: device contexts exist only there.</exception>
	public BufferedGraphics Allocate(IntPtr targetDC, Rectangle targetRectangle)
	{
		if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
		{
			throw new PlatformNotSupportedException("Device contexts (HDC) exist only on Windows.");
		}

		return this.AllocateCore(null, targetDC, targetRectangle);
	}

	/// <summary>
	/// Disposes of the current graphics buffer, if a buffer has been allocated and has not yet been disposed.
	/// </summary>
	/// <remarks>A buffer in use is released when its <see cref="BufferedGraphics"/> is disposed.</remarks>
	public void Invalidate()
	{
		lock (this.sync)
		{
			this.DropBuffer();
		}
	}

	/// <summary>
	/// Releases all resources used by the <see cref="BufferedGraphicsContext"/>.
	/// </summary>
	public void Dispose()
	{
		this.Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Gives a buffer back when its <see cref="BufferedGraphics"/> is disposed: the kept buffer stays for reuse unless
	/// it was dropped meanwhile; a temporary buffer is disposed.
	/// </summary>
	/// <param name="bitmap">The buffer.</param>
	internal void Release(Bitmap bitmap)
	{
		lock (this.sync)
		{
			if (ReferenceEquals(bitmap, this.buffer))
			{
				this.bufferInUse = false;
				if (!this.dropWhenReleased)
				{
					return;
				}

				this.buffer = null;
				this.dropWhenReleased = false;
			}
		}

		bitmap.Dispose();
	}

	private BufferedGraphics AllocateCore(Graphics? targetGraphics, IntPtr targetDC, Rectangle targetRectangle)
	{
		// GDI+ parity: unverified (an empty target rectangle; a buffer needs at least one pixel).
		int width = Math.Max(1, targetRectangle.Width);
		int height = Math.Max(1, targetRectangle.Height);
		Bitmap bitmap;
		bool reused = false;
		lock (this.sync)
		{
			Arguments.ThrowIfDisposed(this.isDisposed, this);
			bool fits = width <= this.maximumBuffer.Width && height <= this.maximumBuffer.Height;
			if (fits && !this.bufferInUse && this.buffer is { } kept && kept.Width >= width && kept.Height >= height)
			{
				bitmap = kept;
				reused = true;
			}
			else if (fits && !this.bufferInUse)
			{
				// Replace the kept buffer with one that also holds this request (a context that draws several sizes
				// keeps the largest, up to the maximum).
				int keptWidth = this.buffer?.Width ?? 0;
				int keptHeight = this.buffer?.Height ?? 0;
				this.buffer?.Dispose();
				this.buffer = null;
				bitmap = new Bitmap(Math.Max(width, keptWidth), Math.Max(height, keptHeight), PixelFormat.Format32bppPArgb);
				this.buffer = bitmap;
			}
			else
			{
				bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
			}

			if (ReferenceEquals(bitmap, this.buffer))
			{
				this.bufferInUse = true;
				this.dropWhenReleased = false;
			}
		}

		Graphics graphics;
		try
		{
			graphics = Graphics.FromImage(bitmap);
			if (reused)
			{
				// A reused buffer starts transparent, like a new one.
				graphics.CompositingMode = Drawing2D.CompositingMode.SourceCopy;
				graphics.Clear(Color.Transparent);
				graphics.CompositingMode = Drawing2D.CompositingMode.SourceOver;
			}

			// The buffer graphics draws in the coordinates of the target.
			graphics.TranslateTransform(-targetRectangle.X, -targetRectangle.Y);
		}
		catch
		{
			this.Release(bitmap);
			throw;
		}

		return new BufferedGraphics(this, bitmap, graphics, targetGraphics, targetDC, targetRectangle);
	}

	/// <summary>Drops the kept buffer now, or when its <see cref="BufferedGraphics"/> is disposed. Under the lock.</summary>
	private void DropBuffer()
	{
		if (this.buffer is null)
		{
			return;
		}

		if (this.bufferInUse)
		{
			this.dropWhenReleased = true;
			return;
		}

		this.buffer.Dispose();
		this.buffer = null;
	}

	private void Dispose(bool disposing)
	{
		if (!disposing)
		{
			// The bitmap has its own finalizer.
			return;
		}

		lock (this.sync)
		{
			this.isDisposed = true;
			this.DropBuffer();
		}
	}
}
