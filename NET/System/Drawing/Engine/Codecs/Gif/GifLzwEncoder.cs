// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Gif;

/// <summary>The variable-length-code LZW compressor of GIF89a (spec section 22 and appendix F).</summary>
/// <remarks>
/// The stream starts with a Clear code. After each new table entry the width grows when the next free code no longer
/// fits (next &gt; 2^width), which is exactly when the decoder, one entry behind, grows it; before End of Information the
/// same check runs once more for the entry the decoder adds on reading the last code. When the table is full (4096
/// entries) a Clear code is written at 12 bits and the table restarts. The dictionary is an open-addressing hash table
/// keyed by (prefix code, index) with generation stamps, so a restart costs nothing.
/// The instance is reusable and not thread-safe.
/// </remarks>
internal sealed class GifLzwEncoder
{
	private const int HashBits = 13;
	private const int HashSize = 1 << HashBits;

	private readonly int[] keys = new int[HashSize];
	private readonly ushort[] codes = new ushort[HashSize];
	private readonly int[] stamps = new int[HashSize];
	private readonly byte[] block = new byte[256];
	private int generation;

	private GifByteWriter output = null!;
	private ulong bitBuffer;
	private int bitCount;
	private int blockLength;

	/// <summary>
	/// Compresses colour indices and writes the LZW minimum code size byte, the data sub-blocks and the block terminator.
	/// </summary>
	/// <param name="indices">The indices; each must be below 2^<paramref name="minCodeSize"/>.</param>
	/// <param name="minCodeSize">The minimum code size (2 to 8 for spec-conforming files; 1 is accepted).</param>
	/// <param name="writer">The destination.</param>
	public void Encode(ReadOnlySpan<byte> indices, int minCodeSize, GifByteWriter writer)
	{
		if (minCodeSize < 1 || minCodeSize > 8)
		{
			throw new ArgumentOutOfRangeException(nameof(minCodeSize));
		}

		this.output = writer;
		this.bitBuffer = 0;
		this.bitCount = 0;
		this.blockLength = 0;
		writer.WriteByte((byte)minCodeSize);

		int clear = 1 << minCodeSize;
		int endOfInformation = clear + 1;
		int codeSize = minCodeSize + 1;
		int next = endOfInformation + 1;
		this.NewGeneration();
		this.WriteCode(clear, codeSize);

		if (indices.Length > 0)
		{
			int limit = clear - 1;
			int prefix = indices[0];
			if (prefix > limit)
			{
				throw new ArgumentException("An index does not fit the code size.", nameof(indices));
			}

			int[] keys = this.keys;
			ushort[] codes = this.codes;
			int[] stamps = this.stamps;
			for (int i = 1; i < indices.Length; i++)
			{
				int value = indices[i];
				if (value > limit)
				{
					throw new ArgumentException("An index does not fit the code size.", nameof(indices));
				}

				int key = (prefix << 8) | value;
				int slot = (int)(((uint)key * 2654435761u) >> (32 - HashBits));
				int generation = this.generation;
				bool found = false;
				while (stamps[slot] == generation)
				{
					if (keys[slot] == key)
					{
						prefix = codes[slot];
						found = true;
						break;
					}

					slot = (slot + 1) & (HashSize - 1);
				}

				if (found)
				{
					continue;
				}

				this.WriteCode(prefix, codeSize);
				stamps[slot] = generation;
				keys[slot] = key;
				codes[slot] = (ushort)next;
				next++;
				if (next == GifConstants.MaxCodes)
				{
					// Table full: restart it.
					this.WriteCode(clear, codeSize);
					codeSize = minCodeSize + 1;
					next = endOfInformation + 1;
					this.NewGeneration();
				}
				else if (next > (1 << codeSize))
				{
					codeSize++;
				}

				prefix = value;
			}

			this.WriteCode(prefix, codeSize);

			// The decoder adds an entry on reading that last code (unless it was the first after a Clear, where its
			// check sees the same 'next') and may widen before End of Information.
			if (next >= (1 << codeSize) && codeSize < GifConstants.MaxCodeBits)
			{
				codeSize++;
			}
		}

		this.WriteCode(endOfInformation, codeSize);
		if (this.bitCount > 0)
		{
			this.PutByte((byte)this.bitBuffer);
			this.bitBuffer = 0;
			this.bitCount = 0;
		}

		this.FlushBlock();
		writer.WriteByte(0);
		this.output = null!;
	}

	private void NewGeneration()
	{
		this.generation++;
		if (this.generation == int.MaxValue)
		{
			Array.Clear(this.stamps, 0, this.stamps.Length);
			this.generation = 1;
		}
	}

	private void WriteCode(int code, int size)
	{
		this.bitBuffer |= (ulong)code << this.bitCount;
		this.bitCount += size;
		while (this.bitCount >= 8)
		{
			this.PutByte((byte)this.bitBuffer);
			this.bitBuffer >>= 8;
			this.bitCount -= 8;
		}
	}

	private void PutByte(byte value)
	{
		this.block[this.blockLength++] = value;
		if (this.blockLength == 255)
		{
			this.FlushBlock();
		}
	}

	private void FlushBlock()
	{
		if (this.blockLength > 0)
		{
			this.output.WriteByte((byte)this.blockLength);
			this.output.Write(this.block.AsSpan(0, this.blockLength));
			this.blockLength = 0;
		}
	}
}
