// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Common;

/// <summary>
/// A read-only, forward-only stream over a sequence of memory segments, read as if they were concatenated (e.g. the
/// data of consecutive PNG IDAT chunks, or the strips of a TIFF image) without copying them.
/// </summary>
internal sealed class SegmentStream : Stream
{
	private readonly IReadOnlyList<ReadOnlyMemory<byte>> segments;
	private int segment;
	private int offset;
	private long position;

	/// <summary>Initializes a new instance of the <see cref="SegmentStream"/> class.</summary>
	/// <param name="segments">The segments, in order.</param>
	public SegmentStream(IReadOnlyList<ReadOnlyMemory<byte>> segments)
	{
		this.segments = segments;
	}

	/// <inheritdoc/>
	public override bool CanRead => true;

	/// <inheritdoc/>
	public override bool CanSeek => false;

	/// <inheritdoc/>
	public override bool CanWrite => false;

	/// <inheritdoc/>
	public override long Length => throw new NotSupportedException();

	/// <inheritdoc/>
	public override long Position
	{
		get => this.position;
		set => throw new NotSupportedException();
	}

	/// <inheritdoc/>
	public override int Read(byte[] buffer, int offset, int count) => this.Read(buffer.AsSpan(offset, count));

	/// <summary>Reads bytes into <paramref name="buffer"/>.</summary>
	/// <param name="buffer">The destination.</param>
	/// <returns>The number of bytes read, 0 at the end of the data.</returns>
#if NET
	public override int Read(Span<byte> buffer)
#else
	public int Read(Span<byte> buffer)
#endif
	{
		int total = 0;
		while (buffer.Length > 0 && this.segment < this.segments.Count)
		{
			ReadOnlySpan<byte> current = this.segments[this.segment].Span.Slice(this.offset);
			if (current.IsEmpty)
			{
				this.segment++;
				this.offset = 0;
				continue;
			}

			int n = Math.Min(current.Length, buffer.Length);
			current.Slice(0, n).CopyTo(buffer);
			buffer = buffer.Slice(n);
			this.offset += n;
			total += n;
		}

		this.position += total;
		return total;
	}

	/// <inheritdoc/>
	public override int ReadByte()
	{
		Span<byte> one = stackalloc byte[1];
		return this.Read(one) == 1 ? one[0] : -1;
	}

	/// <inheritdoc/>
	public override void Flush()
	{
	}

	/// <inheritdoc/>
	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override void SetLength(long value) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
