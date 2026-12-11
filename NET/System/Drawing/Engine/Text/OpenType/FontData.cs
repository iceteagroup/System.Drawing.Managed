// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.IO.MemoryMappedFiles;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The bytes of a font file: an array (fonts from memory, decompressed WOFF/WOFF2, files that cannot be mapped) or a
/// read-only memory mapping of the file (installed fonts).
/// </summary>
/// <remarks>
/// <para>
/// A mapped file costs no private memory: its pages are clean, shared by every process that maps the same file, read
/// from disk only where the font is used and dropped by the OS under memory pressure. Reading the file into an array
/// made each process pay for every font it touched, whole: a 19 MB CJK collection for one Han character, again in each
/// process of a server with one process per user.
/// </para>
/// <para>
/// A mapping is never released: font files are kept loaded for the life of the process anyway
/// (<see cref="FontFileHandle"/>), and spans of the mapping may be alive anywhere in the text engine. A mapping keeps
/// the file open (on Windows it cannot be deleted or replaced while mapped), which is why only installed fonts are
/// mapped, not the files an application registers or loads into a private collection.
/// </para>
/// </remarks>
internal abstract class FontData
{
	/// <summary>Gets the length in bytes.</summary>
	public abstract int Length { get; }

	/// <summary>Gets the bytes.</summary>
	public abstract ReadOnlySpan<byte> Span { get; }

	/// <summary>Gets the bytes as memory (for parsers that keep them).</summary>
	public abstract ReadOnlyMemory<byte> Memory { get; }

	/// <summary>Gets the bytes for the parsers of tables that keep them (not copied, see <see cref="FontBytes"/>).</summary>
	public abstract FontBytes Bytes { get; }

	/// <summary>Gets a value indicating whether the bytes are a memory mapping of the file.</summary>
	public virtual bool IsMapped => false;

	/// <summary>Wraps an array (not copied).</summary>
	/// <param name="data">The bytes.</param>
	/// <returns>The font data.</returns>
	public static FontData FromArray(byte[] data) => new ArrayData(data);

	/// <summary>
	/// Wraps memory that stays valid and unchanged for the life of the process (not copied): a font embedded in this
	/// assembly, whose resource is part of the loaded image.
	/// </summary>
	/// <param name="pointer">The first byte.</param>
	/// <param name="length">The number of bytes.</param>
	/// <returns>The font data.</returns>
	public static unsafe FontData FromPointer(byte* pointer, int length) => new PointerData(pointer, length);

	/// <summary>
	/// Maps a font file read-only, or returns null when it cannot be mapped (an empty file, a file system without
	/// mappings, a file larger than an array can be): the caller reads it into an array instead.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <param name="length">Its length.</param>
	/// <returns>The mapped data, or null.</returns>
	public static FontData? TryMap(string path, long length)
	{
		if (length <= 0 || length > int.MaxValue)
		{
			return null;
		}

		try
		{
			return new MappedData(path, (int)length);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
		{
			return null;
		}
	}

	/// <summary>Returns a slice of the bytes.</summary>
	/// <param name="offset">The offset.</param>
	/// <param name="length">The length.</param>
	/// <returns>The bytes.</returns>
	public ReadOnlySpan<byte> Slice(int offset, int length) => this.Span.Slice(offset, length);

	private sealed class ArrayData(byte[] data) : FontData
	{
		public override int Length => data.Length;

		public override ReadOnlySpan<byte> Span => data;

		public override ReadOnlyMemory<byte> Memory => data;

		public override FontBytes Bytes => new(data);
	}

	/// <summary>Bytes behind a pointer that is never released (see <see cref="FromPointer"/>).</summary>
	private sealed unsafe class PointerData : FontData
	{
		private readonly byte* pointer;
		private readonly int length;
		private readonly PointerMemory memory;

		public PointerData(byte* pointer, int length)
		{
			Arguments.ThrowIfNegative(length);
			this.pointer = pointer;
			this.length = length;
			this.memory = new PointerMemory(pointer, length);
		}

		public override int Length => this.length;

		public override ReadOnlySpan<byte> Span => new(this.pointer, this.length);

		public override ReadOnlyMemory<byte> Memory => this.memory.Memory;

		public override FontBytes Bytes => new(this.pointer, this.length);
	}

	private sealed unsafe class MappedData : FontData
	{
		// The mappings and their views, kept alive (never unmapped) for the life of the process.
		private static readonly List<IDisposable> Mappings = new();

		private readonly byte* pointer;
		private readonly int length;
		private readonly PointerMemory memory;

		public MappedData(string path, int length)
		{
			MemoryMappedFile file = MemoryMappedFile.CreateFromFile(path, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
			MemoryMappedViewAccessor view;
			try
			{
				view = file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
			}
			catch
			{
				file.Dispose();
				throw;
			}

			byte* p = null;
			view.SafeMemoryMappedViewHandle.AcquirePointer(ref p);
			if ((long)view.SafeMemoryMappedViewHandle.ByteLength - view.PointerOffset < length)
			{
				view.SafeMemoryMappedViewHandle.ReleasePointer();
				view.Dispose();
				file.Dispose();
				throw new IOException("The font file changed while it was mapped.");
			}

			lock (Mappings)
			{
				Mappings.Add(file);
				Mappings.Add(view);
			}

			this.pointer = p + view.PointerOffset;
			this.length = length;
			this.memory = new PointerMemory(this.pointer, length);
		}

		public override int Length => this.length;

		public override ReadOnlySpan<byte> Span => new(this.pointer, this.length);

		public override ReadOnlyMemory<byte> Memory => this.memory.Memory;

		public override FontBytes Bytes => new(this.pointer, this.length);

		public override bool IsMapped => true;
	}

	/// <summary>Memory over the bytes of a mapping (never freed: the mapping is never released).</summary>
	private sealed unsafe class PointerMemory : MemoryManager<byte>
	{
		private readonly byte* pointer;
		private readonly int length;

		public PointerMemory(byte* pointer, int length)
		{
			this.pointer = pointer;
			this.length = length;
		}

		public override Span<byte> GetSpan() => new(this.pointer, this.length);

		public override MemoryHandle Pin(int elementIndex = 0) => new(this.pointer + elementIndex);

		public override void Unpin()
		{
		}

		protected override void Dispose(bool disposing)
		{
		}
	}
}
