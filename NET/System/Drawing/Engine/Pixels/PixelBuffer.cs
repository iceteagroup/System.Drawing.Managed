// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.Drawing.Engine.Memory;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Pixels;

/// <summary>
/// A pixel buffer: the single source of truth for a bitmap's pixels (Graphics draws into it, LockBits exposes it).
/// Rows are top-down, <see cref="Stride"/> bytes apart, in the byte order GDI+ uses for <see cref="Layout"/>
/// (32bpp ARGB is B, G, R, A in memory).
/// </summary>
/// <remarks>
/// <para>
/// Shared contract of the rewrite streams (see Engine/README.md). Stream P (pixels) owns this file: other streams may
/// rely on the members below and ask the coordinator for additions instead of editing it. Operations on buffers
/// (conversion, LockBits, RotateFlip, Clone, ...) live in <see cref="PixelConverter"/>, <see cref="PixelLock"/> and
/// <see cref="PixelOperations"/>.
/// </para>
/// <para>
/// A buffer either owns a managed array (<see cref="Data"/>, the usual case) or wraps memory owned by the caller
/// (<see cref="PixelBuffer(int, int, PixelLayout, IntPtr, int)"/>, the GDI+ <c>Bitmap(width, height, stride, format,
/// scan0)</c> constructor). Code that must work on both reads the pixels through <see cref="Row(int)"/>,
/// <see cref="Span"/> or <see cref="Memory"/>; <see cref="Data"/> exists only for owned buffers.
/// </para>
/// </remarks>
internal sealed unsafe class PixelBuffer
{
	/// <summary>The largest width or height accepted, as in GDI+ practice.</summary>
	public const int MaxDimension = 1 << 16;

	/// <summary>The size from which the memory of a layer can wait (<see cref="DeferMemory"/>).</summary>
	private const int DeferredPixels = 1 << 16;

	private readonly UnmanagedMemory? external;

	// The bytes of an owned buffer (Stride × Height). The array may be longer: a pooled array of the next size class
	// (ArrayBuffers.RentAtLeast); everything past this length is zero and never part of the image.
	private readonly int byteLength;

	// The bytes of the pixels of a row, without the stride padding.
	private readonly int rowLength;
	private byte[]? data;

	// The memory of the caller; null while the pixels are elsewhere, as data then is.
	private byte* pointer;

	// Set while neither data nor pointer is: where the pixels are, if not blank, and the array they return to.
	private RemotePixels? remote;
	private byte[]? home;
	private bool blank;

	/// <summary>
	/// Initializes a new instance of the <see cref="PixelBuffer"/> class, cleared (all bytes zero). Indexed layouts get the palette GDI+ gives new bitmaps
	/// (<see cref="Palettes.CreateDefault(PixelLayout, out PaletteFlagsKind)"/>).
	/// </summary>
	public PixelBuffer(int width, int height, PixelLayout layout)
	{
		CheckArguments(width, height, layout);
		this.Width = width;
		this.Height = height;
		this.Layout = layout;
		this.Stride = PixelLayoutInfo.Stride(layout, width);
		this.rowLength = ((width * PixelLayoutInfo.BitsPerPixel(layout)) + 7) / 8;
		this.byteLength = checked((int)((long)this.Stride * height));
		if (DeferMemory && (long)width * height >= DeferredPixels && layout == PixelLayout.Format32bppPArgb)
		{
			this.blank = true;
		}
		else
		{
			this.data = RentCleared(this.byteLength);
		}

		this.InitializePalette();
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PixelBuffer"/> class over memory owned by the caller, which must
	/// stay valid (and must not move) for the lifetime of the buffer. Nothing is copied or cleared: the buffer reads
	/// and writes <paramref name="scan0"/> directly, as GDI+ does for <c>Bitmap(width, height, stride, format, scan0)</c>.
	/// </summary>
	/// <param name="width">The width in pixels.</param>
	/// <param name="height">The height in pixels.</param>
	/// <param name="layout">The layout of the memory.</param>
	/// <param name="scan0">The address of the first byte of the top row.</param>
	/// <param name="stride">The distance between rows in bytes; positive and at least the bytes of one row.</param>
	/// <exception cref="ArgumentException">The address is zero or the stride is too small or not positive.</exception>
	public PixelBuffer(int width, int height, PixelLayout layout, IntPtr scan0, int stride)
	{
		CheckArguments(width, height, layout);
		long rowBytes = (((long)width * PixelLayoutInfo.BitsPerPixel(layout)) + 7) / 8;
		if (scan0 == IntPtr.Zero)
		{
			throw new ArgumentException("The address is zero.", nameof(scan0));
		}

		// GDI+ also accepts a negative stride (bottom-up memory); only top-down memory is supported here.
		if (stride <= 0 || stride < rowBytes)
		{
			throw new ArgumentException("The stride is not valid.", nameof(stride));
		}

		this.Width = width;
		this.Height = height;
		this.Layout = layout;
		this.Stride = stride;
		this.rowLength = (int)rowBytes;
		this.external = new UnmanagedMemory((byte*)scan0, checked((int)((stride * (long)(height - 1)) + rowBytes)));
		this.pointer = (byte*)scan0;
		this.InitializePalette();
	}

	/// <summary>Gets the width in pixels.</summary>
	public int Width { get; }

	/// <summary>Gets the height in pixels.</summary>
	public int Height { get; }

	/// <summary>Gets the pixel layout.</summary>
	public PixelLayout Layout { get; }

	/// <summary>Gets the number of bytes between the starts of two rows.</summary>
	public int Stride { get; }

	/// <summary>
	/// Gets the array that holds the pixel bytes of a buffer that owns its memory: the first <see cref="Stride"/> ×
	/// <see cref="Height"/> bytes. The array can be longer (a pooled array of a larger size class; the rest is zero):
	/// index it by row and stride, or use <see cref="Span"/>, never its length.
	/// </summary>
	/// <exception cref="InvalidOperationException">The buffer wraps caller memory (<see cref="IsExternal"/>).</exception>
	public byte[] Data => this.data ?? this.Home() ?? throw new InvalidOperationException("The pixel buffer wraps external memory.");

	/// <summary>
	/// Gets or sets a value indicating whether large new layers get their memory when something first reads or writes it
	/// (an accelerator that may take their pixels is active).
	/// </summary>
	public static bool DeferMemory { get; set; }

	/// <summary>Gets where the pixels are while they are not in the memory of the buffer, or <see langword="null"/>.</summary>
	public RemotePixels? Remote => Volatile.Read(ref this.remote);

	/// <summary>
	/// Gets or sets a value indicating whether <see cref="Remote"/> failed and the memory has older pixels than were drawn.
	/// </summary>
	public bool PixelsLost { get; set; }

	/// <summary>Gets or sets a value indicating whether a window shows the pixels (<see cref="Imaging.WindowPresenter"/>).</summary>
	public bool IsPresented { get; set; }

	/// <summary>
	/// Gets or sets how often something read the result of a single operation that <see cref="Remote"/> kept, since a window
	/// last showed it: then keeping it only delays the copy.
	/// </summary>
	public int KeptReads { get; set; }

	/// <summary>
	/// Gets or sets how many of the pixels images on the GPU had, since something last read or changed them
	/// (<see cref="PixelAccelerator.KeepSource"/>).
	/// </summary>
	public long DrawnTexels { get; set; }

	/// <summary>Gets a value indicating whether nothing has touched the pixels: they are all zero, and have no memory yet.</summary>
	public bool IsBlank => this.blank;

	/// <summary>Gets the memory of the buffer while the pixels are elsewhere: what it held when they moved out.</summary>
	public Span<byte> HomeSpan
		=> this.external != null ? new Span<byte>(this.external.Pointer, this.external.Length) : (this.home ??= RentCleared(this.byteLength)).AsSpan(0, this.byteLength);

	/// <summary>Gets a value indicating whether the buffer wraps memory owned by the caller.</summary>
	public bool IsExternal => this.external != null;

	/// <summary>
	/// Gets every byte of the buffer: <see cref="Stride"/> × (<see cref="Height"/> - 1) plus the bytes of the last row.
	/// </summary>
	public Span<byte> Span
	{
		get
		{
			if (this.data is { } d)
			{
				return d.AsSpan(0, this.byteLength);
			}

			return this.pointer != null ? new Span<byte>(this.pointer, this.external!.Length) : this.FetchedSpan();
		}
	}

	/// <summary>Gets every byte of the buffer as memory (owned array or the wrapped caller memory).</summary>
	public Memory<byte> Memory => (this.data ?? this.Home()) is { } d ? d.AsMemory(0, this.byteLength) : this.external?.Memory ?? default;

	/// <summary>Gets or sets the palette (ARGB, 0xAARRGGBB) for indexed layouts, otherwise <c>null</c>.</summary>
	public uint[]? Palette { get; set; }

	/// <summary>Gets or sets the GDI+ <c>ColorPalette.Flags</c> of <see cref="Palette"/>.</summary>
	public PaletteFlagsKind PaletteFlags { get; set; }

	/// <summary>Gets a value indicating whether a <see cref="PixelLock"/> currently holds this buffer (GDI+ allows one lock at a time).</summary>
	public bool IsLocked => this.ActiveLock != null;

	/// <summary>Gets or sets the active lock; managed by <see cref="PixelLock"/>.</summary>
	internal PixelLock? ActiveLock { get; set; }

	/// <summary>Gets the palette as a span (empty for non-indexed layouts).</summary>
	public ReadOnlySpan<uint> PaletteSpan => this.Palette;

	/// <summary>Gets or sets the horizontal resolution in dots per inch.</summary>
	public float DpiX { get; set; } = 96f;

	/// <summary>Gets or sets the vertical resolution in dots per inch.</summary>
	public float DpiY { get; set; } = 96f;

	/// <summary>Gets the bytes of row <paramref name="y"/> (exactly the pixels, without the stride padding).</summary>
	public Span<byte> Row(int y)
	{
		if ((uint)y >= (uint)this.Height)
		{
			ThrowRow();
		}

		if (this.data is { } d)
		{
			return d.AsSpan(y * this.Stride, this.rowLength);
		}

		byte* start = this.pointer;
		return start != null ? new Span<byte>(start + ((nint)y * this.Stride), this.rowLength) : this.FetchedRow(y);

		static void ThrowRow() => throw new ArgumentOutOfRangeException(nameof(y));
	}

	/// <summary>
	/// Moves the pixels out: from now on the first access to them calls <see cref="RemotePixels.Fetch"/>. The buffer must
	/// not be locked, and no span of its pixels may be in use.
	/// </summary>
	/// <param name="place">Where they are.</param>
	public void MoveOut(RemotePixels place)
	{
		this.home = this.data;
		Volatile.Write(ref this.remote, place);
		this.blank = false;
		this.data = null;
		this.pointer = null;
	}

	/// <summary>Moves the pixels back in: they are in <see cref="HomeSpan"/>.</summary>
	public void MoveIn()
	{
		if (this.external != null)
		{
			this.pointer = this.external.Pointer;
		}
		else
		{
			byte[] array = this.home ??= RentCleared(this.byteLength);
			this.home = null;
			Volatile.Write(ref this.data, array);
		}

		Volatile.Write(ref this.remote, null);
	}

	/// <summary>
	/// Pins the buffer and returns the handle; its <see cref="MemoryHandle.Pointer"/> is the address of the first row.
	/// Dispose the handle to unpin (wrapped caller memory is never moved, so its handle pins nothing).
	/// </summary>
	public MemoryHandle Pin() => this.Memory.Pin();

	/// <summary>
	/// Gives the memory of a buffer that is no longer used (a disposed bitmap) back for reuse by later buffers of the
	/// same size, which saves the allocation and the page faults of large images. The buffer must not be used
	/// afterwards. Buffers over caller memory, small buffers and locked buffers are left alone.
	/// </summary>
	/// <remarks>
	/// The memory goes back to <see cref="ArrayPool{T}.Shared"/> (<see cref="ArrayBuffers{T}"/>); a buffer that reuses
	/// it is cleared first, as GDI+ guarantees for new bitmaps. Calling this twice is harmless: the first call detaches
	/// the memory.
	/// </remarks>
	public void Release()
	{
		if (Interlocked.Exchange(ref this.remote, null) is { } elsewhere)
		{
			elsewhere.Drop();
			this.data = this.home;
			this.home = null;
		}

		this.blank = false;
		byte[]? current = this.data;
		if (current == null || current.Length < ArrayBuffers.LargeObjectBytes || this.IsLocked)
		{
			return;
		}

		byte[]? array = Interlocked.Exchange(ref this.data, null);
		if (array != null)
		{
			ArrayBuffers<byte>.ReturnExact(array);
		}
	}

	/// <summary>Returns a deep copy (pixels, palette and resolution) that owns its memory, with the GDI+ stride.</summary>
	public PixelBuffer Clone()
	{
		PixelBuffer copy = new PixelBuffer(this.Width, this.Height, this.Layout)
		{
			Palette = (uint[]?)this.Palette?.Clone(),
			PaletteFlags = this.PaletteFlags,
			DpiX = this.DpiX,
			DpiY = this.DpiY,
		};
		if (this.external == null && copy.Stride == this.Stride)
		{
			this.Span.CopyTo(copy.Span);
		}
		else
		{
			for (int y = 0; y < this.Height; y++)
			{
				this.Row(y).CopyTo(copy.Row(y));
			}
		}

		return copy;
	}

	/// <summary>
	/// Rents cleared pixel memory: from <see cref="ArrayBuffers.LargeObjectBytes"/> a pooled array of at least
	/// <paramref name="length"/> bytes, possibly of a larger size class (photos of different sizes reuse each other's
	/// memory), cleared entirely, so its tail is zero too.
	/// </summary>
	private static byte[] RentCleared(int length) => ArrayBuffers<byte>.RentAtLeast(length, clear: true);

	/// <summary>Brings the pixels home when they are elsewhere, and returns the array of a buffer that owns its memory.</summary>
	[MethodImpl(MethodImplOptions.NoInlining)]
	private byte[]? Home()
	{
		while (Volatile.Read(ref this.remote) is { } place)
		{
			place.Fetch();

			// Another thread that draws the bitmap may move the pixels out again: their memory stays the same.
			if (Volatile.Read(ref this.data) is { } array)
			{
				return array;
			}
		}

		if (this.blank)
		{
			lock (this)
			{
				if (this.blank)
				{
					Volatile.Write(ref this.data, RentCleared(this.byteLength));
					this.blank = false;
				}
			}
		}

		return Volatile.Read(ref this.data);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private Span<byte> FetchedRow(int y) => this.FetchedSpan().Slice(y * this.Stride, this.rowLength);

	[MethodImpl(MethodImplOptions.NoInlining)]
	private Span<byte> FetchedSpan()
		=> this.Home() is { } d ? d.AsSpan(0, this.byteLength) : this.pointer != null ? new Span<byte>(this.pointer, this.external!.Length) : default;

	private static void CheckArguments(int width, int height, PixelLayout layout)
	{
		if (width <= 0 || height <= 0 || width > MaxDimension || height > MaxDimension)
		{
			throw new ArgumentOutOfRangeException(width <= 0 || width > MaxDimension ? nameof(width) : nameof(height));
		}

		if (layout == PixelLayout.Undefined)
		{
			throw new ArgumentOutOfRangeException(nameof(layout));
		}
	}

	private void InitializePalette()
	{
		if (PixelLayoutInfo.IsIndexed(this.Layout))
		{
			this.Palette = Palettes.CreateDefault(this.Layout, out PaletteFlagsKind flags);
			this.PaletteFlags = flags;
		}
	}

	/// <summary>Exposes caller memory as <see cref="Memory{T}"/> without owning it.</summary>
	private sealed class UnmanagedMemory : MemoryManager<byte>
	{
		public UnmanagedMemory(byte* pointer, int length)
		{
			this.Pointer = pointer;
			this.Length = length;
		}

		public byte* Pointer { get; }

		public int Length { get; }

		public override Span<byte> GetSpan() => new Span<byte>(this.Pointer, this.Length);

		public override MemoryHandle Pin(int elementIndex = 0)
		{
			if ((uint)elementIndex > (uint)this.Length)
			{
				throw new ArgumentOutOfRangeException(nameof(elementIndex));
			}

			return new MemoryHandle(this.Pointer + elementIndex);
		}

		public override void Unpin()
		{
		}

		protected override void Dispose(bool disposing)
		{
		}
	}
}
