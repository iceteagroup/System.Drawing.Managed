// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Pixels;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
#endif

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>
/// Huffman entropy decoding of one scan (T.81 F.2 sequential, G.2 progressive), including restart intervals (with
/// resynchronization on corrupt data) and truncated data.
/// </summary>
/// <remarks>
/// Sequential scans are transformed straight into the component planes (at the reduced size of the component, see
/// <see cref="JpegScaledIdct"/>); progressive scans accumulate coefficients. When the planes are rings of a few MCU
/// lines, an <see cref="IJpegLineSink"/> is told before each new MCU line is written, so that it can consume the lines
/// before them. Corrupt data never throws out of <see cref="DecodeScan"/>: the decoder skips to the next restart marker
/// when there is one, otherwise it stops and leaves the rest of the scan as it was (grey for sequential frames).
/// </remarks>
internal sealed unsafe class JpegScanDecoder
{
	private const int ModeSequential = 0;
	private const int ModeDcFirst = 1;
	private const int ModeDcRefine = 2;
	private const int ModeAcFirst = 3;
	private const int ModeAcRefine = 4;

	private readonly byte[] data;
	private readonly int end;
	private readonly short[] scratch;
	private readonly short[] probeBlock;

	private int pos;
	private ulong bits;
	private int count;
	private bool markerHit;
	private int padBits;
	private int eobrun;

	private int mode;
	private int ss;
	private int se;
	private int al;
	private bool probing;

	/// <summary>Initializes a new instance of the <see cref="JpegScanDecoder"/> class over the file bytes.</summary>
	/// <param name="data">The file bytes.</param>
	/// <param name="end">The end of the file in <paramref name="data"/>.</param>
	/// <param name="pins">The pins of the decode, which keep the work blocks at their address until the decode ends.</param>
	public JpegScanDecoder(byte[] data, int end, ArrayPins pins)
	{
		this.data = data;
		this.end = end;
		this.scratch = pins.Allocate<short>(64);
		this.probeBlock = pins.Allocate<short>(64);
	}

	/// <summary>Gets the number of MCUs decoded so far, over all scans.</summary>
	public long McusDecoded { get; private set; }

	/// <summary>Gets a value indicating whether corrupt or missing data was met.</summary>
	public bool HadErrors { get; private set; }

	/// <summary>
	/// Decodes the first MCU of a scan without storing anything, to learn whether the full decode would decode at least
	/// one MCU of it (the first MCU of a scan is decoded from zero coefficients, so the result does not depend on
	/// earlier scans).
	/// </summary>
	/// <returns><see langword="true"/> when the first MCU decodes without invalid codes.</returns>
	public bool ProbeFirstMcu(JpegFrame frame, JpegComponent[] components, int start, int ss, int se, int ah, int al)
	{
		this.Begin(frame, components, start, ss, se, ah, al);
		this.probing = true;
		try
		{
			this.DecodeMcu(components, 0, 0);
			return true;
		}
		catch (InvalidDataException)
		{
			return false;
		}
		finally
		{
			this.probing = false;
		}
	}

	/// <summary>Decodes one scan whose entropy-coded data starts at <paramref name="start"/>.</summary>
	/// <param name="frame">The frame.</param>
	/// <param name="components">The components of the scan.</param>
	/// <param name="start">The position of the entropy-coded data.</param>
	/// <param name="ss">The start of spectral selection.</param>
	/// <param name="se">The end of spectral selection.</param>
	/// <param name="ah">The successive approximation high bit.</param>
	/// <param name="al">The successive approximation low bit.</param>
	/// <param name="restartInterval">The restart interval in MCUs (0 = none).</param>
	/// <param name="sink">Told before the first block of each MCU line is written (sequential scans), or <see langword="null"/>.</param>
	/// <returns>The position of the marker that follows the scan data (or the end of the data).</returns>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public int DecodeScan(JpegFrame frame, JpegComponent[] components, int start, int ss, int se, int ah, int al, int restartInterval, IJpegLineSink? sink = null)
	{
		this.Begin(frame, components, start, ss, se, ah, al);
		bool single = components.Length == 1;
		int perLine = single ? components[0].UsedBlocksPerLine : frame.McusX;
		long total = single ? (long)components[0].UsedBlocksPerLine * components[0].UsedBlockRows : (long)frame.McusX * frame.McusY;
		long mcu = 0;
		int line = -1;
		while (mcu < total)
		{
			long intervalStart = mcu;
			long intervalEnd = restartInterval > 0 ? Math.Min(total, mcu + restartInterval) : total;
			bool ok = true;
			try
			{
				while (mcu < intervalEnd)
				{
					if (this.eobrun > 0 && this.mode == ModeAcFirst)
					{
						// Blocks inside an end-of-band run of a first AC pass are untouched: skip them in one step.
						long skip = Math.Min(this.eobrun, intervalEnd - mcu);
						this.eobrun -= (int)skip;
						mcu += skip;
						this.McusDecoded += skip;
						continue;
					}

					int my = (int)(mcu / perLine);
					int mx = (int)(mcu - ((long)my * perLine));
					if (my != line && sink != null)
					{
						sink.StartLine(my);
						line = my;
					}

					this.DecodeMcu(components, my, mx);
					mcu++;
					this.McusDecoded++;
					if (this.padBits > this.count)
					{
						// The MCU ran into a marker or the end of the data: truncated or corrupt.
						ok = false;
						break;
					}
				}
			}
			catch (InvalidDataException)
			{
				ok = false;
			}

			if (!ok)
			{
				this.HadErrors = true;
			}

			if (mcu >= total || restartInterval == 0)
			{
				break;
			}

			// Resynchronize at the next marker, which should be RST(interval mod 8).
			int marker = this.FindMarker();
			if (marker < JpegTables.RST0 || marker > JpegTables.RST0 + 7)
			{
				this.HadErrors = true;
				break;
			}

			this.pos += 2;
			this.ResetBits();
			this.eobrun = 0;
			foreach (JpegComponent c in components)
			{
				c.DcPredictor = 0;
			}

			long interval = intervalStart / restartInterval;
			int delta = ((marker - JpegTables.RST0) - (int)(interval & 7)) & 7;
			if (delta != 0)
			{
				this.HadErrors = true;
			}

			mcu = Math.Min(total, (interval + 1 + delta) * restartInterval);
		}

		this.FindMarker();
		return this.pos;
	}

	private void Begin(JpegFrame frame, JpegComponent[] components, int start, int ss, int se, int ah, int al)
	{
		this.pos = start;
		this.ResetBits();
		this.eobrun = 0;
		this.ss = ss;
		this.se = se;
		this.al = al;
		this.mode = !frame.Progressive ? ModeSequential
			: ss == 0 ? (ah == 0 ? ModeDcFirst : ModeDcRefine)
			: (ah == 0 ? ModeAcFirst : ModeAcRefine);
		foreach (JpegComponent c in components)
		{
			c.DcPredictor = 0;
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void DecodeMcu(JpegComponent[] components, int my, int mx)
	{
		if (components.Length == 1)
		{
			this.DecodeBlock(components[0], my, mx);
			return;
		}

		foreach (JpegComponent c in components)
		{
			for (int v = 0; v < c.V; v++)
			{
				for (int h = 0; h < c.H; h++)
				{
					this.DecodeBlock(c, (my * c.V) + v, (mx * c.H) + h);
				}
			}
		}
	}

	private void ResetBits()
	{
		this.bits = 0;
		this.count = 0;
		this.markerHit = false;
		this.padBits = 0;
	}

	/// <summary>Moves <see cref="pos"/> to the next marker (its 0xFF) and returns its code, or -1 at the end.</summary>
	private int FindMarker()
	{
		this.ResetBits();
		byte[] d = this.data;
		int p = this.pos;
		while (p + 1 < this.end)
		{
			if (d[p] == 0xFF)
			{
				byte b = d[p + 1];
				if (b != 0 && b != 0xFF)
				{
					this.pos = p;
					return b;
				}
			}

			p++;
		}

		this.pos = this.end;
		return -1;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void Fill()
	{
		byte[] d = this.data;
		if (!this.markerHit && this.pos + 8 <= this.end)
		{
			// Fast path: append whole bytes at once when none of them is 0xFF (no stuffing, no marker).
			ulong word = BinaryPrimitives.ReadUInt64BigEndian(d.AsSpan(this.pos, 8));
			int bytes = (64 - this.count) >> 3;
			ulong inverted = ~word;
			ulong zeroBytes = (inverted - 0x0101010101010101UL) & ~inverted & 0x8080808080808080UL;
			if ((zeroBytes >> (64 - (8 * bytes))) == 0)
			{
				ulong top = bytes == 8 ? word : word & ~(ulong.MaxValue >> (8 * bytes));
				this.bits |= top >> this.count;
				this.count += 8 * bytes;
				this.pos += bytes;
				return;
			}
		}

		while (this.count <= 56)
		{
			int b;
			if (this.markerHit)
			{
				b = 0;
				this.padBits += 8;
			}
			else if (this.pos >= this.end)
			{
				this.markerHit = true;
				continue;
			}
			else
			{
				b = d[this.pos];
				if (b == 0xFF)
				{
					int p = this.pos + 1;
					while (p < this.end && d[p] == 0xFF)
					{
						p++;
					}

					if (p < this.end && d[p] == 0)
					{
						this.pos = p + 1;
					}
					else
					{
						// A marker (or the end): stop here and feed zeros.
						this.pos = p - 1;
						this.markerHit = true;
						continue;
					}
				}
				else
				{
					this.pos++;
				}
			}

			this.bits |= (ulong)b << (56 - this.count);
			this.count += 8;
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private int DecodeHuffman(JpegHuffmanTable table)
	{
		if (this.count < 16)
		{
			this.Fill();
		}

		int entry = table.Lookup[(int)(this.bits >> (64 - JpegHuffmanTable.LookupBits))];
		if (entry != 0)
		{
			int length = entry >> 8;
			this.bits <<= length;
			this.count -= length;
			return entry & 0xFF;
		}

		return this.DecodeHuffmanSlow(table);
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private int DecodeHuffmanSlow(JpegHuffmanTable table)
	{
		int code16 = (int)(this.bits >> 48);
		for (int length = JpegHuffmanTable.LookupBits + 1; length <= 16; length++)
		{
			int code = code16 >> (16 - length);
			if (code <= table.MaxCode[length])
			{
				this.bits <<= length;
				this.count -= length;
				return table.Values[(code + table.ValueOffset[length]) & 0xFF];
			}
		}

		throw new InvalidDataException("Invalid JPEG Huffman code.");
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private int GetBits(int n)
	{
		if (n == 0)
		{
			return 0;
		}

		if (this.count < n)
		{
			this.Fill();
		}

		int value = (int)(this.bits >> (64 - n));
		this.bits <<= n;
		this.count -= n;
		return value;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private int GetBit()
	{
		if (this.count < 1)
		{
			this.Fill();
		}

		int value = (int)(this.bits >> 63);
		this.bits <<= 1;
		this.count--;
		return value;
	}

	/// <summary>EXTEND (T.81 F.2.2.1): maps the <paramref name="s"/>-bit magnitude category value to its signed value.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private int Receive(int s)
	{
		int v = this.GetBits(s);
		return v < (1 << (s - 1)) ? v - (1 << s) + 1 : v;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static short Saturate(int value) => (short)MathCompat.Clamp(value, short.MinValue, short.MaxValue);

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void DecodeBlock(JpegComponent c, int by, int bx)
	{
		switch (this.mode)
		{
			case ModeSequential:
				this.DecodeSequential(c, by, bx);
				break;
			case ModeDcFirst:
				this.DecodeDcFirst(c, this.BlockCoefficients(c, by, bx));
				break;
			case ModeDcRefine:
				if (this.GetBit() != 0)
				{
					short* p = this.BlockCoefficients(c, by, bx);
					p[0] = (short)(ushort)((ushort)p[0] | (1 << this.al));
				}

				break;
			case ModeAcFirst:
				this.DecodeAcFirst(c, this.BlockCoefficients(c, by, bx));
				break;
			default:
				this.DecodeAcRefine(c, this.BlockCoefficients(c, by, bx));
				break;
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private short* BlockCoefficients(JpegComponent c, int by, int bx)
	{
		if (this.probing)
		{
			// The first MCU of a scan starts from zero coefficients.
			short* block = (short*)Unsafe.AsPointer(ref ArrayCompat.GetDataReference(this.probeBlock));
			new Span<short>(block, 64).Clear();
			return block;
		}

		return c.Coefficients!.Block(by, bx);
	}

	// Coefficient indices: every k is checked against 63 (sequential) or Se <= 63 (progressive) before a store, and
	// corrupt run lengths throw. The stores also mask k with 63, so an index can never leave the 64-entry zig-zag
	// table or the 64-coefficient block, whatever the run lengths.
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void DecodeSequential(JpegComponent c, int by, int bx)
	{
		short* block = (short*)Unsafe.AsPointer(ref ArrayCompat.GetDataReference(this.scratch));
		ReadOnlySpan<byte> zigzag = JpegTables.ZigZag;

		int t = this.DecodeHuffman(c.DcTable!);
		int diff = t == 0 ? 0 : this.Receive(Math.Min(t, 16));
		int dc = c.DcPredictor + diff;
		c.DcPredictor = dc;
		block[0] = Saturate(dc);

		// The bit buffer is kept in locals (registers) and written back around the calls that use it.
		JpegHuffmanTable ac = c.AcTable!;
		ref uint codings = ref ArrayCompat.GetDataReference(ac.Codings);
		ref byte order = ref MemoryMarshal.GetReference(zigzag);
		ref byte data = ref ArrayCompat.GetDataReference(this.data);
		ulong bits = this.bits;
		int count = this.count;
		int last = 0;
		for (int k = 1; k < 64;)
		{
			if (count < 16)
			{
				if (!this.markerHit && this.pos + 8 <= this.end)
				{
					// Six bytes at once when none of the next eight is 0xFF, as in Fill.
					ulong word = BinaryPrimitives.ReverseEndianness(Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref data, this.pos)));
					if (BitConverter.IsLittleEndian && ((~word - 0x0101010101010101UL) & word & 0x8080808080808080UL) == 0)
					{
						bits |= word >> 16 << (16 - count);
						count += 48;
						this.pos += 6;
						goto Filled;
					}
				}

				this.bits = bits;
				this.count = count;
				this.Fill();
				bits = this.bits;
				count = this.count;
			}

		Filled:
			uint coding = Unsafe.Add(ref codings, (int)(bits >> (64 - JpegHuffmanTable.CodingBits)));
			int length = (int)(coding & 0xFF);
			int high = (int)coding >> 16;
			if (high != 0)
			{
				bits <<= length;
				count -= length;
				k += (int)((coding >> 8) & 0xFF);
				if (k > 64)
				{
					throw new InvalidDataException("Invalid JPEG run length.");
				}

				last = k - 1;
				block[Unsafe.Add(ref order, last & 63)] = (short)high;
				continue;
			}

			int rs = (int)(coding >> 8);
			bits <<= length;
			count -= length;
			if (length == 0 || count < 16)
			{
				this.bits = bits;
				this.count = count;
				if (length == 0)
				{
					rs = this.DecodeHuffmanSlow(ac);
				}

				if (this.count < 16 && rs != 0)
				{
					this.Fill();
				}

				bits = this.bits;
				count = this.count;
			}

			int s = rs & 15;
			if (s == 0)
			{
				if (rs != 0xF0)
				{
					break;
				}

				k += 16;
				continue;
			}

			k += rs >> 4;
			if (k > 63)
			{
				throw new InvalidDataException("Invalid JPEG run length.");
			}

			int v = (int)(bits >> (64 - s));
			bits <<= s;
			count -= s;
			last = k;
			block[Unsafe.Add(ref order, k & 63)] = (short)(v < (1 << (s - 1)) ? v - (1 << s) + 1 : v);
			k++;
		}

		this.bits = bits;
		this.count = count;

		if (this.probing)
		{
			new Span<short>(block, 64).Clear();
			return;
		}

		WriteBlock(c, block, last == 0, by, bx);
		if (last == 0)
		{
			block[0] = 0;
		}
		else
		{
			ClearBlock(block);
		}
	}

	/// <summary>Zeroes the 64 coefficients of a block with inline stores (Mono calls a memset for a span clear).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void ClearBlock(short* block)
	{
#if NET
		if (SimdMath.UseVector128Basic)
		{
			for (int i = 0; i < 64; i += 8)
			{
				Vector128<short>.Zero.Store(block + i);
			}
		}
		else
#endif
		{
			ulong* words = (ulong*)block;
			for (int i = 0; i < 16; i++)
			{
				words[i] = 0;
			}
		}
	}

	/// <summary>
	/// Transforms one block of coefficients (natural order) into the plane of <paramref name="c"/> at its reduced size.
	/// </summary>
	/// <param name="c">The component.</param>
	/// <param name="block">The quantized coefficients.</param>
	/// <param name="dcOnly">Whether every AC coefficient is zero.</param>
	/// <param name="by">The block row.</param>
	/// <param name="bx">The block column.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void WriteBlock(JpegComponent c, short* block, bool dcOnly, int by, int bx)
	{
		int stride = c.PlaneStride;
		int bw = c.BlockWidth;
		int bh = c.BlockHeight;
		byte* output = (byte*)Unsafe.AsPointer(ref ArrayCompat.GetDataReference(c.Plane!)) + ((long)((by * bh) % c.PlaneRows) * stride) + (bx * bw);
		if (bw == 8 && bh == 8)
		{
			float* dq = (float*)Unsafe.AsPointer(ref ArrayCompat.GetDataReference(c.Dequantization!));
			if (dcOnly)
			{
				JpegIdct.TransformDcOnly(block[0], dq[0], output, stride);
			}
			else
			{
				JpegIdct.Transform(block, dq, output, stride);
			}

			return;
		}

		float* q = (float*)Unsafe.AsPointer(ref ArrayCompat.GetDataReference(c.Quantizers!));
		if (dcOnly || (bw == 1 && bh == 1))
		{
			JpegScaledIdct.Fill(JpegScaledIdct.DcValue(block[0], q[0]), output, stride, bw, bh);
		}
		else
		{
			JpegScaledIdct.Transform(block, q, output, stride, c.ScaleX, c.ScaleY);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void DecodeDcFirst(JpegComponent c, short* block)
	{
		int t = this.DecodeHuffman(c.DcTable!);
		int diff = t == 0 ? 0 : this.Receive(Math.Min(t, 16));
		int dc = c.DcPredictor + diff;
		c.DcPredictor = dc;
		block[0] = Saturate(dc << this.al);
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void DecodeAcFirst(JpegComponent c, short* block)
	{
		if (this.eobrun > 0)
		{
			this.eobrun--;
			return;
		}

		ReadOnlySpan<byte> zigzag = JpegTables.ZigZag;
		JpegHuffmanTable ac = c.AcTable!;
		byte[] fastLength = ac.FastLength;
		for (int k = this.ss; k <= this.se; k++)
		{
			if (this.count < 16)
			{
				this.Fill();
			}

			int index = (int)(this.bits >> (64 - JpegHuffmanTable.LookupBits));
			int fast = fastLength[index];
			if (fast != 0)
			{
				this.bits <<= fast;
				this.count -= fast;
				k += ac.FastRun[index];
				if (k > this.se)
				{
					throw new InvalidDataException("Invalid JPEG run length.");
				}

				block[k & 63] = Saturate(ac.FastValue[index] << this.al);
				continue;
			}

			int rs = this.DecodeHuffman(ac);
			int r = rs >> 4;
			int s = rs & 15;
			if (s == 0)
			{
				if (r < 15)
				{
					this.eobrun = (1 << r) - 1;
					if (r > 0)
					{
						this.eobrun += this.GetBits(r);
					}

					break;
				}

				k += 15;
				continue;
			}

			k += r;
			if (k > this.se)
			{
				throw new InvalidDataException("Invalid JPEG run length.");
			}

			block[k & 63] = Saturate(this.Receive(s) << this.al);
		}
	}

	/// <summary>AC successive approximation refinement (T.81 G.1.2.3), on a block stored in zig-zag order.</summary>
	/// <remarks>
	/// The positions of the coefficients that are already nonzero (each reads one correction bit when it is passed)
	/// are found with one vector comparison per block; the zero-history positions that the run lengths count are the
	/// clear bits of that mask. The bits are read in the order of T.81 G.1.2.3: the sign of the new coefficient, then
	/// the corrections of the nonzero coefficients passed, in increasing position.
	/// </remarks>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void DecodeAcRefine(JpegComponent c, short* block)
	{
		int p1 = 1 << this.al;
		int m1 = -1 << this.al;
		int k = this.ss;
		int se = this.se;
		ulong band = (ulong.MaxValue >> (63 - se)) & (ulong.MaxValue << this.ss);
		ulong nonzero = NonzeroMask(block) & band;
		if (this.eobrun == 0)
		{
			JpegHuffmanTable ac = c.AcTable!;
			while (k <= se)
			{
				int rs = this.DecodeHuffman(ac);
				int r = rs >> 4;
				int s = rs & 15;
				int value = 0;
				if (s == 0)
				{
					if (r < 15)
					{
						// EOBn: the rest of this band is refined by the end-of-band code below.
						this.eobrun = 1 << r;
						if (r > 0)
						{
							this.eobrun += this.GetBits(r);
						}

						break;
					}

					// ZRL: skip 16 zero-history coefficients (refining the nonzero ones on the way).
				}
				else
				{
					if (s != 1)
					{
						throw new InvalidDataException("Invalid JPEG refinement code.");
					}

					value = this.GetBit() != 0 ? p1 : m1;
				}

				// The target is the (r + 1)-th zero-history position from k; the nonzero coefficients before it are refined.
				ulong zeros = ~nonzero & band & (ulong.MaxValue << k);
				for (int i = 0; i < r && zeros != 0; i++)
				{
					zeros &= zeros - 1;
				}

				int target = zeros == 0 ? se + 1 : BitOperations.TrailingZeroCount(zeros);
				ulong passed = nonzero & (ulong.MaxValue << k) & (target > 63 ? ulong.MaxValue : ~(ulong.MaxValue << target));
				for (; passed != 0; passed &= passed - 1)
				{
					this.RefineCoefficient(block + BitOperations.TrailingZeroCount(passed), p1, m1);
				}

				if (target > se)
				{
					// The run went past the band (corrupt data): the band is done.
					k = se + 2;
					break;
				}

				if (value != 0)
				{
					block[target] = (short)value;
					nonzero |= 1UL << target;
				}

				k = target + 1;
			}
		}

		if (this.eobrun > 0)
		{
			if (k <= se)
			{
				for (ulong rest = nonzero & (ulong.MaxValue << k); rest != 0; rest &= rest - 1)
				{
					this.RefineCoefficient(block + BitOperations.TrailingZeroCount(rest), p1, m1);
				}
			}

			this.eobrun--;
		}
	}

	/// <summary>Returns a mask with bit i set when coefficient i of the block is nonzero.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static ulong NonzeroMask(short* block) => SimdMath.NonZeroMask64(block);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private void RefineCoefficient(short* coefficient, int p1, int m1)
	{
		if (this.GetBit() != 0 && (*coefficient & p1) == 0)
		{
			*coefficient = Saturate(*coefficient + (*coefficient >= 0 ? p1 : m1));
		}
	}
}
