// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.Tiff;

/// <summary>The CCITT bilevel coding variants TIFF uses.</summary>
internal enum TiffFaxMode
{
	/// <summary>Compression 2: modified Huffman lines without EOLs, each line starting on a byte boundary.</summary>
	ModifiedHuffman,

	/// <summary>Compression 3: T.4 (Group 3) lines with EOLs, 1D or (with T4Options bit 0) 1D/2D.</summary>
	Group3,

	/// <summary>Compression 4: T.6 (Group 4) 2D lines without EOLs.</summary>
	Group4,
}

/// <summary>
/// CCITT T.4 (Group 3, one- and two-dimensional coding, sections 4.1 and 4.2) and T.6 (Group 4, section 2) bilevel
/// decoding and encoding of one strip or tile. Decoded rows have 1 for black and 0 for white (the WhiteIsZero form).
/// </summary>
/// <remarks>
/// Damaged data never throws: decoding stops at the first invalid code and the remaining rows stay white
/// (GDI+ parity: unverified, GDI+ may reject such a page instead).
/// </remarks>
internal static class TiffFax
{
	/// <summary>Decodes one strip or tile.</summary>
	/// <param name="source">The compressed bytes (already in FillOrder 1).</param>
	/// <param name="destination">The rows, cleared to zero, <paramref name="rowBytes"/> apart.</param>
	/// <param name="width">The width in pixels.</param>
	/// <param name="rows">The number of rows.</param>
	/// <param name="rowBytes">The bytes per row.</param>
	/// <param name="mode">The coding variant.</param>
	/// <param name="twoDimensional">T4Options bit 0 (Group 3 only).</param>
	/// <returns>The number of rows decoded.</returns>
	/// <exception cref="NotSupportedException">The data uses uncompressed mode.</exception>
	public static int Decode(ReadOnlySpan<byte> source, Span<byte> destination, int width, int rows, int rowBytes, TiffFaxMode mode, bool twoDimensional)
	{
		var reader = new BitReader(source);
		int[] reference = new int[width + 4];
		int[] current = new int[width + 4];
		int refCount = 0;
		reference[0] = width;
		reference[1] = width;
		for (int y = 0; y < rows; y++)
		{
			bool use2D = mode == TiffFaxMode.Group4;
			if (mode == TiffFaxMode.Group3)
			{
				// Skip fill bits and the EOL that starts the line (lenient when it is missing).
				int eols = 0;
				while (true)
				{
					if (reader.AtEnd)
					{
						return y;
					}

					int peek = reader.Peek(12);
					if (peek == 1)
					{
						reader.Skip(12);
						eols++;
						continue;
					}

					if (peek == 0)
					{
						reader.Skip(1);
						continue;
					}

					break;
				}

				if (eols >= 2 && y > 0)
				{
					// RTC: end of the data.
					return y;
				}

				if (twoDimensional)
				{
					use2D = reader.Peek(1) == 0;
					reader.Skip(1);
				}
			}

			int count = use2D
				? Decode2D(ref reader, reference, refCount, current, width)
				: Decode1D(ref reader, current, width);
			if (count < 0)
			{
				return y;
			}

			Render(destination.Slice(y * rowBytes, rowBytes), current, count, width);
			(reference, current) = (current, reference);
			refCount = count;
			reference[refCount] = width;
			reference[refCount + 1] = width;
			if (mode == TiffFaxMode.ModifiedHuffman)
			{
				reader.AlignToByte();
			}
		}

		return rows;
	}

	/// <summary>Encodes rows (1 = black) as one strip.</summary>
	/// <param name="source">The rows, <paramref name="rowBytes"/> apart.</param>
	/// <param name="width">The width in pixels.</param>
	/// <param name="rows">The number of rows.</param>
	/// <param name="rowBytes">The bytes per row.</param>
	/// <param name="mode">The coding variant (Group 3 is written one-dimensional with an EOL before every line).</param>
	/// <param name="output">Receives the compressed bytes.</param>
	public static void Encode(ReadOnlySpan<byte> source, int width, int rows, int rowBytes, TiffFaxMode mode, TiffByteSink output)
	{
		var writer = new BitWriter(output);
		int[] reference = new int[width + 4];
		int[] current = new int[width + 4];
		reference[0] = width;
		reference[1] = width;
		for (int y = 0; y < rows; y++)
		{
			int count = Transitions(source.Slice(y * rowBytes, rowBytes), width, current);
			current[count] = width;
			current[count + 1] = width;
			switch (mode)
			{
				case TiffFaxMode.ModifiedHuffman:
					Encode1D(ref writer, current, count, width);
					writer.AlignToByte();
					break;
				case TiffFaxMode.Group3:
					writer.Write(1, 12);
					Encode1D(ref writer, current, count, width);
					break;
				default:
					Encode2D(ref writer, reference, current, width);
					break;
			}

			(reference, current) = (current, reference);
		}

		if (mode == TiffFaxMode.Group4)
		{
			// EOFB.
			writer.Write(1, 12);
			writer.Write(1, 12);
		}

		writer.AlignToByte();
	}

	/// <summary>Finds the changing elements of a row (positions where the colour differs from the pixel before; white before the row).</summary>
	/// <param name="row">The row bits, 1 = black.</param>
	/// <param name="width">The width.</param>
	/// <param name="changes">Receives the positions.</param>
	/// <returns>The number of changes.</returns>
	internal static int Transitions(ReadOnlySpan<byte> row, int width, int[] changes)
	{
		int count = 0;
		int colour = 0;
		int x = 0;
		while (x < width)
		{
			// Skip whole bytes of the current colour.
			byte same = colour == 0 ? (byte)0x00 : (byte)0xFF;
			if ((x & 7) == 0)
			{
				while (x + 8 <= width && row[x >> 3] == same)
				{
					x += 8;
				}

				if (x >= width)
				{
					break;
				}
			}

			int bit = (row[x >> 3] >> (7 - (x & 7))) & 1;
			if (bit != colour)
			{
				changes[count++] = x;
				colour = bit;
			}

			x++;
		}

		return count;
	}

	private static void Render(Span<byte> row, int[] changes, int count, int width)
	{
		for (int i = 0; i < count; i += 2)
		{
			int start = changes[i];
			int end = i + 1 < count ? changes[i + 1] : width;
			SetBits(row, start, Math.Min(end, width));
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void SetBits(Span<byte> row, int start, int end)
	{
		if (start >= end)
		{
			return;
		}

		int first = start >> 3;
		int last = (end - 1) >> 3;
		byte firstMask = (byte)(0xFF >> (start & 7));
		byte lastMask = (byte)(0xFF << (7 - ((end - 1) & 7)));
		if (first == last)
		{
			row[first] |= (byte)(firstMask & lastMask);
			return;
		}

		row[first] |= firstMask;
		if (last - first > 1)
		{
			row.Slice(first + 1, last - first - 1).Fill(0xFF);
		}

		row[last] |= lastMask;
	}

	/// <summary>Appends a changing element, cancelling a zero-length run.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void Push(int[] changes, ref int count, int position, int width)
	{
		if (count > 0 && changes[count - 1] >= position)
		{
			// Equal: a zero-length run cancels; smaller: invalid data, ignored so the changes stay increasing.
			if (changes[count - 1] == position)
			{
				count--;
			}

			return;
		}

		if (count < width + 2)
		{
			changes[count++] = position;
		}
	}

	/// <summary>Reads one run (make-up codes then a terminating code); -1 when invalid.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int ReadRun(ref BitReader reader, int colour)
	{
		int[] table = TiffFaxCodes.RunTables[colour];
		int total = 0;
		for (int guard = 0; guard < 64; guard++)
		{
			int entry = table[reader.Peek(TiffFaxCodes.RunPeekBits)];
			if (entry == 0 || reader.AtEnd)
			{
				return -1;
			}

			int run = entry >> 4;
			if (run == TiffFaxCodes.EolRun)
			{
				return -1;
			}

			reader.Skip(entry & 15);
			total += run;
			if (run < 64)
			{
				return total;
			}
		}

		return -1;
	}

	private static int Decode1D(ref BitReader reader, int[] changes, int width)
	{
		int count = 0;
		int position = 0;
		int colour = 0;
		while (position < width)
		{
			int run = ReadRun(ref reader, colour);
			if (run < 0)
			{
				return -1;
			}

			position = Math.Min(position + run, width);
			if (position < width)
			{
				Push(changes, ref count, position, width);
			}

			colour ^= 1;
		}

		return count;
	}

	private static int Decode2D(ref BitReader reader, int[] reference, int refCount, int[] changes, int width)
	{
		int count = 0;
		int a0 = -1;
		int colour = 0;
		int j = 0;
		int guard = (width * 2) + 16;
		while (a0 < width)
		{
			if (--guard < 0 || reader.AtEnd)
			{
				return -1;
			}

			FindB1(reference, refCount, a0, colour, ref j);
			int b1 = reference[j];
			int b2 = reference[j + 1];

			int entry = TiffFaxCodes.ModeTable[reader.Peek(TiffFaxCodes.ModePeekBits)];
			if (entry == 0)
			{
				return -1;
			}

			reader.Skip(entry & 15);
			int mode = entry >> 4;
			switch (mode)
			{
				case TiffFaxCodes.ModePass:
					a0 = b2;
					break;
				case TiffFaxCodes.ModeHorizontal:
				{
					int start = Math.Max(a0, 0);
					int run1 = ReadRun(ref reader, colour);
					int run2 = run1 < 0 ? -1 : ReadRun(ref reader, colour ^ 1);
					if (run2 < 0)
					{
						return -1;
					}

					int a1 = Math.Min(start + run1, width);
					int a2 = Math.Min(a1 + run2, width);
					Push(changes, ref count, a1, width);
					Push(changes, ref count, a2, width);
					a0 = a2;
					break;
				}

				case TiffFaxCodes.ModeExtension:
					throw new NotSupportedException("CCITT uncompressed mode is not supported.");
				default:
				{
					int a1 = b1 + (mode - TiffFaxCodes.ModeVertical0);
					if (a1 < 0 || a1 > width || a1 <= a0)
					{
						return -1;
					}

					Push(changes, ref count, a1, width);
					a0 = a1;
					colour ^= 1;
					break;
				}
			}
		}

		// A trailing change at the right edge is not a change.
		while (count > 0 && changes[count - 1] >= width)
		{
			count--;
		}

		return count;
	}

	/// <summary>Moves <paramref name="j"/> to b1: the first change right of <paramref name="a0"/> whose colour is opposite to <paramref name="colour"/>.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void FindB1(int[] changes, int count, int a0, int colour, ref int j)
	{
		while (j > 0 && changes[j - 1] > a0)
		{
			j--;
		}

		while (j < count && changes[j] <= a0)
		{
			j++;
		}

		if ((j & 1) != colour)
		{
			j++;
		}

		if (j > count)
		{
			j = count;
		}
	}

	private static void WriteRun(ref BitWriter writer, int colour, int run)
	{
		while (run > 2560 + 63)
		{
			(int c, int l) = TiffFaxCodes.Makeup(colour, 2560);
			writer.Write(c, l);
			run -= 2560;
		}

		if (run >= 64)
		{
			(int c, int l) = TiffFaxCodes.Makeup(colour, run & ~63);
			writer.Write(c, l);
			run &= 63;
		}

		(int code, int length) = TiffFaxCodes.Terminating(colour, run);
		writer.Write(code, length);
	}

	private static void Encode1D(ref BitWriter writer, int[] changes, int count, int width)
	{
		int position = 0;
		for (int i = 0; i <= count; i++)
		{
			int end = i < count ? changes[i] : width;
			WriteRun(ref writer, i & 1, end - position);
			position = end;
		}
	}

	private static void Encode2D(ref BitWriter writer, int[] reference, int[] current, int width)
	{
		int a0 = -1;
		int colour = 0;
		int j = 0;
		int k = 0;
		int count = Array.IndexOf(current, width);
		int refCount = Array.IndexOf(reference, width);
		while (a0 < width)
		{
			FindB1(current, count, a0, colour, ref k);
			int a1 = current[k];
			FindB1(reference, refCount, a0, colour, ref j);
			int b1 = reference[j];
			int b2 = reference[j + 1];
			if (b2 < a1)
			{
				writer.Write(0b0001, 4);
				a0 = b2;
			}
			else if (Math.Abs(a1 - b1) <= 3)
			{
				switch (a1 - b1)
				{
					case 0: writer.Write(1, 1); break;
					case 1: writer.Write(0b011, 3); break;
					case 2: writer.Write(0b000011, 6); break;
					case 3: writer.Write(0b0000011, 7); break;
					case -1: writer.Write(0b010, 3); break;
					case -2: writer.Write(0b000010, 6); break;
					default: writer.Write(0b0000010, 7); break;
				}

				a0 = a1;
				colour ^= 1;
			}
			else
			{
				int a2 = current[k + 1];
				writer.Write(0b001, 3);
				WriteRun(ref writer, colour, a1 - Math.Max(a0, 0));
				WriteRun(ref writer, colour ^ 1, a2 - a1);
				a0 = a2;
			}
		}
	}

	/// <summary>An MSB-first bit reader that returns zero bits past the end.</summary>
	private ref struct BitReader
	{
		private readonly ReadOnlySpan<byte> data;
		private int position;
		private ulong buffer;
		private int count;
		private int overrun;

		public BitReader(ReadOnlySpan<byte> data)
		{
			this.data = data;
			this.position = 0;
			this.buffer = 0;
			this.count = 0;
			this.overrun = 0;
		}

		/// <summary>Gets a value indicating whether the reader has consumed all data bits.</summary>
		public readonly bool AtEnd => this.overrun > 0 && this.count <= this.overrun;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public int Peek(int bits)
		{
			if (this.count < bits)
			{
				this.Fill();
			}

			return (int)(this.buffer >> (64 - bits));
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Skip(int bits)
		{
			if (this.count < bits)
			{
				this.Fill();
			}

			this.buffer <<= bits;
			this.count -= bits;
		}

		public void AlignToByte()
		{
			this.Skip(this.count & 7);
		}

		private void Fill()
		{
			while (this.count <= 56)
			{
				ulong b;
				if (this.position < this.data.Length)
				{
					b = this.data[this.position++];
				}
				else
				{
					b = 0;
					this.overrun += 8;
				}

				this.buffer |= b << (56 - this.count);
				this.count += 8;
			}
		}
	}

	/// <summary>An MSB-first bit writer.</summary>
	private ref struct BitWriter
	{
		private readonly TiffByteSink output;
		private ulong buffer;
		private int count;

		public BitWriter(TiffByteSink output)
		{
			this.output = output;
			this.buffer = 0;
			this.count = 0;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Write(int code, int length)
		{
			this.buffer = (this.buffer << length) | (uint)code;
			this.count += length;
			while (this.count >= 8)
			{
				this.count -= 8;
				this.output.WriteByte((byte)(this.buffer >> this.count));
			}
		}

		public void AlignToByte()
		{
			if (this.count > 0)
			{
				this.Write(0, 8 - this.count);
			}
		}
	}
}
