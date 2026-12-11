// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.Drawing.Engine.Memory;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Pixels;

/// <summary>The GDI+ <c>ImageLockMode</c> flags (same numeric values).</summary>
[Flags]
internal enum LockModeKind
{
	/// <summary>The locked pixels are read.</summary>
	ReadOnly = 0x0001,

	/// <summary>The locked pixels are written back on unlock.</summary>
	WriteOnly = 0x0002,

	/// <summary>Read and written back.</summary>
	ReadWrite = ReadOnly | WriteOnly,

	/// <summary>The caller supplies the buffer (Scan0 and Stride of the BitmapData passed in).</summary>
	UserInputBuffer = 0x0004,
}

/// <summary>
/// A LockBits lock on a rectangle of a <see cref="PixelBuffer"/>, with GDI+ semantics: a zero-copy view of the
/// buffer when the requested layout matches (and the rectangle starts on a byte boundary), otherwise a pinned copy
/// converted to the requested layout and converted back on <see cref="Unlock"/> when the mode includes
/// <see cref="LockModeKind.WriteOnly"/>. One lock per buffer at a time.
/// </summary>
/// <remarks>
/// Exceptions (the coordinator maps them to System.Drawing's): <see cref="ArgumentException"/> for an empty or
/// out-of-bounds rectangle, an invalid layout or mode, or a bad user buffer (GDI+ InvalidParameter);
/// <see cref="InvalidOperationException"/> when the buffer is already locked (GDI+ WrongState, "Bitmap region is
/// already locked").
/// </remarks>
internal sealed unsafe class PixelLock : IDisposable
{
	private readonly PixelBuffer buffer;
	private GCHandle handle;
	private MemoryHandle bufferHandle;
	private bool bufferPinned;
	private byte[]? copy;
	private uint[]? lockPalette;
	private bool active;

	private PixelLock(PixelBuffer buffer, Rectangle rect, LockModeKind mode, PixelLayout layout)
	{
		this.buffer = buffer;
		this.Rect = rect;
		this.Mode = mode;
		this.Layout = layout;
	}

	/// <summary>Gets the locked rectangle, in buffer pixels.</summary>
	public Rectangle Rect { get; }

	/// <summary>Gets the lock mode.</summary>
	public LockModeKind Mode { get; }

	/// <summary>Gets the layout of the locked data.</summary>
	public PixelLayout Layout { get; }

	/// <summary>Gets the width of the locked data in pixels.</summary>
	public int Width => this.Rect.Width;

	/// <summary>Gets the height of the locked data in rows.</summary>
	public int Height => this.Rect.Height;

	/// <summary>Gets the address of the first locked pixel (BitmapData.Scan0).</summary>
	public IntPtr Scan0 { get; private set; }

	/// <summary>Gets the distance between rows in bytes (BitmapData.Stride); negative for a bottom-up user buffer.</summary>
	public int Stride { get; private set; }

	/// <summary>Gets a value indicating whether <see cref="Scan0"/> points straight into the buffer (no conversion, no copy).</summary>
	public bool IsDirect { get; private set; }

	/// <summary>Gets a value indicating whether the lock is still held.</summary>
	public bool IsActive => this.active;

	/// <summary>Gets the number of bytes of pixel data in one locked row.</summary>
	public int RowBytes => (int)((((long)this.Width * PixelLayoutInfo.BitsPerPixel(this.Layout)) + 7) / 8);

	/// <summary>Locks <paramref name="rect"/> of <paramref name="buffer"/>.</summary>
	/// <param name="buffer">The buffer.</param>
	/// <param name="rect">The rectangle; must lie inside the buffer and be non-empty.</param>
	/// <param name="mode">ReadOnly, WriteOnly or ReadWrite, optionally with UserInputBuffer.</param>
	/// <param name="layout">The layout of the data the caller sees.</param>
	/// <param name="userScan0">With UserInputBuffer: the caller's buffer.</param>
	/// <param name="userStride">With UserInputBuffer: the caller's stride (may be negative).</param>
	/// <param name="userBufferLength">
	/// With UserInputBuffer: the number of bytes the caller's buffer holds starting at the lowest row address, or -1
	/// when unknown (as with GDI+, the caller then guarantees the size).
	/// </param>
	/// <returns>The lock; call <see cref="Unlock"/> (or dispose it) to release it.</returns>
	public static PixelLock Lock(PixelBuffer buffer, Rectangle rect, LockModeKind mode, PixelLayout layout, IntPtr userScan0 = default, int userStride = 0, long userBufferLength = -1)
	{
		Arguments.ThrowIfNull(buffer);
		if (rect.Width <= 0 || rect.Height <= 0 || rect.X < 0 || rect.Y < 0 ||
			(long)rect.X + rect.Width > buffer.Width || (long)rect.Y + rect.Height > buffer.Height)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(rect));
		}

		if ((mode & ~(LockModeKind.ReadWrite | LockModeKind.UserInputBuffer)) != 0 || (mode & LockModeKind.ReadWrite) == 0)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(mode));
		}

		if (!IsValidLayout(layout))
		{
			throw new ArgumentException("Parameter is not valid.", nameof(layout));
		}

		if (buffer.IsLocked)
		{
			throw new InvalidOperationException("Bitmap region is already locked.");
		}

		PixelLock l = new PixelLock(buffer, rect, mode, layout);
		try
		{
			int bpp = PixelLayoutInfo.BitsPerPixel(layout);
			if ((mode & LockModeKind.UserInputBuffer) != 0)
			{
				long rowBytes = (((long)rect.Width * bpp) + 7) / 8;
				if (userScan0 == IntPtr.Zero || Math.Abs((long)userStride) < rowBytes)
				{
					throw new ArgumentException("Parameter is not valid.", nameof(userStride));
				}

				if (userBufferLength >= 0 && (Math.Abs((long)userStride) * (rect.Height - 1)) + rowBytes > userBufferLength)
				{
					throw new ArgumentException("Parameter is not valid.", nameof(userBufferLength));
				}

				l.Scan0 = userScan0;
				l.Stride = userStride;
			}
			else if (layout == buffer.Layout && ((long)rect.X * bpp) % 8 == 0)
			{
				l.bufferHandle = buffer.Pin();
				l.bufferPinned = true;
				l.Scan0 = (IntPtr)l.bufferHandle.Pointer + (nint)(((long)rect.Y * buffer.Stride) + (((long)rect.X * bpp) / 8));
				l.Stride = buffer.Stride;
				l.IsDirect = true;
			}
			else
			{
				int stride = PixelLayoutInfo.Stride(layout, rect.Width);

				// A pooled buffer, pinned for the lifetime of the lock.
				// GDI+ parity: unverified (GDI+ leaves a write-only buffer uninitialized; zeroed here).
				int size = checked(stride * rect.Height);
				l.copy = ArrayBuffers<byte>.Rent(size);
				l.copy.AsSpan(0, size).Clear();
				l.handle = GCHandle.Alloc(l.copy, GCHandleType.Pinned);
				l.Scan0 = l.handle.AddrOfPinnedObject();
				l.Stride = stride;
			}

			// GDI+ goldens: a bitmap can be locked as an indexed layout it does not have; the data then uses the default
			// palette of that layout (the GDI+ halftone palette for 8 bpp).
			PaletteMapper? readMapper = null;
			if (!l.IsDirect && PixelLayoutInfo.IsIndexed(layout) && layout != buffer.Layout)
			{
				l.lockPalette = Palettes.CreateDefault(layout);
				readMapper = new PaletteMapper(l.lockPalette);
			}

			if (!l.IsDirect && (mode & LockModeKind.ReadOnly) != 0)
			{
				for (int y = 0; y < rect.Height; y++)
				{
					PixelConverter.ConvertRow(buffer.Layout, buffer.Row(rect.Y + y), rect.X, buffer.PaletteSpan, layout, l.Row(y), 0, readMapper, rect.Width);
				}
			}

			l.active = true;
			buffer.ActiveLock = l;
			return l;
		}
		catch
		{
			// The pin of the buffer, the pinned copy and its pooled array must not outlive a failed lock.
			l.Release();
			throw;
		}
	}

	/// <summary>Gets row <paramref name="y"/> of the locked data.</summary>
	public Span<byte> Row(int y)
	{
		if ((uint)y >= (uint)this.Height)
		{
			throw new ArgumentOutOfRangeException(nameof(y));
		}

		return new Span<byte>((byte*)this.Scan0 + ((nint)y * this.Stride), this.RowBytes);
	}

	/// <summary>Writes the data back (when the mode includes WriteOnly and the lock is a copy) and releases the lock.</summary>
	public void Unlock()
	{
		if (!this.active)
		{
			throw new InvalidOperationException("The bitmap region is not locked.");
		}

		try
		{
			if (!this.IsDirect && (this.Mode & LockModeKind.WriteOnly) != 0)
			{
				PaletteMapper? mapper = PixelLayoutInfo.IsIndexed(this.buffer.Layout) && this.buffer.Layout != this.Layout
					? new PaletteMapper(this.buffer.PaletteSpan)
					: null;
				ReadOnlySpan<uint> sourcePalette = this.lockPalette ?? this.buffer.Palette;
				for (int y = 0; y < this.Height; y++)
				{
					PixelConverter.ConvertRow(this.Layout, this.Row(y), 0, sourcePalette, this.buffer.Layout, this.buffer.Row(this.Rect.Y + y), this.Rect.X, mapper, this.Width);
				}
			}
		}
		finally
		{
			this.Release();
		}
	}

	/// <summary>Releases the lock without writing a converted copy back.</summary>
	public void Abandon()
	{
		if (this.active)
		{
			this.Release();
		}
	}

	/// <summary>Unlocks (writing back as <see cref="Unlock"/> does) if the lock is still held.</summary>
	public void Dispose()
	{
		if (this.active)
		{
			this.Unlock();
		}
	}

	private static bool IsValidLayout(PixelLayout layout) => layout switch
	{
		PixelLayout.Format1bppIndexed or PixelLayout.Format4bppIndexed or PixelLayout.Format8bppIndexed or
		PixelLayout.Format16bppGrayScale or PixelLayout.Format16bppRgb555 or PixelLayout.Format16bppRgb565 or
		PixelLayout.Format16bppArgb1555 or PixelLayout.Format24bppRgb or PixelLayout.Format32bppRgb or
		PixelLayout.Format32bppArgb or PixelLayout.Format32bppPArgb or PixelLayout.Format48bppRgb or
		PixelLayout.Format64bppArgb or PixelLayout.Format64bppPArgb => true,
		_ => false,
	};

	private void Release()
	{
		this.active = false;
		if (this.handle.IsAllocated)
		{
			this.handle.Free();
		}

		if (this.bufferPinned)
		{
			this.bufferHandle.Dispose();
			this.bufferPinned = false;
		}

		if (this.copy != null)
		{
			ArrayBuffers<byte>.Return(this.copy);
			this.copy = null;
		}

		this.Scan0 = IntPtr.Zero;
		if (this.buffer.ActiveLock == this)
		{
			this.buffer.ActiveLock = null;
		}
	}
}
