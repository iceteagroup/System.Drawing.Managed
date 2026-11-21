// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>
/// Canonical prefix (Huffman) codes of the WebP lossless format (RFC 9649 section 3.7) as two-level lookup tables that
/// share one entry array.
/// </summary>
/// <remarks>
/// A code is described by its code lengths. Codes are assigned canonically (shorter codes first, then by symbol) and
/// stored least-significant-bit first in the stream, so the tables are indexed by the bit-reversed code. Every table
/// entry is <c>(length &lt;&lt; 16) | value</c>; a root entry whose length exceeds the root size links to a second-level
/// table at <c>value</c> (relative to the code's offset) whose size is <c>length - rootBits</c> bits.
/// </remarks>
internal sealed class Vp8LPrefixCodes
{
	/// <summary>The largest code length.</summary>
	public const int MaxCodeLength = 15;

	/// <summary>The largest number of bits resolved by a root table.</summary>
	public const int MaxRootBits = 8;

	private readonly long maxEntries;
	private int[] entries = new int[1024];
	private int used;

	/// <summary>Initializes a new instance of the <see cref="Vp8LPrefixCodes"/> class.</summary>
	/// <param name="maxEntries">The largest number of table entries all codes may use together.</param>
	public Vp8LPrefixCodes(long maxEntries)
	{
		this.maxEntries = maxEntries;
	}

	/// <summary>Gets the shared entry array (it may be replaced while codes are being added).</summary>
	public int[] Entries => this.entries;

	/// <summary>Forgets every code so the entries can be reused.</summary>
	public void Reset() => this.used = 0;

	/// <summary>
	/// Builds the code described by <paramref name="lengths"/> and returns its handle: the offset of its root table
	/// in the low 24 bits and the root size in bits in the high 8 bits.
	/// </summary>
	/// <param name="lengths">The code length of every symbol (0 = unused).</param>
	/// <returns>The handle.</returns>
	/// <exception cref="InvalidDataException">The lengths do not describe a complete prefix code.</exception>
	public int Add(ReadOnlySpan<byte> lengths)
	{
		Span<int> count = stackalloc int[MaxCodeLength + 1];
		int symbols = 0;
		int single = 0;
		for (int i = 0; i < lengths.Length; i++)
		{
			int length = lengths[i];
			if (length != 0)
			{
				count[length]++;
				symbols++;
				single = i;
			}
		}

		if (symbols == 0)
		{
			throw new InvalidDataException("A prefix code has no symbols.");
		}

		if (symbols == 1)
		{
			// One symbol: a complete tree with a single leaf, read with zero bits.
			int offset1 = this.Reserve(1);
			this.entries[offset1] = single;
			return offset1;
		}

		// Kraft sum: the code must be complete (neither over-subscribed nor with unused codes).
		int left = 1;
		int maxLength = 0;
		for (int length = 1; length <= MaxCodeLength; length++)
		{
			left = (left << 1) - count[length];
			if (left < 0)
			{
				throw new InvalidDataException("A prefix code is over-subscribed.");
			}

			if (count[length] != 0)
			{
				maxLength = length;
			}
		}

		if (left != 0)
		{
			throw new InvalidDataException("A prefix code is incomplete.");
		}

		// First canonical code of each length, then the symbols sorted by (length, symbol).
		Span<int> nextCode = stackalloc int[MaxCodeLength + 2];
		Span<int> start = stackalloc int[MaxCodeLength + 2];
		int code = 0;
		for (int length = 1; length <= MaxCodeLength; length++)
		{
			code = (code + count[length - 1]) << 1;
			nextCode[length] = code;
			start[length + 1] = start[length] + count[length];
		}

		count[0] = 0;
		int[] sorted = new int[symbols];
		Span<int> fill = stackalloc int[MaxCodeLength + 2];
		start.CopyTo(fill);
		for (int i = 0; i < lengths.Length; i++)
		{
			int length = lengths[i];
			if (length != 0)
			{
				sorted[fill[length]++] = i;
			}
		}

		int rootBits = Math.Min(maxLength, MaxRootBits);
		int rootSize = 1 << rootBits;

		// Size the second-level tables first so that one reservation covers the whole code.
		int total = rootSize;
		int[] codes = new int[symbols];
		for (int k = 0; k < symbols; k++)
		{
			int length = lengths[sorted[k]];
			codes[k] = nextCode[length]++;
		}

		int prefix = -1;
		for (int k = 0; k < symbols; k++)
		{
			int length = lengths[sorted[k]];
			if (length <= rootBits)
			{
				continue;
			}

			int p = codes[k] >> (length - rootBits);
			if (p != prefix)
			{
				prefix = p;
				total += 1 << (LastLengthWithPrefix(lengths, sorted, codes, k, p, rootBits) - rootBits);
			}
		}

		int offset = this.Reserve(total);
		int[] table = this.entries;
		int nextSub = rootSize;
		prefix = -1;
		int subBase = 0;
		int subBits = 0;
		for (int k = 0; k < symbols; k++)
		{
			int symbol = sorted[k];
			int length = lengths[symbol];
			int c = codes[k];
			if (length <= rootBits)
			{
				int reversed = Reverse(c, length);
				for (int i = reversed; i < rootSize; i += 1 << length)
				{
					table[offset + i] = (length << 16) | symbol;
				}

				continue;
			}

			int p = c >> (length - rootBits);
			if (p != prefix)
			{
				prefix = p;
				subBits = LastLengthWithPrefix(lengths, sorted, codes, k, p, rootBits) - rootBits;
				subBase = nextSub;
				nextSub += 1 << subBits;
				table[offset + Reverse(p, rootBits)] = ((rootBits + subBits) << 16) | subBase;
			}

			int suffixBits = length - rootBits;
			int suffix = Reverse(c & ((1 << suffixBits) - 1), suffixBits);
			for (int i = suffix; i < 1 << subBits; i += 1 << suffixBits)
			{
				table[offset + subBase + i] = (suffixBits << 16) | symbol;
			}
		}

		return offset | (rootBits << 24);
	}

	/// <summary>Reads one symbol with the code <paramref name="handle"/>.</summary>
	/// <param name="reader">The bit reader.</param>
	/// <param name="handle">The handle returned by <see cref="Add"/>.</param>
	/// <returns>The symbol.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public int Read(Vp8LBitReader reader, int handle)
	{
		uint bits = reader.Peek();
		int rootBits = handle >> 24;
		int offset = handle & 0xFFFFFF;
		int entry = this.entries[offset + (int)(bits & ((1u << rootBits) - 1))];
		int length = entry >> 16;
		if (length > rootBits)
		{
			int sub = (int)(bits >> rootBits) & ((1 << (length - rootBits)) - 1);
			entry = this.entries[offset + (entry & 0xFFFF) + sub];
			length = rootBits + (entry >> 16);
		}

		reader.Skip(length);
		return entry & 0xFFFF;
	}

	/// <summary>Reads one symbol from a bit buffer held in locals (the caller refills; at most 15 bits are consumed).</summary>
	/// <param name="entries">The entry array (<see cref="Entries"/>).</param>
	/// <param name="handle">The code handle.</param>
	/// <param name="buffer">The bit buffer.</param>
	/// <param name="count">The number of buffered bits; may become negative when the data is exhausted.</param>
	/// <returns>The symbol.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static int ReadSymbol(int[] entries, int handle, ref ulong buffer, ref int count)
	{
		int rootBits = handle >> 24;
		int offset = handle & 0xFFFFFF;
		int entry = entries[offset + (int)((uint)buffer & ((1u << rootBits) - 1))];
		int length = entry >> 16;
		if (length > rootBits)
		{
			int sub = (int)((uint)buffer >> rootBits) & ((1 << (length - rootBits)) - 1);
			entry = entries[offset + (entry & 0xFFFF) + sub];
			length = rootBits + (entry >> 16);
		}

		buffer >>= length;
		count -= length;
		return entry & 0xFFFF;
	}

	private static int LastLengthWithPrefix(ReadOnlySpan<byte> lengths, int[] sorted, int[] codes, int k, int prefix, int rootBits)
	{
		int last = lengths[sorted[k]];
		for (int j = k + 1; j < sorted.Length; j++)
		{
			int length = lengths[sorted[j]];
			if (codes[j] >> (length - rootBits) != prefix)
			{
				break;
			}

			last = length;
		}

		return last;
	}

	private static int Reverse(int code, int length)
	{
		int r = 0;
		for (int i = 0; i < length; i++)
		{
			r = (r << 1) | (code & 1);
			code >>= 1;
		}

		return r;
	}

	private int Reserve(int size)
	{
		if (this.used + (long)size > this.maxEntries || this.used + (long)size > 0xFFFFFF)
		{
			throw new InvalidDataException("The prefix codes exceed the decoder limits.");
		}

		if (this.used + size > this.entries.Length)
		{
			int newSize = (int)Math.Min(Math.Max((long)this.entries.Length * 2, this.used + (long)size), 0xFFFFFF + 1L);
			Array.Resize(ref this.entries, newSize);
		}

		int offset = this.used;
		this.used += size;
		return offset;
	}
}
