// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Jpeg;

namespace System.Drawing.Engine.Tests.Codecs.Jpeg;

/// <summary>
/// Builds JPEG streams for edge cases the production encoder does not write: progressive scan scripts (spectral
/// selection and successive approximation, T.81 G.1.2), any sampling factors, non-interleaved sequential scans, DNL,
/// Adobe APP14 segments, 4 components, restart intervals. Every scan uses one "universal" Huffman table holding all
/// 256 symbols (254 codes of 8 bits and 2 of 9 bits).
/// </summary>
internal sealed class JpegStreamBuilder
{
	public JpegStreamBuilder(int width, int height)
	{
		this.Width = width;
		this.Height = height;
		for (int i = 0; i < 4; i++)
		{
			this.Quantization[i] = new ushort[64];
			Array.Fill(this.Quantization[i], (ushort)1);
		}
	}

	public int Width { get; }

	public int Height { get; }

	public bool Progressive { get; set; }

	/// <summary>Gets or sets whether the frame header says 0 lines and a DNL segment follows the first scan.</summary>
	public bool UseDnl { get; set; }

	public int RestartInterval { get; set; }

	public bool Jfif { get; set; } = true;

	public int? AdobeTransform { get; set; }

	public List<Component> Components { get; } = new();

	public ushort[][] Quantization { get; } = new ushort[4][];

	public List<Scan> Scans { get; } = new();

	/// <summary>Adds a component whose samples (at component resolution) come from <paramref name="sample"/>.</summary>
	public JpegStreamBuilder Add(int id, int h, int v, int table, Func<int, int, int> sample)
	{
		this.Components.Add(new Component(id, h, v, table, sample));
		return this;
	}

	/// <summary>Adds a scan of the components at the given indexes.</summary>
	public JpegStreamBuilder AddScan(int ss, int se, int ah, int al, params int[] components)
	{
		this.Scans.Add(new Scan(components, ss, se, ah, al));
		return this;
	}

	/// <summary>Adds one interleaved sequential scan of all components.</summary>
	public JpegStreamBuilder AddSequentialScan()
	{
		return this.AddScan(0, 63, 0, 0, Enumerable.Range(0, this.Components.Count).ToArray());
	}

	/// <summary>A typical progressive script: DC with Al = 1, AC bands with Al = 2, then refinements down to 0.</summary>
	public JpegStreamBuilder AddProgressiveScript()
	{
		int n = this.Components.Count;
		this.AddScan(0, 0, 0, 1, Enumerable.Range(0, n).ToArray());
		for (int c = 0; c < n; c++)
		{
			this.AddScan(1, 5, 0, 2, c);
			this.AddScan(6, 63, 0, 2, c);
		}

		for (int c = 0; c < n; c++)
		{
			this.AddScan(1, 63, 2, 1, c);
		}

		this.AddScan(0, 0, 1, 0, Enumerable.Range(0, n).ToArray());
		for (int c = n - 1; c >= 0; c--)
		{
			this.AddScan(1, 63, 1, 0, c);
		}

		return this;
	}

	public byte[] Build()
	{
		int maxH = this.Components.Max(c => c.H);
		int maxV = this.Components.Max(c => c.V);
		int mcusX = (this.Width + (8 * maxH) - 1) / (8 * maxH);
		int mcusY = (this.Height + (8 * maxV) - 1) / (8 * maxV);
		foreach (Component c in this.Components)
		{
			c.Prepare(this.Width, this.Height, maxH, maxV, mcusX, mcusY, this.Quantization[c.Table]);
		}

		var o = new List<byte> { 0xFF, 0xD8 };
		if (this.Jfif)
		{
			Segment(o, 0xE0, new byte[] { (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 2, 0, 0, 1, 0, 1, 0, 0 });
		}

		if (this.AdobeTransform is int transform)
		{
			Segment(o, 0xEE, new byte[] { (byte)'A', (byte)'d', (byte)'o', (byte)'b', (byte)'e', 0, 100, 0, 0, 0, 0, (byte)transform });
		}

		ReadOnlySpan<byte> zigzag = JpegTables.ZigZag;
		foreach (int t in this.Components.Select(c => c.Table).Distinct())
		{
			var dqt = new List<byte> { (byte)(0x10 | t) };
			for (int k = 0; k < 64; k++)
			{
				dqt.Add((byte)(this.Quantization[t][zigzag[k]] >> 8));
				dqt.Add((byte)this.Quantization[t][zigzag[k]]);
			}

			Segment(o, 0xDB, dqt.ToArray());
		}

		var sof = new List<byte> { 8, (byte)(this.UseDnl ? 0 : this.Height >> 8), (byte)(this.UseDnl ? 0 : this.Height), (byte)(this.Width >> 8), (byte)this.Width, (byte)this.Components.Count };
		foreach (Component c in this.Components)
		{
			sof.AddRange(new[] { (byte)c.Id, (byte)((c.H << 4) | c.V), (byte)c.Table });
		}

		Segment(o, this.Progressive ? (byte)0xC2 : (byte)0xC1, sof.ToArray());

		var dht = new List<byte>();
		for (int tc = 0; tc < 2; tc++)
		{
			dht.Add((byte)(tc << 4));
			byte[] counts = new byte[16];
			counts[7] = 254;
			counts[8] = 2;
			dht.AddRange(counts);
			for (int s = 0; s < 256; s++)
			{
				dht.Add((byte)s);
			}
		}

		Segment(o, 0xC4, dht.ToArray());
		if (this.RestartInterval > 0)
		{
			Segment(o, 0xDD, new[] { (byte)(this.RestartInterval >> 8), (byte)this.RestartInterval });
		}

		bool first = true;
		foreach (Scan scan in this.Scans)
		{
			var sos = new List<byte> { (byte)scan.Components.Length };
			foreach (int index in scan.Components)
			{
				sos.Add((byte)this.Components[index].Id);
				sos.Add(0);
			}

			sos.AddRange(new[] { (byte)scan.Ss, (byte)scan.Se, (byte)((scan.Ah << 4) | scan.Al) });
			Segment(o, 0xDA, sos.ToArray());
			o.AddRange(this.EncodeScan(scan, mcusX, mcusY));
			if (first && this.UseDnl)
			{
				Segment(o, 0xDC, new[] { (byte)(this.Height >> 8), (byte)this.Height });
			}

			first = false;
		}

		o.Add(0xFF);
		o.Add(0xD9);
		return o.ToArray();
	}

	private static void Segment(List<byte> o, byte marker, byte[] payload)
	{
		o.Add(0xFF);
		o.Add(marker);
		o.Add((byte)((payload.Length + 2) >> 8));
		o.Add((byte)(payload.Length + 2));
		o.AddRange(payload);
	}

	private byte[] EncodeScan(Scan scan, int mcusX, int mcusY)
	{
		var w = new ScanWriter();
		Component[] comps = scan.Components.Select(i => this.Components[i]).ToArray();
		foreach (Component c in comps)
		{
			c.Predictor = 0;
		}

		bool single = comps.Length == 1;
		int perLine = single ? comps[0].UsedBlocksPerLine : mcusX;
		int total = single ? comps[0].UsedBlocksPerLine * comps[0].UsedBlockRows : mcusX * mcusY;
		int restarts = 0;
		for (int mcu = 0; mcu < total; mcu++)
		{
			if (this.RestartInterval > 0 && mcu > 0 && mcu % this.RestartInterval == 0)
			{
				w.FlushEob();
				w.Pad();
				w.Marker((byte)(0xD0 + (restarts++ & 7)));
				foreach (Component c in comps)
				{
					c.Predictor = 0;
				}
			}

			int my = mcu / perLine;
			int mx = mcu % perLine;
			if (single)
			{
				this.EncodeBlock(w, scan, comps[0], comps[0].Block(my, mx));
			}
			else
			{
				foreach (Component c in comps)
				{
					for (int v = 0; v < c.V; v++)
					{
						for (int h = 0; h < c.H; h++)
						{
							this.EncodeBlock(w, scan, c, c.Block((my * c.V) + v, (mx * c.H) + h));
						}
					}
				}
			}
		}

		w.FlushEob();
		w.Pad();
		return w.ToArray();
	}

	private void EncodeBlock(ScanWriter w, Scan scan, Component c, Span<short> block)
	{
		ReadOnlySpan<byte> zz = JpegTables.ZigZag;
		if (!this.Progressive)
		{
			int diff = block[0] - c.Predictor;
			c.Predictor = block[0];
			w.Symbol(Category(diff));
			w.Value(diff);
			int run = 0;
			for (int k = 1; k < 64; k++)
			{
				int value = block[zz[k]];
				if (value == 0)
				{
					run++;
					continue;
				}

				for (; run > 15; run -= 16)
				{
					w.Symbol(0xF0);
				}

				w.Symbol((run << 4) | Category(value));
				w.Value(value);
				run = 0;
			}

			if (run > 0)
			{
				w.Symbol(0);
			}

			return;
		}

		if (scan.Ss == 0)
		{
			if (scan.Ah == 0)
			{
				int value = block[0] >> scan.Al;
				int diff = value - c.Predictor;
				c.Predictor = value;
				w.Symbol(Category(diff));
				w.Value(diff);
			}
			else
			{
				w.Bit((block[0] >> scan.Al) & 1);
			}

			return;
		}

		if (scan.Ah == 0)
		{
			int run = 0;
			for (int k = scan.Ss; k <= scan.Se; k++)
			{
				int raw = block[zz[k]];
				int value = raw < 0 ? -(-raw >> scan.Al) : raw >> scan.Al;
				if (value == 0)
				{
					run++;
					continue;
				}

				w.FlushEob();
				for (; run > 15; run -= 16)
				{
					w.Symbol(0xF0);
				}

				w.Symbol((run << 4) | Category(value));
				w.Value(value);
				run = 0;
			}

			if (run > 0)
			{
				w.AddEob(null);
			}

			return;
		}

		// AC refinement (G.1.2.3): see the decoder's walk; correction bits follow the symbol whose walk passes them.
		{
			var pendingZrl = new List<List<int>>();
			var correction = new List<int>();
			int run = 0;
			for (int k = scan.Ss; k <= scan.Se; k++)
			{
				int magnitude = Math.Abs((int)block[zz[k]]) >> scan.Al;
				if (magnitude == 0)
				{
					run++;
					if (run == 16)
					{
						pendingZrl.Add(correction);
						correction = new List<int>();
						run = 0;
					}

					continue;
				}

				if (magnitude > 1)
				{
					correction.Add(magnitude & 1);
					continue;
				}

				w.FlushEob();
				foreach (List<int> bits in pendingZrl)
				{
					w.Symbol(0xF0);
					foreach (int b in bits)
					{
						w.Bit(b);
					}
				}

				pendingZrl.Clear();
				w.Symbol((run << 4) | 1);
				w.Bit(block[zz[k]] > 0 ? 1 : 0);
				foreach (int b in correction)
				{
					w.Bit(b);
				}

				correction.Clear();
				run = 0;
			}

			if (run > 0 || correction.Count > 0 || pendingZrl.Count > 0)
			{
				var all = new List<int>();
				foreach (List<int> bits in pendingZrl)
				{
					all.AddRange(bits);
				}

				all.AddRange(correction);
				w.AddEob(all);
			}
		}
	}

	internal static int Category(int value)
	{
		int m = Math.Abs(value);
		int s = 0;
		while (m > 0)
		{
			s++;
			m >>= 1;
		}

		return s;
	}

	internal sealed record Scan(int[] Components, int Ss, int Se, int Ah, int Al);

	internal sealed class Component
	{
		private readonly Func<int, int, int> sample;
		private short[] coefficients = Array.Empty<short>();
		private int blocksPerLine;

		public Component(int id, int h, int v, int table, Func<int, int, int> sample)
		{
			this.Id = id;
			this.H = h;
			this.V = v;
			this.Table = table;
			this.sample = sample;
		}

		public int Id { get; }

		public int H { get; }

		public int V { get; }

		public int Table { get; }

		public int UsedBlocksPerLine { get; private set; }

		public int UsedBlockRows { get; private set; }

		public int Predictor { get; set; }

		public Span<short> Block(int by, int bx) => this.coefficients.AsSpan(((by * this.blocksPerLine) + bx) * 64, 64);

		public void Prepare(int width, int height, int maxH, int maxV, int mcusX, int mcusY, ushort[] quantization)
		{
			int cw = ((width * this.H) + maxH - 1) / maxH;
			int ch = ((height * this.V) + maxV - 1) / maxV;
			this.UsedBlocksPerLine = (cw + 7) / 8;
			this.UsedBlockRows = (ch + 7) / 8;
			this.blocksPerLine = mcusX * this.H;
			int rows = mcusY * this.V;
			this.coefficients = new short[this.blocksPerLine * rows * 64];
			float[] input = new float[64];
			float[] output = new float[64];
			for (int by = 0; by < rows; by++)
			{
				for (int bx = 0; bx < this.blocksPerLine; bx++)
				{
					for (int i = 0; i < 64; i++)
					{
						int x = Math.Min((bx * 8) + (i & 7), cw - 1);
						int y = Math.Min((by * 8) + (i >> 3), ch - 1);
						input[i] = this.sample(x, y) - 128f;
					}

					JpegForwardDct.Transform(input, output);
					Span<short> block = this.Block(by, bx);
					for (int i = 0; i < 64; i++)
					{
						block[i] = (short)Math.Round(output[i] / quantization[i], MidpointRounding.AwayFromZero);
					}
				}
			}
		}
	}

	private sealed class ScanWriter
	{
		private readonly List<byte> bytes = new();
		private readonly List<int> eobCorrection = new();
		private int eobRun;
		private ulong buffer;
		private int count;

		public void Symbol(int symbol)
		{
			// Universal table: symbols 0..253 are 8-bit codes 0..253, 254 and 255 are 9-bit codes 508 and 509.
			if (symbol < 254)
			{
				this.Bits(symbol, 8);
			}
			else
			{
				this.Bits(508 + (symbol - 254), 9);
			}
		}

		public void Value(int value)
		{
			int size = Category(value);
			if (size > 0)
			{
				this.Bits((value < 0 ? value - 1 : value) & ((1 << size) - 1), size);
			}
		}

		public void Bit(int bit) => this.Bits(bit, 1);

		public void AddEob(List<int>? correction)
		{
			this.eobRun++;
			if (correction is not null)
			{
				this.eobCorrection.AddRange(correction);
			}

			if (this.eobRun == 0x7FFF)
			{
				this.FlushEob();
			}
		}

		public void FlushEob()
		{
			if (this.eobRun == 0)
			{
				return;
			}

			int r = 0;
			while ((this.eobRun >> (r + 1)) > 0)
			{
				r++;
			}

			this.Symbol(r << 4);
			if (r > 0)
			{
				this.Bits(this.eobRun - (1 << r), r);
			}

			foreach (int b in this.eobCorrection)
			{
				this.Bit(b);
			}

			this.eobCorrection.Clear();
			this.eobRun = 0;
		}

		public void Pad()
		{
			int pad = (8 - (this.count & 7)) & 7;
			this.Bits((1 << pad) - 1, pad);
		}

		public void Marker(byte marker)
		{
			this.bytes.Add(0xFF);
			this.bytes.Add(marker);
		}

		public byte[] ToArray() => this.bytes.ToArray();

		private void Bits(int value, int size)
		{
			this.buffer = (this.buffer << size) | (uint)value;
			this.count += size;
			while (this.count >= 8)
			{
				byte b = (byte)(this.buffer >> (this.count - 8));
				this.count -= 8;
				this.bytes.Add(b);
				if (b == 0xFF)
				{
					this.bytes.Add(0);
				}
			}
		}
	}
}
