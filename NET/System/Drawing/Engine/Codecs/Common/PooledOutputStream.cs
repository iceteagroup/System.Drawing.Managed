// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.Drawing.Engine.Memory;

namespace System.Drawing.Engine.Codecs.Common;

/// <summary>
/// A write-only stream that collects encoder output in rented 64 KiB chunks, so producing a byte array allocates
/// only the result (<see cref="ToArray"/>), not the growth copies of a <see cref="MemoryStream"/>.
/// </summary>
internal sealed class PooledOutputStream : Stream
{
	private const int ChunkSize = 1 << 16;
	private readonly List<byte[]> chunks = new();
	private long length;

	/// <inheritdoc/>
	public override bool CanRead => false;

	/// <inheritdoc/>
	public override bool CanSeek => false;

	/// <inheritdoc/>
	public override bool CanWrite => true;

	/// <inheritdoc/>
	public override long Length => this.length;

	/// <inheritdoc/>
	public override long Position
	{
		get => this.length;
		set => throw new NotSupportedException();
	}

	/// <summary>Copies the bytes written so far to a new array.</summary>
	/// <returns>The bytes.</returns>
	public byte[] ToArray()
	{
		byte[] result = new byte[checked((int)this.length)];
		long offset = 0;
		foreach (byte[] chunk in this.chunks)
		{
			int n = (int)Math.Min(ChunkSize, this.length - offset);
			chunk.AsSpan(0, n).CopyTo(result.AsSpan((int)offset));
			offset += n;
		}

		return result;
	}

	/// <inheritdoc/>
	public override void Write(byte[] buffer, int offset, int count) => this.Write(buffer.AsSpan(offset, count));

	/// <summary>Appends bytes to the stream.</summary>
	/// <param name="data">The bytes.</param>
#if NET
	public override void Write(ReadOnlySpan<byte> data)
#else
	public void Write(ReadOnlySpan<byte> data)
#endif
	{
		while (data.Length > 0)
		{
			int used = (int)(this.length % ChunkSize);
			if (used == 0 && this.length == (long)this.chunks.Count * ChunkSize)
			{
				this.chunks.Add(LargeArrayPool<byte>.Rent(ChunkSize));
			}

			int n = Math.Min(data.Length, ChunkSize - used);
			data.Slice(0, n).CopyTo(this.chunks[^1].AsSpan(used));
			this.length += n;
			data = data.Slice(n);
		}
	}

	/// <inheritdoc/>
#if NET
	public override void WriteByte(byte value) => this.Write(new ReadOnlySpan<byte>(in value));
#else
	public override void WriteByte(byte value)
	{
		Span<byte> one = stackalloc byte[1];
		one[0] = value;
		this.Write(one);
	}
#endif

	/// <inheritdoc/>
	public override void Flush()
	{
	}

	/// <inheritdoc/>
	public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override void SetLength(long value) => throw new NotSupportedException();

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			foreach (byte[] chunk in this.chunks)
			{
				LargeArrayPool<byte>.Return(chunk);
			}

			this.chunks.Clear();
			this.length = 0;
		}

		base.Dispose(disposing);
	}
}
