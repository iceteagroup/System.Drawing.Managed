// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Video.Mp4;

/// <summary>
/// Compresses sound without loss as FLAC: the sound of an MP4 file where the system has no AAC encoder for it.
/// </summary>
/// <remarks>
/// Written from RFC 9639 (Free Lossless Audio Codec): the fixed predictors (9.2.5) with partitioned Rice codes (9.2.7), and for
/// stereo the best of the four channel assignments (9.1.3); and from "Encapsulation of FLAC in ISO Base Media File Format"
/// (version 0.0.4) for the sample entry 'fLaC' and the box 'dfLa'.
/// </remarks>
internal sealed class FlacEncoder : SoundEncoder
{
	private const int BlockLength = 4096;
	private const int MaxOrder = 4;
	private const int MaxPartitionOrder = 6;
	private const int MaxRice = 14;

	private readonly BitWriter bits = new();
	private readonly int[][] signals = { new int[BlockLength], new int[BlockLength], new int[BlockLength], new int[BlockLength] };
	private readonly Subframe[] subframes = { new Subframe(), new Subframe(), new Subframe(), new Subframe() };
	private uint frame;

	/// <summary>Initializes a new instance of the <see cref="FlacEncoder"/> class.</summary>
	/// <param name="sampleRate">The samples per second.</param>
	/// <param name="channels">The number of channels, 1 or 2.</param>
	public FlacEncoder(int sampleRate, int channels)
		: base(sampleRate, channels, BlockLength)
	{
	}

	/// <inheritdoc/>
	public override string EntryType => "fLaC";

	/// <inheritdoc/>
	public override void WriteConfiguration(BoxWriter box)
	{
		// One metadata block, STREAMINFO (RFC 9639, 8.2). The lengths of the frames and the checksum are not known: 0.
		box.Begin("dfLa", 0, 0);
		box.UInt32(0x80000000 | 34);
		box.UInt16(BlockLength);
		box.UInt16(BlockLength);
		box.Zeros(6);
		box.UInt64(((ulong)this.SampleRate << 44) | ((ulong)(this.Channels - 1) << 41) | (15ul << 36) | ((ulong)this.SamplesAdded & 0xFFFFFFFFF));
		box.Zeros(16);
		box.End();
	}

	/// <inheritdoc/>
	protected override void Encode(byte[] pcm, int count, Mp4File file)
	{
		int length = count / (2 * this.Channels);
		file.WriteSound(this.EncodeFrame(pcm, length), length);
	}

	/// <inheritdoc/>
	protected override void Finish(byte[] pcm, int count, Mp4File file)
	{
		if (count > 0)
		{
			this.Encode(pcm, count, file);
		}
	}

	private byte[] EncodeFrame(byte[] pcm, int length)
	{
		// Left, right, middle and side; or one channel.
		int[] left = this.signals[0], right = this.signals[1], middle = this.signals[2], side = this.signals[3];
		int assignment, first = 0, second = 1;
		if (this.Channels == 1)
		{
			for (int i = 0; i < length; i++)
			{
				left[i] = (short)(pcm[2 * i] | (pcm[(2 * i) + 1] << 8));
			}

			assignment = 0;
			this.subframes[0].Plan(left, length, 16);
		}
		else
		{
			for (int i = 0; i < length; i++)
			{
				int l = (short)(pcm[4 * i] | (pcm[(4 * i) + 1] << 8));
				int r = (short)(pcm[(4 * i) + 2] | (pcm[(4 * i) + 3] << 8));
				left[i] = l;
				right[i] = r;
				middle[i] = (l + r) >> 1;
				side[i] = l - r;
			}

			for (int i = 0; i < 4; i++)
			{
				this.subframes[i].Plan(this.signals[i], length, i == 3 ? 17 : 16);
			}

			// The channel assignments: 1 left and right, 8 left and side, 9 side and right, 10 middle and side.
			long l1 = this.subframes[0].Bits, r1 = this.subframes[1].Bits, m1 = this.subframes[2].Bits, s1 = this.subframes[3].Bits;
			long best = Math.Min(Math.Min(l1 + r1, l1 + s1), Math.Min(s1 + r1, m1 + s1));
			(assignment, first, second) = best == l1 + r1 ? (1, 0, 1) : best == l1 + s1 ? (8, 0, 3) : best == s1 + r1 ? (9, 3, 1) : (10, 2, 3);
		}

		BitWriter w = this.bits;
		w.Clear();

		// The frame header (9.1): blocks of one length, the sample rate of STREAMINFO, 16 bits a sample.
		w.Write(0xFFF8, 16);
		w.Write(length == BlockLength ? 0xCu : 0x7u, 4);
		w.Write(0, 4);
		w.Write((uint)assignment, 4);
		w.Write(0x8, 4);
		w.WriteCoded(this.frame++ & 0x7FFFFFFF);
		if (length != BlockLength)
		{
			w.Write((uint)length - 1, 16);
		}

		w.Write(w.Crc8(), 8);
		this.subframes[first].Write(w);
		if (this.Channels == 2)
		{
			this.subframes[second].Write(w);
		}

		w.Align();
		w.Write(w.Crc16(), 16);
		return w.ToArray();
	}

	/// <summary>One channel of a frame: the way it is coded in the fewest bits.</summary>
	private sealed class Subframe
	{
		private const int Constant = -2;
		private const int Verbatim = -1;

		private readonly int[] residual = new int[BlockLength];
		private readonly int[] rice = new int[1 << MaxPartitionOrder];
		private readonly int[] trial = new int[1 << MaxPartitionOrder];
		private int[] signal = Array.Empty<int>();
		private int length;
		private int depth;
		private int order;
		private int partitionOrder;

		public long Bits { get; private set; }

		public void Plan(int[] samples, int count, int bitsPerSample)
		{
			this.signal = samples;
			this.length = count;
			this.depth = bitsPerSample;
			bool same = true;
			for (int i = 1; i < count && same; i++)
			{
				same = samples[i] == samples[0];
			}

			if (same)
			{
				this.order = Constant;
				this.Bits = 8 + bitsPerSample;
				return;
			}

			this.order = BestOrder(samples, count);
			this.Predict();
			long best = long.MaxValue;
			for (int p = 0; p <= MaxPartitionOrder && count % (1 << p) == 0 && count >> p > this.order; p++)
			{
				long cost = this.Cost(p);
				if (cost < best)
				{
					best = cost;
					this.partitionOrder = p;
					Array.Copy(this.trial, this.rice, 1 << p);
				}
			}

			this.Bits = 8 + (this.order * bitsPerSample) + 6 + best;
			long verbatim = 8 + ((long)count * bitsPerSample);
			if (this.Bits >= verbatim)
			{
				this.order = Verbatim;
				this.Bits = verbatim;
			}
		}

		public void Write(BitWriter w)
		{
			if (this.order == Constant)
			{
				w.Write(0, 8);
				w.WriteSigned(this.signal[0], this.depth);
				return;
			}

			if (this.order == Verbatim)
			{
				w.Write(1 << 1, 8);
				for (int i = 0; i < this.length; i++)
				{
					w.WriteSigned(this.signal[i], this.depth);
				}

				return;
			}

			w.Write((uint)(8 + this.order) << 1, 8);
			for (int i = 0; i < this.order; i++)
			{
				w.WriteSigned(this.signal[i], this.depth);
			}

			w.Write(0, 2);
			w.Write((uint)this.partitionOrder, 4);
			int size = this.length >> this.partitionOrder;
			for (int p = 0; p < 1 << this.partitionOrder; p++)
			{
				int k = this.rice[p];
				w.Write((uint)k, 4);
				for (int i = p == 0 ? this.order : p * size; i < (p + 1) * size; i++)
				{
					uint folded = Fold(this.residual[i]);
					w.WriteZeros((int)(folded >> k));
					w.Write((1u << k) | (folded & ((1u << k) - 1)), k + 1);
				}
			}
		}

		private static uint Fold(int value) => (uint)((value << 1) ^ (value >> 31));

		/// <summary>The order of the fixed predictor with the smallest differences.</summary>
		private static int BestOrder(int[] s, int count)
		{
			if (count <= MaxOrder)
			{
				return 0;
			}

			long e0 = 0, e1 = 0, e2 = 0, e3 = 0, e4 = 0;
			for (int i = MaxOrder; i < count; i++)
			{
				int a = s[i], b = s[i - 1], c = s[i - 2], d = s[i - 3], e = s[i - 4];
				e0 += Math.Abs(a);
				e1 += Math.Abs(a - b);
				e2 += Math.Abs(a - (2 * b) + c);
				e3 += Math.Abs(a - (3 * b) + (3 * c) - d);
				e4 += Math.Abs(a - (4 * b) + (6 * c) - (4 * d) + e);
			}

			long best = Math.Min(e0, Math.Min(Math.Min(e1, e2), Math.Min(e3, e4)));
			return best == e0 ? 0 : best == e1 ? 1 : best == e2 ? 2 : best == e3 ? 3 : 4;
		}

		private void Predict()
		{
			int[] s = this.signal, r = this.residual;
			for (int i = this.order; i < this.length; i++)
			{
				r[i] = this.order switch
				{
					0 => s[i],
					1 => s[i] - s[i - 1],
					2 => s[i] - (2 * s[i - 1]) + s[i - 2],
					3 => s[i] - (3 * s[i - 1]) + (3 * s[i - 2]) - s[i - 3],
					_ => s[i] - (4 * s[i - 1]) + (6 * s[i - 2]) - (4 * s[i - 3]) + s[i - 4],
				};
			}
		}

		/// <summary>The bits of the residual in 2^p partitions, whose Rice parameters are left in <see cref="trial"/>.</summary>
		private long Cost(int p)
		{
			long total = 0;
			int size = this.length >> p;
			for (int part = 0; part < 1 << p; part++)
			{
				int from = part == 0 ? this.order : part * size, to = (part + 1) * size;
				long sum = 0;
				for (int i = from; i < to; i++)
				{
					sum += Fold(this.residual[i]);
				}

				int guess = 0;
				while (guess < MaxRice && ((long)(to - from) << (guess + 1)) <= sum)
				{
					guess++;
				}

				long best = long.MaxValue;
				for (int k = Math.Max(0, guess - 1); k <= Math.Min(MaxRice, guess + 1); k++)
				{
					long cost = (long)(to - from) * (k + 1);
					for (int i = from; i < to; i++)
					{
						cost += Fold(this.residual[i]) >> k;
					}

					if (cost < best)
					{
						best = cost;
						this.trial[part] = k;
					}
				}

				total += 4 + best;
			}

			return total;
		}
	}

	/// <summary>Writes bits, the highest first, and the checksums of a frame (RFC 9639, 9.1.8 and 9.3).</summary>
	private sealed class BitWriter
	{
		private static readonly ushort[] Table = MakeTable();
		private byte[] data = new byte[1 << 15];
		private int length;
		private ulong pending;
		private int pendingBits;

		public void Clear()
		{
			this.length = 0;
			this.pending = 0;
			this.pendingBits = 0;
		}

		public void Write(uint value, int count)
		{
			this.pending = (this.pending << count) | value;
			this.pendingBits += count;
			while (this.pendingBits >= 8)
			{
				this.pendingBits -= 8;
				if (this.length == this.data.Length)
				{
					Array.Resize(ref this.data, this.data.Length * 2);
				}

				this.data[this.length++] = (byte)(this.pending >> this.pendingBits);
			}
		}

		public void WriteSigned(int value, int count) => this.Write((uint)value & ((1u << count) - 1), count);

		public void WriteZeros(int count)
		{
			for (; count > 24; count -= 24)
			{
				this.Write(0, 24);
			}

			this.Write(0, count);
		}

		/// <summary>Writes a number of up to 31 bits in the way UTF-8 codes characters (RFC 9639, 9.1.5).</summary>
		public void WriteCoded(uint value)
		{
			if (value < 0x80)
			{
				this.Write(value, 8);
				return;
			}

			int more = 1;
			while (more < 5 && value >> ((more * 5) + 6) != 0)
			{
				more++;
			}

			this.Write(((0xFF00u >> (more + 1)) & 0xFF) | (value >> (6 * more)), 8);
			while (more-- > 0)
			{
				this.Write(0x80 | ((value >> (6 * more)) & 0x3F), 8);
			}
		}

		public void Align()
		{
			if (this.pendingBits > 0)
			{
				this.Write(0, 8 - this.pendingBits);
			}
		}

		public uint Crc8()
		{
			int crc = 0;
			for (int i = 0; i < this.length; i++)
			{
				crc ^= this.data[i];
				for (int bit = 0; bit < 8; bit++)
				{
					crc = (crc & 0x80) != 0 ? ((crc << 1) ^ 0x07) & 0xFF : crc << 1;
				}
			}

			return (uint)crc;
		}

		public uint Crc16()
		{
			int crc = 0;
			for (int i = 0; i < this.length; i++)
			{
				crc = ((crc << 8) & 0xFFFF) ^ Table[(crc >> 8) ^ this.data[i]];
			}

			return (uint)crc;
		}

		public byte[] ToArray() => this.data.AsSpan(0, this.length).ToArray();

		private static ushort[] MakeTable()
		{
			var table = new ushort[256];
			for (int i = 0; i < 256; i++)
			{
				int crc = i << 8;
				for (int bit = 0; bit < 8; bit++)
				{
					crc = (crc & 0x8000) != 0 ? (crc << 1) ^ 0x8005 : crc << 1;
				}

				table[i] = (ushort)crc;
			}

			return table;
		}
	}
}
