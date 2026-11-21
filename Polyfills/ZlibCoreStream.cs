// Copyright (c) Ice Tea Group LLC.

using System.IO;
using System.IO.Compression;

namespace System.Drawing.Engine.Codecs.Common;

/// <summary>
/// A zlib stream (RFC 1950) with the behaviour of .NET's <c>System.IO.Compression.ZLibStream</c>, for .NET Framework,
/// which has no zlib stream (<see cref="ZLibStream"/> derives from it). Compression frames a
/// <see cref="DeflateStream"/>; decompression is a managed inflater (RFC 1951), which knows where the deflate data
/// ends and so can verify the Adler-32 trailer: <see cref="DeflateStream"/> reads ahead in the underlying stream and
/// does not tell how much of it the deflate data used.
/// </summary>
/// <remarks>
/// <para>
/// The behaviour is that of .NET 8 to 11 (zlib, checked against them by the tests on every framework):
/// </para>
/// <list type="bullet">
/// <item>The header must name deflate (CM 8) with a window of at most 32 KB (CINFO 7 or less) and pass its check
/// (FCHECK), else <see cref="InvalidDataException"/>; a preset dictionary (FDICT) is not supported
/// (<see cref="IOException"/>, as .NET's ZLibException).</item>
/// <item>Corrupt deflate data throws <see cref="InvalidDataException"/>; so does every read after it.</item>
/// <item>When the four bytes after the deflate data are present they must be the big-endian Adler-32 of the
/// decompressed data, else the read that reaches the end throws <see cref="InvalidDataException"/>.</item>
/// <item>A stream that ends early (in the header, the deflate data or the trailer) is not an error: the reads return
/// what could be decoded, then 0. Bytes after the trailer are ignored.</item>
/// <item>Compression writes the header (FLG level 0 for <see cref="CompressionLevel.NoCompression"/> and
/// <see cref="CompressionLevel.Fastest"/>, 2 for <see cref="CompressionLevel.Optimal"/>), the deflate data and the
/// trailer; a stream nothing was written to stays empty.</item>
/// </list>
/// </remarks>
internal class ZlibCoreStream : Stream
{
	private readonly Stream stream;
	private readonly bool leaveOpen;
	private readonly CompressionMode mode;
	private readonly CompressionLevel level;
	private Inflater? inflater;
	private DeflateStream? deflate;
	private uint adler = Adler32.Initial;
	private bool headerWritten;
	private bool disposed;

	/// <summary>Initializes a new instance of the <see cref="ZlibCoreStream"/> class.</summary>
	/// <param name="stream">The underlying stream.</param>
	/// <param name="mode">Whether to compress or decompress.</param>
	/// <param name="leaveOpen">Whether disposing this stream leaves <paramref name="stream"/> open.</param>
	public ZlibCoreStream(Stream stream, CompressionMode mode, bool leaveOpen = false)
	{
		this.stream = stream ?? throw new ArgumentNullException(nameof(stream));
		if (mode != CompressionMode.Compress && mode != CompressionMode.Decompress)
		{
			throw new ArgumentOutOfRangeException(nameof(mode));
		}

		this.mode = mode;
		this.level = CompressionLevel.Optimal;
		this.leaveOpen = leaveOpen;
	}

	/// <summary>Initializes a new instance of the <see cref="ZlibCoreStream"/> class that compresses.</summary>
	/// <param name="stream">The underlying stream.</param>
	/// <param name="level">The compression level.</param>
	/// <param name="leaveOpen">Whether disposing this stream leaves <paramref name="stream"/> open.</param>
	public ZlibCoreStream(Stream stream, CompressionLevel level, bool leaveOpen = false)
	{
		this.stream = stream ?? throw new ArgumentNullException(nameof(stream));
		this.mode = CompressionMode.Compress;
		this.level = level;
		this.leaveOpen = leaveOpen;
	}

	/// <inheritdoc/>
	public override bool CanRead => !this.disposed && this.mode == CompressionMode.Decompress && this.stream.CanRead;

	/// <inheritdoc/>
	public override bool CanWrite => !this.disposed && this.mode == CompressionMode.Compress && this.stream.CanWrite;

	/// <inheritdoc/>
	public override bool CanSeek => false;

	/// <inheritdoc/>
	public override long Length => throw new NotSupportedException();

	/// <inheritdoc/>
	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	/// <inheritdoc/>
	public override int Read(byte[] buffer, int offset, int count)
	{
		if (buffer is null)
		{
			throw new ArgumentNullException(nameof(buffer));
		}

		if (offset < 0 || count < 0 || count > buffer.Length - offset)
		{
			throw new ArgumentOutOfRangeException(nameof(count));
		}

		return this.ReadCore(buffer.AsSpan(offset, count));
	}

	/// <inheritdoc/>
	public override int ReadByte()
	{
		Span<byte> one = stackalloc byte[1];
		return this.ReadCore(one) == 0 ? -1 : one[0];
	}

#if NET
	/// <inheritdoc/>
	public override int Read(Span<byte> buffer) => this.ReadCore(buffer);
#endif

	/// <inheritdoc/>
	public override void Write(byte[] buffer, int offset, int count)
	{
		if (buffer is null)
		{
			throw new ArgumentNullException(nameof(buffer));
		}

		if (offset < 0 || count < 0 || count > buffer.Length - offset)
		{
			throw new ArgumentOutOfRangeException(nameof(count));
		}

		if (this.disposed)
		{
			throw new ObjectDisposedException(nameof(ZlibCoreStream));
		}

		if (this.mode != CompressionMode.Compress)
		{
			throw new NotSupportedException();
		}

		this.WriteHeader();
		this.adler = Adler32.Update(this.adler, buffer.AsSpan(offset, count));
		this.deflate!.Write(buffer, offset, count);
	}

	/// <inheritdoc/>
	public override void Flush() => this.deflate?.Flush();

	/// <inheritdoc/>
	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override void SetLength(long value) => throw new NotSupportedException();

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		try
		{
			if (disposing && !this.disposed)
			{
				this.disposed = true;
				if (this.deflate is { } d)
				{
					// The deflate data ends, then the trailer: Adler-32 of the uncompressed data, big-endian.
					d.Dispose();
					this.stream.WriteByte((byte)(this.adler >> 24));
					this.stream.WriteByte((byte)(this.adler >> 16));
					this.stream.WriteByte((byte)(this.adler >> 8));
					this.stream.WriteByte((byte)this.adler);
				}

				if (!this.leaveOpen)
				{
					this.stream.Dispose();
				}
			}
		}
		finally
		{
			base.Dispose(disposing);
		}
	}

	private int ReadCore(Span<byte> buffer)
	{
		if (this.disposed)
		{
			throw new ObjectDisposedException(nameof(ZlibCoreStream));
		}

		if (this.mode != CompressionMode.Decompress)
		{
			throw new NotSupportedException();
		}

		return (this.inflater ??= new Inflater(this.stream)).Read(buffer);
	}

	private void WriteHeader()
	{
		if (this.headerWritten)
		{
			return;
		}

		// CMF 0x78: deflate with a 32 KB window. FLG: the level (FLEVEL 0 for zlib levels 0 and 1, which .NET
		// Framework uses for NoCompression and Fastest, 2 for the default level of Optimal) and the check bits.
		byte flg = this.level is CompressionLevel.NoCompression or CompressionLevel.Fastest ? (byte)0x01 : (byte)0x9C;
		this.stream.WriteByte(0x78);
		this.stream.WriteByte(flg);
		this.deflate = new DeflateStream(this.stream, this.level, leaveOpen: true);
		this.headerWritten = true;
	}

	/// <summary>
	/// The inflater: RFC 1950 framing around RFC 1951 deflate data, decoded into a 64 KB ring that keeps the 32 KB
	/// window and the bytes not read yet.
	/// </summary>
	private sealed class Inflater
	{
		private const int RingSize = 1 << 16;
		private const int RingMask = RingSize - 1;

		// Decoding stops once this many bytes wait to be read: a match adds at most 258, so the ring always keeps the
		// unread bytes and the 32 KB window behind them.
		private const int MaxPending = 1 << 15;

		private static readonly ushort[] LengthBase =
		{
			3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258,
		};

		private static readonly byte[] LengthExtra =
		{
			0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0,
		};

		private static readonly ushort[] DistanceBase =
		{
			1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097,
			6145, 8193, 12289, 16385, 24577,
		};

		private static readonly byte[] DistanceExtra =
		{
			0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13,
		};

		// The order of the code length code lengths (RFC 1951 3.2.7).
		private static readonly byte[] CodeLengthOrder = { 16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15 };

		private static readonly Huffman FixedLiterals = CreateFixed(literals: true);
		private static readonly Huffman FixedDistances = CreateFixed(literals: false);

		private readonly Stream input;
		private readonly byte[] inputBuffer = new byte[16384];
		private readonly byte[] ring = new byte[RingSize];
		private int inputPosition;
		private int inputEnd;
		private bool inputEnded;
		private ulong bits;
		private int bitCount;

		private long produced;
		private long delivered;
		private uint adler = Adler32.Initial;

		private Phase phase = Phase.Header;
		private bool lastBlock;
		private int storedRemaining;
		private int copyLength;
		private int copyDistance;
		private Huffman? literals;
		private Huffman? distances;

		public Inflater(Stream input)
		{
			this.input = input;
		}

		private enum Phase
		{
			Header,
			BlockHeader,
			Stored,
			Codes,
			Trailer,
			Done,
			Failed,
		}

		public int Read(Span<byte> buffer)
		{
			if (this.phase == Phase.Failed)
			{
				throw Corrupt();
			}

			if (buffer.Length == 0)
			{
				return 0;
			}

			try
			{
				while (this.produced == this.delivered && this.phase != Phase.Done)
				{
					this.Produce();
				}
			}
			catch (Exception e) when (e is InvalidDataException or IOException)
			{
				this.phase = Phase.Failed;
				throw;
			}

			int n = (int)Math.Min(buffer.Length, this.produced - this.delivered);
			int start = (int)(this.delivered & RingMask);
			int first = Math.Min(n, RingSize - start);
			this.ring.AsSpan(start, first).CopyTo(buffer);
			this.ring.AsSpan(0, n - first).CopyTo(buffer.Slice(first));
			this.adler = Adler32.Update(this.adler, buffer.Slice(0, n));
			this.delivered += n;
			return n;
		}

		private static InvalidDataException Corrupt(string? message = null) =>
			new(message ?? "The zlib stream contains invalid data.");

		private static Huffman CreateFixed(bool literals)
		{
			byte[] lengths = new byte[literals ? 288 : 32];
			if (literals)
			{
				lengths.AsSpan(0, 144).Fill(8);
				lengths.AsSpan(144, 112).Fill(9);
				lengths.AsSpan(256, 24).Fill(7);
				lengths.AsSpan(280, 8).Fill(8);
			}
			else
			{
				lengths.AsSpan().Fill(5);
			}

			return Huffman.Build(lengths, Huffman.Kind.Fixed)!;
		}

		/// <summary>Decodes until bytes wait to be read, the stream ends or the input runs out.</summary>
		private void Produce()
		{
			switch (this.phase)
			{
				case Phase.Header:
					this.ReadHeader();
					break;
				case Phase.BlockHeader:
					this.ReadBlockHeader();
					break;
				case Phase.Stored:
					this.CopyStored();
					break;
				case Phase.Codes:
					this.DecodeCodes();
					break;
				case Phase.Trailer:
					this.CheckTrailer();
					break;
			}
		}

		private void ReadHeader()
		{
			if (!this.Need(16))
			{
				this.phase = Phase.Done;
				return;
			}

			int cmf = this.Take(8);
			int flg = this.Take(8);
			if (((cmf << 8) | flg) % 31 != 0)
			{
				throw Corrupt("The zlib header check is incorrect.");
			}

			if ((cmf & 0x0F) != 8)
			{
				throw Corrupt("The zlib stream uses an unknown compression method.");
			}

			if ((cmf >> 4) > 7)
			{
				throw Corrupt("The zlib stream declares an invalid window size.");
			}

			if ((flg & 0x20) != 0)
			{
				throw new IOException("The zlib stream needs a preset dictionary, which is not supported.");
			}

			this.phase = Phase.BlockHeader;
		}

		private void ReadBlockHeader()
		{
			if (!this.Need(3))
			{
				this.phase = Phase.Done;
				return;
			}

			// Peeked, not taken, so that a block header cut by the end of the input is not half read.
			int header = this.Peek(3);
			int type = header >> 1;
			switch (type)
			{
				case 0:
				{
					int skip = (this.bitCount - 3) & 7;
					if (!this.Need(3 + skip + 32))
					{
						this.phase = Phase.Done;
						return;
					}

					this.Take(3 + skip);
					int length = this.Take(16);
					int complement = this.Take(16);
					if (length != (~complement & 0xFFFF))
					{
						throw Corrupt("A stored block has an invalid length.");
					}

					this.storedRemaining = length;
					this.phase = Phase.Stored;
					break;
				}

				case 1:
					this.Take(3);
					this.literals = FixedLiterals;
					this.distances = FixedDistances;
					this.phase = Phase.Codes;
					break;
				case 2:
					if (!this.ReadDynamicTables())
					{
						this.phase = Phase.Done;
						return;
					}

					break;
				default:
					throw Corrupt("A block has an invalid type.");
			}

			this.lastBlock = (header & 1) != 0;
		}

		/// <summary>Reads the code lengths of a dynamic block (RFC 1951 3.2.7); false when the input ends first.</summary>
		private bool ReadDynamicTables()
		{
			if (!this.Need(3 + 14))
			{
				return false;
			}

			// When the input ends inside the tables, nothing more is decoded (as zlib does): the state is not restored.
			this.Take(3);
			int literalCount = this.Take(5) + 257;
			int distanceCount = this.Take(5) + 1;
			int codeLengthCount = this.Take(4) + 4;
			if (literalCount > 286 || distanceCount > 30)
			{
				throw Corrupt("A block has too many length or distance symbols.");
			}

			Span<byte> codeLengthLengths = stackalloc byte[19];
			for (int i = 0; i < codeLengthCount; i++)
			{
				if (!this.Need(3))
				{
					return false;
				}

				codeLengthLengths[CodeLengthOrder[i]] = (byte)this.Take(3);
			}

			Huffman codeLengths = Huffman.Build(codeLengthLengths, Huffman.Kind.CodeLengths)
				?? throw Corrupt("A block has invalid code length codes.");
			byte[] lengths = new byte[literalCount + distanceCount];
			int index = 0;
			while (index < lengths.Length)
			{
				this.Fill();
				int symbol = codeLengths.Decode(this.bits, this.bitCount, out int used);
				if (symbol == Huffman.NeedMore)
				{
					return false;
				}

				if (symbol < 0)
				{
					throw Corrupt("A block has an invalid code length code.");
				}

				if (symbol < 16)
				{
					this.Drop(used);
					lengths[index++] = (byte)symbol;
					continue;
				}

				int extraBits = symbol == 16 ? 2 : symbol == 17 ? 3 : 7;
				if (used + extraBits > this.bitCount)
				{
					return false;
				}

				this.Drop(used);
				int extra = this.Take(extraBits);
				int repeat;
				byte value = 0;
				if (symbol == 16)
				{
					if (index == 0)
					{
						throw Corrupt("A block repeats a code length before the first one.");
					}

					value = lengths[index - 1];
					repeat = 3 + extra;
				}
				else
				{
					repeat = symbol == 17 ? 3 + extra : 11 + extra;
				}

				if (index + repeat > lengths.Length)
				{
					throw Corrupt("A block repeats a code length past the last symbol.");
				}

				lengths.AsSpan(index, repeat).Fill(value);
				index += repeat;
			}

			if (lengths[256] == 0)
			{
				throw Corrupt("A block has no end-of-block code.");
			}

			this.literals = Huffman.Build(lengths.AsSpan(0, literalCount), Huffman.Kind.Literals)
				?? throw Corrupt("A block has invalid literal/length codes.");
			this.distances = Huffman.Build(lengths.AsSpan(literalCount, distanceCount), Huffman.Kind.Distances)
				?? throw Corrupt("A block has invalid distance codes.");
			this.phase = Phase.Codes;
			return true;
		}

		private void CopyStored()
		{
			while (this.storedRemaining > 0 && this.produced - this.delivered < MaxPending)
			{
				// Whole bytes left in the bit buffer first (the block starts byte-aligned), then the input buffer.
				if (this.bitCount >= 8)
				{
					this.ring[(int)(this.produced++ & RingMask)] = (byte)this.Take(8);
					this.storedRemaining--;
					continue;
				}

				if (this.inputPosition == this.inputEnd && !this.ReadInput())
				{
					this.phase = Phase.Done;
					return;
				}

				int start = (int)(this.produced & RingMask);
				int n = Math.Min(Math.Min(this.storedRemaining, this.inputEnd - this.inputPosition), RingSize - start);
				n = Math.Min(n, MaxPending - (int)(this.produced - this.delivered));
				Buffer.BlockCopy(this.inputBuffer, this.inputPosition, this.ring, start, n);
				this.inputPosition += n;
				this.produced += n;
				this.storedRemaining -= n;
			}

			if (this.storedRemaining == 0)
			{
				this.phase = this.lastBlock ? Phase.Trailer : Phase.BlockHeader;
			}
		}

		private void DecodeCodes()
		{
			Huffman lit = this.literals!;
			Huffman dist = this.distances!;
			byte[] window = this.ring;
			while (this.produced - this.delivered < MaxPending)
			{
				if (this.copyLength > 0)
				{
					long from = this.produced - this.copyDistance;
					long to = this.produced;
					for (int i = 0; i < this.copyLength; i++)
					{
						window[(int)((to + i) & RingMask)] = window[(int)((from + i) & RingMask)];
					}

					this.produced += this.copyLength;
					this.copyLength = 0;
					continue;
				}

				this.Fill();
				int symbol = lit.Decode(this.bits, this.bitCount, out int used);
				if (symbol == Huffman.NeedMore)
				{
					this.phase = Phase.Done;
					return;
				}

				if (symbol < 0 || symbol > 285)
				{
					throw Corrupt("A block has an invalid literal/length code.");
				}

				if (symbol < 256)
				{
					this.Drop(used);
					window[(int)(this.produced++ & RingMask)] = (byte)symbol;
					continue;
				}

				if (symbol == 256)
				{
					this.Drop(used);
					this.phase = this.lastBlock ? Phase.Trailer : Phase.BlockHeader;
					return;
				}

				// A length and a distance: taken together, or not at all when the input ends inside them.
				int lengthCode = symbol - 257;
				int lengthBits = LengthExtra[lengthCode];
				int total = used + lengthBits;
				if (total > this.bitCount)
				{
					this.phase = Phase.Done;
					return;
				}

				int length = LengthBase[lengthCode] + (int)((this.bits >> used) & ((1UL << lengthBits) - 1));
				int distanceSymbol = dist.Decode(this.bits >> total, this.bitCount - total, out int distanceUsed);
				if (distanceSymbol == Huffman.NeedMore)
				{
					this.phase = Phase.Done;
					return;
				}

				if (distanceSymbol < 0 || distanceSymbol > 29)
				{
					throw Corrupt("A block has an invalid distance code.");
				}

				total += distanceUsed;
				int distanceBits = DistanceExtra[distanceSymbol];
				if (total + distanceBits > this.bitCount)
				{
					this.phase = Phase.Done;
					return;
				}

				int distance = DistanceBase[distanceSymbol] + (int)((this.bits >> total) & ((1UL << distanceBits) - 1));
				this.Drop(total + distanceBits);
				if (distance > this.produced)
				{
					throw Corrupt("A block refers to data before the start of the stream.");
				}

				this.copyLength = length;
				this.copyDistance = distance;
			}
		}

		private void CheckTrailer()
		{
			// The trailer starts at the next byte boundary; it is checked only when all four bytes are there.
			this.Drop(this.bitCount & 7);
			this.phase = Phase.Done;
			if (!this.Need(32))
			{
				return;
			}

			uint expected = (uint)this.Take(8) << 24;
			expected |= (uint)this.Take(8) << 16;
			expected |= (uint)this.Take(8) << 8;
			expected |= (uint)this.Take(8);

			// Adler-32 of everything decoded: the bytes read so far and those still waiting in the ring.
			uint actual = this.adler;
			long pending = this.produced - this.delivered;
			int start = (int)(this.delivered & RingMask);
			int first = (int)Math.Min(pending, RingSize - start);
			actual = Adler32.Update(actual, this.ring.AsSpan(start, first));
			actual = Adler32.Update(actual, this.ring.AsSpan(0, (int)pending - first));
			if (actual != expected)
			{
				throw Corrupt("The zlib stream's Adler-32 checksum does not match its data.");
			}
		}

		/// <summary>Loads whole bytes of the input into the bit buffer while there is room for them.</summary>
		private void Fill()
		{
			while (this.bitCount <= 56)
			{
				if (this.inputPosition == this.inputEnd && !this.ReadInput())
				{
					return;
				}

				this.bits |= (ulong)this.inputBuffer[this.inputPosition++] << this.bitCount;
				this.bitCount += 8;
			}
		}

		/// <summary>Makes <paramref name="count"/> bits available (at most 57); false when the input ends first.</summary>
		private bool Need(int count)
		{
			while (this.bitCount < count)
			{
				if (this.inputPosition == this.inputEnd && !this.ReadInput())
				{
					return false;
				}

				this.bits |= (ulong)this.inputBuffer[this.inputPosition++] << this.bitCount;
				this.bitCount += 8;
			}

			return true;
		}

		private bool ReadInput()
		{
			if (this.inputEnded)
			{
				return false;
			}

			int n = this.input.Read(this.inputBuffer, 0, this.inputBuffer.Length);
			if (n <= 0)
			{
				this.inputEnded = true;
				return false;
			}

			this.inputPosition = 0;
			this.inputEnd = n;
			return true;
		}

		private int Peek(int count) => (int)(this.bits & ((1UL << count) - 1));

		private int Take(int count)
		{
			int value = this.Peek(count);
			this.Drop(count);
			return value;
		}

		private void Drop(int count)
		{
			this.bits >>= count;
			this.bitCount -= count;
		}
	}

	/// <summary>A canonical Huffman code (RFC 1951 3.2.2) with a lookup table for the short codes.</summary>
	private sealed class Huffman
	{
		/// <summary>The result of <see cref="Decode"/> when the bits run out before a code is complete.</summary>
		public const int NeedMore = -2;

		private const int FastBits = 9;

		// Per FastBits-bit index (bits in stream order): symbol << 4 | code length, or 0 for a longer or no code.
		private readonly int[] fast = new int[1 << FastBits];
		private readonly short[] counts = new short[16];
		private readonly short[] symbols;

		private Huffman(int symbolCount)
		{
			this.symbols = new short[symbolCount];
		}

		public enum Kind
		{
			Fixed,
			CodeLengths,
			Literals,
			Distances,
		}

		/// <summary>
		/// Builds the code of <paramref name="lengths"/>, or returns <see langword="null"/> when the lengths do not form
		/// a valid code: over-subscribed, or incomplete (allowed, as zlib does, only for literal/length and distance
		/// codes of a single one-bit code, and for the fixed codes, which leave two symbols unused).
		/// </summary>
		public static Huffman? Build(ReadOnlySpan<byte> lengths, Kind kind)
		{
			var code = new Huffman(lengths.Length);
			foreach (byte length in lengths)
			{
				code.counts[length]++;
			}

			code.counts[0] = 0;
			int left = 1;
			int max = 0;
			for (int length = 1; length < 16; length++)
			{
				left <<= 1;
				left -= code.counts[length];
				if (left < 0)
				{
					return null;
				}

				if (code.counts[length] != 0)
				{
					max = length;
				}
			}

			// No code at all (a block without matches has no distance codes) decodes nothing: every lookup fails.
			if (max > 0 && left > 0 && kind != Kind.Fixed && (kind == Kind.CodeLengths || max != 1))
			{
				return null;
			}

			// Symbols sorted by code length, then by value: the order of the canonical codes.
			Span<short> offsets = stackalloc short[16];
			for (int length = 1; length < 15; length++)
			{
				offsets[length + 1] = (short)(offsets[length] + code.counts[length]);
			}

			for (int symbol = 0; symbol < lengths.Length; symbol++)
			{
				if (lengths[symbol] != 0)
				{
					code.symbols[offsets[lengths[symbol]]++] = (short)symbol;
				}
			}

			// The table: each code of FastBits bits or fewer, bit-reversed (the stream sends codes high bit first),
			// at every index that ends with it.
			int next = 0;
			int index = 0;
			for (int length = 1; length <= FastBits; length++)
			{
				for (int i = 0; i < code.counts[length]; i++)
				{
					int reversed = Reverse(next + i, length);
					int entry = (code.symbols[index + i] << 4) | length;
					for (int k = reversed; k < (1 << FastBits); k += 1 << length)
					{
						code.fast[k] = entry;
					}
				}

				index += code.counts[length];
				next = (next + code.counts[length]) << 1;
			}

			return code;
		}

		/// <summary>
		/// Decodes one symbol from the low bits of <paramref name="bits"/> (<paramref name="available"/> of them valid).
		/// </summary>
		/// <returns>The symbol, <see cref="NeedMore"/> when the bits end inside the code, or -1 for a code that is not
		/// in the table (incomplete codes).</returns>
		public int Decode(ulong bits, int available, out int used)
		{
			int entry = this.fast[(int)bits & ((1 << FastBits) - 1)];
			if (entry != 0)
			{
				used = entry & 15;
				return used <= available ? entry >> 4 : NeedMore;
			}

			// Longer codes, bit by bit (RFC 1951 canonical order: within a length, codes count up from 'first').
			int code = 0;
			int first = 0;
			int index = 0;
			for (int length = 1; length < 16; length++)
			{
				if (length > available)
				{
					used = 0;
					return NeedMore;
				}

				code |= (int)(bits >> (length - 1)) & 1;
				int count = this.counts[length];
				if (code - first < count)
				{
					used = length;
					return this.symbols[index + code - first];
				}

				index += count;
				first = (first + count) << 1;
				code <<= 1;
			}

			used = 0;
			return -1;
		}

		private static int Reverse(int value, int length)
		{
			int result = 0;
			for (int i = 0; i < length; i++)
			{
				result = (result << 1) | (value & 1);
				value >>= 1;
			}

			return result;
		}
	}
}
