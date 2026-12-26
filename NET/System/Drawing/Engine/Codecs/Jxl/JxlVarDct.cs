// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.Drawing.Engine.Pixels;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>
/// Reads the color channels of a VarDCT frame, which are coefficients of blocks of many sizes (ISO/IEC 18181-1, annexes C
/// and I).
/// </summary>
internal sealed unsafe class JxlVarDct
{
	private const int BlockSize = 8;
	private const int TileShift = 3;
	private const int GroupBlocks = 32;
	private const int NonZeroBuckets = 37;
	private const int DensityContexts = 458;

	/// <summary>Marks the blocks that aren't the first one of a larger block.</summary>
	private const byte Covered = 0xFF;

	/// <summary>Marks the blocks that weren't read.</summary>
	private const byte Unknown = 0xFE;

	private static readonly byte[] DefaultContextMap =
	{
		0, 1, 2, 2, 3, 3, 4, 5, 6, 6, 6, 6, 6,
		7, 8, 9, 9, 10, 11, 12, 13, 14, 14, 14, 14, 14,
		7, 8, 9, 9, 10, 11, 12, 13, 14, 14, 14, 14, 14,
	};

	/// <summary>The part of the context that depends on the position of the coefficient.</summary>
	private static readonly ushort[] PositionContexts = CreatePositionContexts();

	/// <summary>The part of the context that depends on the number of coefficients left that aren't zero.</summary>
	private static readonly ushort[] CountContexts = CreateCountContexts();

	private readonly JxlFrameHeader header;
	private readonly int bitDepth;
	private readonly float[] quantBiases;
	private readonly float inverseGlobalScale;
	private readonly float[] lfSteps = new float[3];
	private readonly int[][] lfThresholds = { Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>() };
	private readonly int[] quantThresholds = Array.Empty<int>();
	private readonly byte[] contextMap = DefaultContextMap;
	private readonly int contextCount = 15;
	private readonly int lfContextCount = 1;
	private readonly float colorFactor = 84f;
	private readonly float baseX;
	private readonly float baseB;
	private readonly float lfYToX;
	private readonly float lfYToB;
	private readonly float xScale;
	private readonly float bScale;
	private readonly byte[] kinds;
	private readonly ushort[] quants;
	private readonly byte[] lfContexts;
	private readonly int tileColumns;
	private readonly sbyte[] yToX;
	private readonly sbyte[] yToB;
	private JxlPlane[] lf;
	private JxlQuantTables tables = new();
	private Pass[] passes = Array.Empty<Pass>();
	private int histograms;

	/// <summary>Reads the global data of the frame.</summary>
	/// <param name="reader">The reader.</param>
	/// <param name="image">The image headers.</param>
	/// <param name="header">The frame header.</param>
	/// <param name="lfQuantization">The quantization of the low frequencies.</param>
	/// <param name="lfFrame">The planes of the frame with the low frequencies; null if they are in this one.</param>
	public JxlVarDct(JxlBitReader reader, JxlImageHeader image, JxlFrameHeader header, float[] lfQuantization, JxlPlane[]? lfFrame)
	{
		this.header = header;
		this.bitDepth = image.BitDepth.Bits;
		this.quantBiases = image.QuantBiases;
		uint globalScale = reader.ReadU32(1, 11, 2049, 11, 4097, 12, 8193, 16);
		uint lfScale = reader.ReadU32(16, 0, 1, 5, 1, 8, 1, 16);
		this.inverseGlobalScale = 65536f / globalScale;
		for (int c = 0; c < 3; c++)
		{
			this.lfSteps[c] = this.inverseGlobalScale / lfScale * lfQuantization[c];
		}

		if (!reader.ReadBool())
		{
			for (int i = 0; i < 3; i++)
			{
				this.lfThresholds[i] = new int[reader.ReadBits(4)];
				for (int j = 0; j < this.lfThresholds[i].Length; j++)
				{
					this.lfThresholds[i][j] = JxlSymbolReader.UnpackSigned(reader.ReadU32(0, 4, 16, 8, 272, 16, 65808, 32));
				}

				this.lfContextCount *= this.lfThresholds[i].Length + 1;
			}

			this.quantThresholds = new int[reader.ReadBits(4)];
			for (int i = 0; i < this.quantThresholds.Length; i++)
			{
				this.quantThresholds[i] = (int)reader.ReadU32(0, 2, 4, 3, 12, 5, 44, 8) + 1;
			}

			int count = this.lfContextCount * (this.quantThresholds.Length + 1);
			if (count > 64)
			{
				throw new InvalidDataException("The block contexts of a JPEG XL frame are invalid.");
			}

			this.contextMap = new byte[3 * JxlBlockKind.OrderCount * count];
			this.contextCount = JxlEntropyCode.ReadContextMap(reader, this.contextMap);
			if (this.contextCount > 16)
			{
				throw new InvalidDataException("The block contexts of a JPEG XL frame are invalid.");
			}
		}

		this.baseB = header.ColorTransform == JxlColorTransform.Xyb ? 1f : 0f;
		if (!reader.ReadBool())
		{
			this.colorFactor = reader.ReadU32(84, 0, 256, 0, 2, 8, 258, 16);
			this.baseX = reader.ReadF16();
			this.baseB = reader.ReadF16();
			if (!(Math.Abs(this.baseX) <= 4 && Math.Abs(this.baseB) <= 4))
			{
				throw new InvalidDataException("The color correlation of a JPEG XL frame is invalid.");
			}

			this.lfYToX = ((int)reader.ReadBits(8) - 128) / this.colorFactor;
			this.lfYToB = ((int)reader.ReadBits(8) - 128) / this.colorFactor;
		}

		this.lfYToX += this.baseX;
		this.lfYToB += this.baseB;
		this.xScale = (float)Math.Pow(0.8, header.XQuantScale - 2);
		this.bScale = (float)Math.Pow(0.8, header.BQuantScale - 2);

		int blocks = checked(header.BlockWidth * header.BlockHeight);
		this.kinds = new byte[blocks];
		this.kinds.AsSpan().Fill(Unknown);
		this.quants = new ushort[blocks];
		this.lfContexts = new byte[blocks];
		this.tileColumns = (header.BlockWidth + 7) >> TileShift;
		this.yToX = new sbyte[this.tileColumns * ((header.BlockHeight + 7) >> TileShift)];
		this.yToB = new sbyte[this.yToX.Length];
		this.InverseSigmas = header.EpfIterations > 0 ? new float[blocks] : null;
		if (header.UsesLfFrame)
		{
			if (lfFrame == null || lfFrame[0].Width < header.BlockWidth || lfFrame[0].Height < header.BlockHeight)
			{
				throw new InvalidDataException("The low frequencies of a JPEG XL frame are missing.");
			}

			this.lf = lfFrame;
		}
		else
		{
			this.lf = new JxlPlane[3];
			for (int c = 0; c < 3; c++)
			{
				this.lf[c] = new JxlPlane(header.BlockWidth >> header.HShift[c], header.BlockHeight >> header.VShift[c]);
			}
		}
	}

	/// <summary>Gets the share of Y in X in the whole frame.</summary>
	public float YToX => this.baseX;

	/// <summary>Gets the share of Y in B in the whole frame.</summary>
	public float YToB => this.baseB;

	/// <summary>Gets the inverse strength of the edge preserving filter for each block; null without the filter.</summary>
	public float[]? InverseSigmas { get; }

	/// <summary>Reads the low frequencies of a group.</summary>
	/// <param name="reader">The reader.</param>
	/// <param name="group">The index of the low frequency group.</param>
	/// <param name="globalTree">The tree of the frame for modular images.</param>
	public void ReadLowFrequencies(JxlBitReader reader, int group, JxlModularTree? globalTree)
	{
		if (this.header.UsesLfFrame)
		{
			return;
		}

		Rectangle area = this.GetLfGroup(group);
		float scale = 1f / (1 << (int)reader.ReadBits(2));
		JxlChannel[] channels = new JxlChannel[3];
		for (int i = 0; i < 3; i++)
		{
			int c = i < 2 ? i ^ 1 : i;
			channels[i] = new JxlChannel(area.Width >> this.header.HShift[c], area.Height >> this.header.VShift[c]);
		}

		JxlModularImage image = new(this.bitDepth, channels);
		image.Read(reader, 1 + group, globalTree);
		if (this.header.IsSubsampled)
		{
			for (int c = 0; c < 3; c++)
			{
				JxlChannel channel = image.Channels[c < 2 ? c ^ 1 : c];
				for (int y = 0; y < channel.Height; y++)
				{
					Span<float> target = this.lf[c].Row((area.Y >> this.header.VShift[c]) + y).Slice(area.X >> this.header.HShift[c]);
					for (int x = 0; x < channel.Width; x++)
					{
						target[x] = channel.Samples[(y * channel.Width) + x] * (this.lfSteps[c] * scale);
					}
				}
			}
		}
		else
		{
			this.DequantizeLowFrequencies(image, area, scale);
		}

		if (this.lfContextCount > 1)
		{
			this.SetLowFrequencyContexts(image, area);
		}
	}

	/// <summary>Reads the kinds and quantization of the blocks of a group.</summary>
	/// <param name="reader">The reader.</param>
	/// <param name="group">The index of the low frequency group.</param>
	/// <param name="globalTree">The tree of the frame for modular images.</param>
	public void ReadBlocks(JxlBitReader reader, int group, JxlModularTree? globalTree)
	{
		Rectangle area = this.GetLfGroup(group);
		int count = (int)reader.ReadBits(JxlEntropyCode.CeilLog2((uint)(area.Width * area.Height))) + 1;
		int tileWidth = (area.Width + 7) >> TileShift;
		int tileHeight = (area.Height + 7) >> TileShift;
		JxlModularImage image = new(
			this.bitDepth,
			new JxlChannel(tileWidth, tileHeight, 3, 3),
			new JxlChannel(tileWidth, tileHeight, 3, 3),
			new JxlChannel(count, 2),
			new JxlChannel(area.Width, area.Height));
		image.Read(reader, 1 + (2 * this.header.LfGroupCount) + group, globalTree);
		for (int y = 0; y < tileHeight; y++)
		{
			int target = (((area.Y >> TileShift) + y) * this.tileColumns) + (area.X >> TileShift);
			for (int x = 0; x < tileWidth; x++)
			{
				this.yToX[target + x] = ClampToSByte(image.Channels[0].Samples[(y * tileWidth) + x]);
				this.yToB[target + x] = ClampToSByte(image.Channels[1].Samples[(y * tileWidth) + x]);
			}
		}

		int[] sharpness = image.Channels[3].Samples;
		foreach (int value in sharpness)
		{
			if ((uint)value >= (uint)this.header.EpfSharpness.Length)
			{
				throw Invalid();
			}
		}

		int[] blocks = image.Channels[2].Samples;
		int next = 0;
		for (int y = 0; y < area.Height; y++)
		{
			for (int x = 0; x < area.Width; x++)
			{
				if (this.kinds[((area.Y + y) * this.header.BlockWidth) + area.X + x] == Unknown)
				{
					if (next >= count)
					{
						throw Invalid();
					}

					this.AddBlock(area, x, y, blocks[next], blocks[count + next], sharpness);
					next++;
				}
			}
		}
	}

	/// <summary>Smooths the low frequencies, once all groups with them were read.</summary>
	public void SmoothLowFrequencies()
	{
		if (!this.header.SmoothsLf || this.header.BlockWidth <= 2 || this.header.BlockHeight <= 2)
		{
			return;
		}

		if (!this.header.IsSubsampled)
		{
			this.lf = Smooth(this.lf, this.lfSteps);
			return;
		}

		for (int c = 0; c < 3; c++)
		{
			if (this.lf[c].Width > 2 && this.lf[c].Height > 2)
			{
				this.lf[c] = Smooth(new[] { this.lf[c] }, new[] { this.lfSteps[c] })[0];
			}
		}
	}

	/// <summary>Reads the global data of the high frequencies.</summary>
	/// <param name="reader">The reader.</param>
	/// <param name="globalTree">The tree of the frame for modular images.</param>
	public void ReadHighFrequencyGlobal(JxlBitReader reader, JxlModularTree? globalTree)
	{
		this.tables = JxlQuantTables.Read(reader, globalTree, 1 + (3 * this.header.LfGroupCount));
		int usedKinds = 0;
		foreach (byte kind in this.kinds)
		{
			if (kind != Covered)
			{
				usedKinds |= 1 << kind;
			}
		}

		int usedOrders = 0;
		for (int i = 0; i < JxlBlockKind.All.Length; i++)
		{
			if ((usedKinds & (1 << i)) != 0)
			{
				usedOrders |= 1 << JxlBlockKind.All[i].Order;

				// The groups use the tables at the same time, so they are created here.
				this.tables.Get(JxlBlockKind.All[i].QuantTable);
			}
		}

		this.histograms = (int)reader.ReadBits(JxlEntropyCode.CeilLog2((uint)this.header.GroupCount)) + 1;
		if (this.histograms > this.header.GroupCount)
		{
			throw Invalid();
		}

		this.passes = new Pass[this.header.PassCount];
		for (int i = 0; i < this.passes.Length; i++)
		{
			ushort[]?[] orders = JxlCoefficientOrder.Read(reader, usedOrders);
			this.passes[i] = new Pass(orders, JxlEntropyCode.Read(reader, checked(this.histograms * this.contextCount * (NonZeroBuckets + DensityContexts))));
		}
	}

	/// <summary>Creates the memory to decode groups with.</summary>
	/// <returns>The memory, for one thread at a time.</returns>
	public GroupDecoder CreateGroupDecoder() => new(this);

	private static InvalidDataException Invalid() => new("A JPEG XL frame has invalid blocks.");

	private static sbyte ClampToSByte(int value) => (sbyte)Math.Max(sbyte.MinValue, Math.Min(sbyte.MaxValue, value));

	private static ushort[] CreatePositionContexts()
	{
		ushort[] contexts = new ushort[64];
		for (int i = 1; i < 64; i++)
		{
			contexts[i] = (ushort)(2 * (i < 16 ? i - 1 : i < 32 ? 15 + ((i - 16) / 2) : 23 + ((i - 32) / 4)));
		}

		return contexts;
	}

	private static ushort[] CreateCountContexts()
	{
		ushort[] contexts = new ushort[64];
		for (int i = 1; i < 64; i++)
		{
			contexts[i] = (ushort)(2 * i switch
			{
				1 => 0,
				2 => 31,
				< 5 => 62,
				< 9 => 93,
				< 13 => 123,
				< 21 => 152,
				< 33 => 180,
				_ => 206,
			});
		}

		return contexts;
	}

	private static JxlPlane[] Smooth(JxlPlane[] planes, float[] steps)
	{
		int width = planes[0].Width;
		int height = planes[0].Height;
		JxlPlane[] result = Array.ConvertAll(planes, plane => plane.Clone());
		ParallelRows.For(1, height - 1, width * 4L * planes.Length, y =>
		{
			const float SideWeight = 0.20345139757231578f;
			const float CornerWeight = 0.0334829185968739f;
			const float CenterWeight = 1f - (4f * (SideWeight + CornerWeight));
			Span<Vector<float>> centers = stackalloc Vector<float>[3];
			Span<Vector<float>> changes = stackalloc Vector<float>[3];
			for (int x = 1; x < width - 1; x += Vector<float>.Count)
			{
				Vector<float> gap = new(0.5f);
				for (int c = 0; c < planes.Length; c++)
				{
					JxlPlane plane = planes[c];
					fixed (float* samples = plane.Samples)
					{
						float* row = samples + plane.Start(y) + x;
						float* above = row - plane.Stride;
						float* below = row + plane.Stride;
						Vector<float> center = JxlPlane.Load(row);
						Vector<float> corners = JxlPlane.Load(above - 1) + JxlPlane.Load(above + 1) + (JxlPlane.Load(below - 1) + JxlPlane.Load(below + 1));
						Vector<float> sides = JxlPlane.Load(row - 1) + JxlPlane.Load(row + 1) + (JxlPlane.Load(above) + JxlPlane.Load(below));
						Vector<float> change = (corners * CornerWeight) + (sides * SideWeight) + (center * CenterWeight) - center;
						gap = Vector.Max(gap, Vector.Abs(change / new Vector<float>(steps[c])));
						centers[c] = center;
						changes[c] = change;
					}
				}

				Vector<float> factor = Vector.Max(Vector<float>.Zero, new Vector<float>(3f) - (gap * 4f));
				for (int c = 0; c < planes.Length; c++)
				{
					fixed (float* samples = result[c].Samples)
					{
						JxlPlane.Store(samples + result[c].Start(y) + x, centers[c] + (changes[c] * factor));
					}
				}
			}

			for (int c = 0; c < planes.Length; c++)
			{
				result[c].Row(y)[width - 1] = planes[c].Row(y)[width - 1];
			}
		});
		return result;
	}

	private Rectangle GetLfGroup(int group)
	{
		int size = this.header.GroupSize;
		int x = (group % this.header.LfGroupColumns) * size;
		int y = (group / this.header.LfGroupColumns) * size;
		return new Rectangle(x, y, Math.Min(size, this.header.BlockWidth - x), Math.Min(size, this.header.BlockHeight - y));
	}

	private void DequantizeLowFrequencies(JxlModularImage image, Rectangle area, float scale)
	{
		int[] sourceY = image.Channels[0].Samples;
		int[] sourceX = image.Channels[1].Samples;
		int[] sourceB = image.Channels[2].Samples;
		float stepX = this.lfSteps[0] * scale;
		float stepY = this.lfSteps[1] * scale;
		float stepB = this.lfSteps[2] * scale;
		for (int row = 0; row < area.Height; row++)
		{
			Span<float> targetX = this.lf[0].Row(area.Y + row).Slice(area.X, area.Width);
			Span<float> targetY = this.lf[1].Row(area.Y + row).Slice(area.X, area.Width);
			Span<float> targetB = this.lf[2].Row(area.Y + row).Slice(area.X, area.Width);
			int source = row * area.Width;
			for (int i = 0; i < area.Width; i++)
			{
				float y = sourceY[source + i] * stepY;
				targetY[i] = y;
				targetX[i] = (sourceX[source + i] * stepX) + (y * this.lfYToX);
				targetB[i] = (sourceB[source + i] * stepB) + (y * this.lfYToB);
			}
		}
	}

	private void SetLowFrequencyContexts(JxlModularImage image, Rectangle area)
	{
		for (int y = 0; y < area.Height; y++)
		{
			for (int x = 0; x < area.Width; x++)
			{
				int context = GetBucket(0, x, y);
				context = (context * (this.lfThresholds[2].Length + 1)) + GetBucket(2, x, y);
				context = (context * (this.lfThresholds[1].Length + 1)) + GetBucket(1, x, y);
				this.lfContexts[((area.Y + y) * this.header.BlockWidth) + area.X + x] = (byte)context;
			}
		}

		int GetBucket(int c, int x, int y)
		{
			JxlChannel channel = image.Channels[c < 2 ? c ^ 1 : c];
			int value = channel.Samples[((y >> this.header.VShift[c]) * channel.Width) + (x >> this.header.HShift[c])];
			int bucket = 0;
			foreach (int threshold in this.lfThresholds[c])
			{
				bucket += value > threshold ? 1 : 0;
			}

			return bucket;
		}
	}

	private void AddBlock(Rectangle area, int x, int y, int kind, int quant, int[] sharpness)
	{
		if ((uint)kind >= (uint)JxlBlockKind.All.Length)
		{
			throw Invalid();
		}

		ref readonly JxlBlockKind block = ref JxlBlockKind.All[kind];
		int right = x + block.Columns;
		int bottom = y + block.Rows;
		if (right > Math.Min(area.Width, (x | (GroupBlocks - 1)) + 1)
			|| bottom > Math.Min(area.Height, (y | (GroupBlocks - 1)) + 1)
			|| (this.header.IsSubsampled && block.Columns * block.Rows != 1))
		{
			throw Invalid();
		}

		quant = 1 + Math.Max(0, Math.Min(255, quant));
		int stride = this.header.BlockWidth;
		int start = ((area.Y + y) * stride) + area.X + x;
		float sigma = this.header.EpfQuantScale * this.inverseGlobalScale / (quant * JxlEdgePreservingFilter.InverseSigmaNumerator);
		for (int row = 0; row < block.Rows; row++)
		{
			for (int column = 0; column < block.Columns; column++)
			{
				int target = start + (row * stride) + column;
				if (this.kinds[target] != Unknown)
				{
					throw Invalid();
				}

				this.kinds[target] = Covered;
				if (this.InverseSigmas != null)
				{
					float strength = this.header.EpfSharpness[sharpness[((y + row) * area.Width) + x + column]];
					this.InverseSigmas[target] = 1f / Math.Min(-1e-4f, sigma * strength);
				}
			}
		}

		this.kinds[start] = (byte)kind;
		this.quants[start] = (ushort)quant;
	}

	/// <summary>The entropy code of a pass.</summary>
	/// <param name="Orders">The orders of the coefficients.</param>
	/// <param name="Code">The entropy code.</param>
	private sealed record Pass(ushort[]?[] Orders, JxlEntropyCode Code);

	/// <summary>Decodes groups, one at a time.</summary>
	internal sealed class GroupDecoder
	{
		private readonly JxlVarDct frame;
		private readonly JxlInverseTransform transform = new();
		private readonly byte[] nonZeroCounts;
		private readonly JxlSymbolReader[] symbols;
		private readonly int[] contextOffsets;
		private readonly bool[] hasHighFrequencies = new bool[3];
		private int[] quantized = Array.Empty<int>();
		private float[] coefficients = Array.Empty<float>();

		/// <summary>Initializes a new instance of the <see cref="GroupDecoder"/> class.</summary>
		/// <param name="frame">The frame.</param>
		public GroupDecoder(JxlVarDct frame)
		{
			this.frame = frame;
			this.nonZeroCounts = new byte[frame.passes.Length * 3 * GroupBlocks * GroupBlocks];
			this.symbols = new JxlSymbolReader[frame.passes.Length];
			this.contextOffsets = new int[frame.passes.Length];
		}

		/// <summary>Decodes a group.</summary>
		/// <param name="readers">The readers of the passes.</param>
		/// <param name="group">The index of the group.</param>
		/// <param name="planes">The color planes to write to.</param>
		public void Decode(JxlBitReader[] readers, int group, JxlPlane[] planes)
		{
			JxlFrameHeader header = this.frame.header;
			int contexts = this.frame.contextCount * (NonZeroBuckets + DensityContexts);
			for (int pass = 0; pass < readers.Length; pass++)
			{
				int histogram = (int)readers[pass].ReadBits(JxlEntropyCode.CeilLog2((uint)this.frame.histograms));
				if (histogram >= this.frame.histograms)
				{
					throw Invalid();
				}

				this.contextOffsets[pass] = histogram * contexts;
				this.symbols[pass] = new JxlSymbolReader(this.frame.passes[pass].Code, readers[pass]);
			}

			int left = (group % header.GroupColumns) * GroupBlocks;
			int top = (group / header.GroupColumns) * GroupBlocks;
			int right = Math.Min(left + GroupBlocks, header.BlockWidth);
			int bottom = Math.Min(top + GroupBlocks, header.BlockHeight);
			for (int y = top; y < bottom; y++)
			{
				for (int x = left; x < right; x++)
				{
					int kind = this.frame.kinds[(y * header.BlockWidth) + x];
					if (kind != Covered)
					{
						this.DecodeBlock(in JxlBlockKind.All[kind], x, y, planes);
						x += JxlBlockKind.All[kind].Columns - 1;
					}
				}
			}

			foreach (JxlSymbolReader reader in this.symbols)
			{
				reader.CheckFinalState();
			}
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static Vector<float> AdjustBias(Vector<float> value, Vector<float> oneBias, Vector<float> otherBias)
		{
			// The most likely original values are closer to 0 than the middle.
			Vector<int> isSmall = Vector.LessThan(Vector.Abs(value), new Vector<float>(1.125f));
			return Vector.ConditionalSelect(isSmall, value * oneBias, value - (otherBias / value));
		}

		private void DecodeBlock(in JxlBlockKind block, int x, int y, JxlPlane[] planes)
		{
			JxlVarDct frame = this.frame;
			JxlFrameHeader header = frame.header;
			int covered = block.Rows * block.Columns;
			int size = covered * 64;
			if (this.quantized.Length < 3 * size)
			{
				this.quantized = new int[3 * size];
				this.coefficients = new float[(3 * size) + JxlInverseTransform.Slack];
			}

			fixed (int* quantized = this.quantized)
			{
				for (int i = 0; i < 3; i++)
				{
					int c = i < 2 ? i ^ 1 : i;
					this.hasHighFrequencies[c] = false;
					if (IsPresent(c))
					{
						for (int pass = 0; pass < this.symbols.Length; pass++)
						{
							this.hasHighFrequencies[c] |= this.ReadCoefficients(in block, pass, c, x, y, quantized + (c * size));
						}
					}
				}

				fixed (float* coefficients = this.coefficients)
				{
					this.Dequantize(in block, x, y, quantized, coefficients);
					for (int c = 0; c < 3; c++)
					{
						if (this.hasHighFrequencies[c])
						{
							new Span<int>(quantized + (c * size), size).Clear();
						}
					}

					bool usesY = this.hasHighFrequencies[1];
					for (int c = 0; c < 3; c++)
					{
						if (!IsPresent(c))
						{
							continue;
						}

						JxlPlane lf = frame.lf[c];
						JxlPlane plane = planes[c];
						int blockX = x >> header.HShift[c];
						int blockY = y >> header.VShift[c];
						fixed (float* source = lf.Samples, target = plane.Samples)
						{
							float* low = source + lf.Start(blockY) + blockX;
							float* pixels = target + plane.Start(blockY * BlockSize) + (blockX * BlockSize);
							if (covered == 1 && !usesY && !this.hasHighFrequencies[c])
							{
								Fill(pixels, plane.Stride, *low);
								continue;
							}

							JxlInverseTransform.SetLowFrequencies(in block, low, lf.Stride, coefficients + (c * size));
							this.transform.Apply(in block, coefficients + (c * size), pixels, plane.Stride);
						}
					}
				}
			}

			bool IsPresent(int c) => ((x & ((1 << header.HShift[c]) - 1)) | (y & ((1 << header.VShift[c]) - 1))) == 0;
		}

		private static void Fill(float* pixels, int stride, float value)
		{
			for (int y = 0; y < BlockSize; y++)
			{
				for (int x = 0; x < BlockSize; x++)
				{
					pixels[x] = value;
				}

				pixels += stride;
			}
		}

		/// <summary>Reads the coefficients of a channel of a block in a pass.</summary>
		/// <returns>Whether any isn't zero.</returns>
		private bool ReadCoefficients(in JxlBlockKind block, int pass, int c, int x, int y, int* target)
		{
			JxlVarDct frame = this.frame;
			JxlFrameHeader header = frame.header;
			int blockX = x >> header.HShift[c];
			int column = blockX & ((GroupBlocks >> header.HShift[c]) - 1);
			int row = (y >> header.VShift[c]) & ((GroupBlocks >> header.VShift[c]) - 1);
			int start = (((((pass * 3) + c) * GroupBlocks) + row) * GroupBlocks) + column;
			byte[] counts = this.nonZeroCounts;
			int predicted = row == 0
				? column == 0 ? 32 : counts[start - 1]
				: column == 0 ? counts[start - GroupBlocks] : (counts[start - GroupBlocks] + counts[start - 1] + 1) >> 1;

			int groupLeft = x & ~(GroupBlocks - 1);
			int quant = frame.quants[(y * header.BlockWidth) + groupLeft + column];
			int quantIndex = 0;
			foreach (int threshold in frame.quantThresholds)
			{
				quantIndex += quant > threshold ? 1 : 0;
			}

			int index = ((c < 2 ? c ^ 1 : 2) * JxlBlockKind.OrderCount) + block.Order;
			index = (index * (frame.quantThresholds.Length + 1)) + quantIndex;
			index = (index * frame.lfContextCount) + frame.lfContexts[(y * header.BlockWidth) + x];
			int blockContext = frame.contextMap[index];

			JxlSymbolReader symbols = this.symbols[pass];
			int covered = block.Rows * block.Columns;
			int log = JxlEntropyCode.FloorLog2((uint)covered);
			int size = covered * 64;
			int offset = this.contextOffsets[pass];
			int countContext = predicted < 8 ? predicted : 4 + (Math.Min(predicted, 64) / 2);
			uint coded = symbols.ReadUint(offset + (countContext * frame.contextCount) + blockContext);
			if (coded > size - covered)
			{
				throw Invalid();
			}

			int left = (int)coded;
			byte stored = (byte)((left + covered - 1) >> log);
			for (int i = 0; i < block.Rows; i++)
			{
				counts.AsSpan(start + (i * GroupBlocks), block.Columns).Fill(stored);
			}

			if (left == 0)
			{
				return false;
			}

			offset += (frame.contextCount * NonZeroBuckets) + (DensityContexts * blockContext);
			int shift = header.PassShifts[pass];
			ushort[] order = frame.passes[pass].Orders[(block.Order * 3) + c]!;
			int previous = left > size / 16 ? 0 : 1;
			for (int k = covered; left <= order.Length - k; k++)
			{
				int context = offset + CountContexts[(left + covered - 1) >> log] + PositionContexts[k >> log] + previous;
				uint value = symbols.ReadUint(context);
				previous = 0;
				if (value != 0)
				{
					target[order[k]] += JxlSymbolReader.UnpackSigned(value) << shift;
					previous = 1;
					if (--left == 0)
					{
						return true;
					}
				}
			}

			throw Invalid();
		}

		private void Dequantize(in JxlBlockKind block, int x, int y, int* quantized, float* coefficients)
		{
			JxlVarDct frame = this.frame;
			int size = block.Rows * block.Columns * 64;
			int tile = ((y >> TileShift) * frame.tileColumns) + (x >> TileShift);
			float scale = frame.inverseGlobalScale / frame.quants[(y * frame.header.BlockWidth) + x];
			bool hasY = this.hasHighFrequencies[1];
			fixed (float* table = frame.tables.Get(block.QuantTable))
			{
				if (hasY)
				{
					this.Dequantize(1, size, quantized, table, scale, 0f, coefficients);
				}

				if (hasY || this.hasHighFrequencies[0])
				{
					this.Dequantize(0, size, quantized, table, scale * frame.xScale, hasY ? frame.baseX + (frame.yToX[tile] / frame.colorFactor) : 0f, coefficients);
				}

				if (hasY || this.hasHighFrequencies[2])
				{
					this.Dequantize(2, size, quantized, table, scale * frame.bScale, hasY ? frame.baseB + (frame.yToB[tile] / frame.colorFactor) : 0f, coefficients);
				}
			}

			if (size > 64)
			{
				for (int c = 0; c < 3; c++)
				{
					if (!hasY && !this.hasHighFrequencies[c])
					{
						new Span<float>(coefficients + (c * size), size).Clear();
					}
				}
			}
		}

		private void Dequantize(int c, int size, int* quantized, float* table, float scale, float yFactor, float* coefficients)
		{
			quantized += c * size;
			table += c * size;
			float* target = coefficients + (c * size);
			float* other = coefficients + size;
			Vector<float> scales = new(scale);
			Vector<float> factor = new(yFactor);
			if (!this.hasHighFrequencies[c])
			{
				for (int i = 0; i < size; i += Vector<float>.Count)
				{
					JxlPlane.Store(target + i, JxlPlane.Load(other + i) * factor);
				}

				return;
			}

			Vector<float> oneBias = new(this.frame.quantBiases[c]);
			Vector<float> otherBias = new(this.frame.quantBiases[3]);
			for (int i = 0; i < size; i += Vector<float>.Count)
			{
				Vector<float> value = Vector.ConvertToSingle(Unsafe.ReadUnaligned<Vector<int>>(quantized + i));
				value = AdjustBias(value, oneBias, otherBias) * (JxlPlane.Load(table + i) * scales);
				if (yFactor != 0)
				{
					value += JxlPlane.Load(other + i) * factor;
				}

				JxlPlane.Store(target + i, value);
			}
		}
	}
}
