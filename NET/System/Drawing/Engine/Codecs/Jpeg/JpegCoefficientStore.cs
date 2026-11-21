// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Memory;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>
/// The quantized coefficients of one component of a progressive frame, kept until the last scan: 64 per block in
/// zig-zag order (the order of the spectral bands, so that a band is contiguous), or only the DC coefficient when the
/// component is decoded at 1/8 scale.
/// </summary>
/// <remarks>
/// The store is made of pinned chunks of <see cref="ChunkElements"/> coefficients (2 MB) from
/// <see cref="LargeArrayPool{T}"/>, each holding whole block rows. Every image uses chunks of the same size, so the
/// chunks of one decode are reused by the next one whatever its dimensions, instead of one exact-size array per image
/// that no other image can reuse. The chunks are cleared when rented (coefficients start at zero) and given back by
/// <see cref="Dispose"/>.
/// </remarks>
internal sealed unsafe class JpegCoefficientStore : IDisposable
{
	/// <summary>The number of coefficients in one chunk (2 MB): a power of two, so chunks of every image share a size.</summary>
	public const int ChunkElements = 1 << 20;

	private readonly short[][] chunks;
	private readonly short*[] rows;
	private readonly int rowElements;
	private bool disposed;

	/// <summary>Initializes a new instance of the <see cref="JpegCoefficientStore"/> class, all coefficients zero.</summary>
	/// <param name="blocksPerLine">The blocks per block row.</param>
	/// <param name="blockRows">The number of block rows.</param>
	/// <param name="dcOnly">Whether only the DC coefficient of each block is kept.</param>
	/// <param name="pins">The pins of the decode, which keep the chunks at their address until the decode ends.</param>
	public JpegCoefficientStore(int blocksPerLine, int blockRows, bool dcOnly, ArrayPins pins)
	{
		this.BlockElements = dcOnly ? 1 : 64;
		this.rowElements = checked(blocksPerLine * this.BlockElements);
		int chunkLength = Math.Max(ChunkElements, this.rowElements);
		int rowsPerChunk = chunkLength / this.rowElements;
		int count = (blockRows + rowsPerChunk - 1) / rowsPerChunk;
		this.chunks = new short[count][];
		this.rows = new short*[blockRows];
		try
		{
			for (int i = 0; i < count; i++)
			{
				// A store smaller than one chunk gets an array of its size; larger ones use whole chunks only.
				int length = count == 1 ? blockRows * this.rowElements : chunkLength;
				short[] chunk = LargeArrayPool<short>.RentPinned(length, clear: true, pins);
				this.chunks[i] = chunk;
				short* first = (short*)Unsafe.AsPointer(ref ArrayCompat.GetDataReference(chunk));
				for (int r = 0; r < rowsPerChunk && (i * rowsPerChunk) + r < blockRows; r++)
				{
					this.rows[(i * rowsPerChunk) + r] = first + ((long)r * this.rowElements);
				}
			}
		}
		catch
		{
			this.Dispose();
			throw;
		}
	}

	/// <summary>Gets the number of coefficients kept per block: 64, or 1 when only DC coefficients are kept.</summary>
	public int BlockElements { get; }

	/// <summary>Returns the coefficients of the block at block row <paramref name="by"/>, column <paramref name="bx"/>.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public short* Block(int by, int bx) => this.rows[by] + (bx * this.BlockElements);

	/// <summary>Gives the chunks back to the pool.</summary>
	public void Dispose()
	{
		if (this.disposed)
		{
			return;
		}

		this.disposed = true;
		Array.Clear(this.rows, 0, this.rows.Length);
		for (int i = 0; i < this.chunks.Length; i++)
		{
			if (this.chunks[i] is short[] chunk)
			{
				this.chunks[i] = null!;
				LargeArrayPool<short>.ReturnPinned(chunk);
			}
		}
	}
}
