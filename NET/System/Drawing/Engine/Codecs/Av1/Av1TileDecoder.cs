// Copyright (c) Ice Tea Group LLC.

using static System.Drawing.Engine.Codecs.Av1.Av1Const;

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>
/// Decodes the tiles of an intra frame (AV1 specification, 5.11 tile group syntax and 8.3 CDF selection): partitions,
/// intra mode info, palettes, transform sizes and types, coefficients, CDEF indices and loop restoration units, with
/// prediction (<see cref="Av1IntraPrediction"/>) and reconstruction (<see cref="Av1Reconstruct"/>) of each transform block.
/// </summary>
/// <remarks>
/// Follows the specification's syntax tables; the variables keep their specification names. Intra block copy
/// (allow_intrabc) is not supported: a block that uses it throws <see cref="NotSupportedException"/>.
/// </remarks>
internal sealed class Av1TileDecoder
{
	private const int MaxSb4 = 32;

	/// <summary>TxSetDctOnly (its row in the specification's table has no syntax value).</summary>
	private const int TxSetDctOnly = 0;
	private const int BlockDecodedSize = MaxSb4 + 3;

	private readonly Av1Frame f;
	private readonly Av1SequenceHeader seq;
	private readonly Av1FrameHeader hdr;
	private readonly Av1Block b = new();
	private readonly int[] quant = new int[1024];
	private readonly byte[] interTxSizes;
	private readonly byte[] txTypes;
	private readonly int[][] aboveLevelContext = new int[3][];
	private readonly int[][] aboveDcContext = new int[3][];
	private readonly int[][] leftLevelContext = new int[3][];
	private readonly int[][] leftDcContext = new int[3][];
	private readonly bool[][] blockDecoded = new bool[3][];
	private readonly int[] deltaLF = new int[4];
	private readonly int[,,] refLrWiener = new int[3, 2, 3];
	private readonly int[,] refSgrXqd = new int[3, 2];
	private readonly ushort[] paletteCache = new ushort[16];
	private readonly int[] colorOrder = new int[8];
	private readonly int[] scores = new int[8];
	private readonly ushort[] tmpCdf = new ushort[3];
	private Av1SymbolDecoder sd = null!;
	private Av1Cdfs cdfsCurrent = null!;
	private int miRowStart;
	private int miRowEnd;
	private int miColStart;
	private int miColEnd;
	private int currentQIndex;
	private bool readDeltas;
	private int txSize;
	private int planeTxType;
	private int colorContextHash;

	/// <summary>Initializes a new instance of the <see cref="Av1TileDecoder"/> class for a frame.</summary>
	/// <param name="frame">The frame.</param>
	public Av1TileDecoder(Av1Frame frame)
	{
		this.f = frame;
		this.seq = frame.Sequence;
		this.hdr = frame.Header;
		int mis = frame.MiRows * frame.MiCols;
		this.interTxSizes = new byte[mis];
		this.txTypes = new byte[mis];
		for (int plane = 0; plane < 3; plane++)
		{
			this.aboveLevelContext[plane] = new int[frame.MiCols + MaxSb4 + 32];
			this.aboveDcContext[plane] = new int[frame.MiCols + MaxSb4 + 32];
			this.leftLevelContext[plane] = new int[frame.MiRows + MaxSb4 + 32];
			this.leftDcContext[plane] = new int[frame.MiRows + MaxSb4 + 32];
			this.blockDecoded[plane] = new bool[BlockDecodedSize * BlockDecodedSize];
		}
	}

	private int BitDepth => this.f.BitDepth;

	private int SubX => this.f.SubX;

	private int SubY => this.f.SubY;

	private Av1Cdfs C => this.cdfsCurrent;

	/// <summary>Decodes a tile (init_symbol, decode_tile, exit_symbol).</summary>
	/// <param name="data">The tile group data.</param>
	/// <param name="offset">The offset of the tile.</param>
	/// <param name="size">The size of the tile.</param>
	/// <param name="tileRow">The tile row.</param>
	/// <param name="tileCol">The tile column.</param>
	public void DecodeTile(byte[] data, int offset, int size, int tileRow, int tileCol)
	{
		this.miRowStart = this.hdr.MiRowStarts[tileRow];
		this.miRowEnd = this.hdr.MiRowStarts[tileRow + 1];
		this.miColStart = this.hdr.MiColStarts[tileCol];
		this.miColEnd = this.hdr.MiColStarts[tileCol + 1];
		this.currentQIndex = this.hdr.BaseQIdx;

		// Every tile starts from the frame's CDFs: the defaults, for an intra frame.
		var tileCdfs = new Av1Cdfs(this.hdr.BaseQIdx);
		this.cdfsCurrent = tileCdfs;
		this.sd = new Av1SymbolDecoder(data, offset, size, this.hdr.DisableCdfUpdate);

		// clear_above_context.
		for (int plane = 0; plane < 3; plane++)
		{
			Array.Clear(this.aboveLevelContext[plane], 0, this.aboveLevelContext[plane].Length);
			Array.Clear(this.aboveDcContext[plane], 0, this.aboveDcContext[plane].Length);
		}

		Array.Clear(this.deltaLF, 0, 4);
		for (int plane = 0; plane < this.f.NumPlanes; plane++)
		{
			for (int pass = 0; pass < 2; pass++)
			{
				this.refSgrXqd[plane, pass] = Av1Tables.SgrprojXqdMid[pass];
				for (int i = 0; i < 3; i++)
				{
					this.refLrWiener[plane, pass, i] = Av1Tables.WienerTapsMid[i];
				}
			}
		}

		int sbSize = this.seq.Use128x128Superblock ? BLOCK_128X128 : BLOCK_64X64;
		int sbSize4 = Av1Tables.Num4x4BlocksWide[sbSize];
		for (int r = this.miRowStart; r < this.miRowEnd; r += sbSize4)
		{
			// clear_left_context.
			for (int plane = 0; plane < 3; plane++)
			{
				Array.Clear(this.leftLevelContext[plane], 0, this.leftLevelContext[plane].Length);
				Array.Clear(this.leftDcContext[plane], 0, this.leftDcContext[plane].Length);
			}

			for (int c = this.miColStart; c < this.miColEnd; c += sbSize4)
			{
				this.readDeltas = this.hdr.DeltaQPresent;
				this.ClearCdef(r, c);
				this.ClearBlockDecodedFlags(r, c, sbSize4);
				this.ReadLr(r, c, sbSize);
				this.DecodePartition(r, c, sbSize);
			}
		}
	}

	private static int BlockWidth(int bsize) => Av1Tables.Num4x4BlocksWide[bsize] * 4;

	private static int BlockHeight(int bsize) => Av1Tables.Num4x4BlocksHigh[bsize] * 4;

	private static int CeilLog2(int x)
	{
		if (x < 2)
		{
			return 0;
		}

		int i = 1, p = 2;
		while (p < x)
		{
			i++;
			p <<= 1;
		}

		return i;
	}

	private int S(ushort[] cdf, int offset, int n) => this.sd.ReadSymbol(cdf, offset, n);

	private int L(int n) => this.sd.ReadLiteral(n);

	/// <summary>NS( n ): a value in [0, n) coded with arithmetic bits.</summary>
	private int NS(int n)
	{
		int w = Av1SymbolDecoder.FloorLog2(n) + 1;
		int m = (1 << w) - n;
		int v = this.L(w - 1);
		if (v < m)
		{
			return v;
		}

		int extraBit = this.L(1);
		return (v << 1) - m + extraBit;
	}

	private int Clip1(int x) => MathCompat.Clamp(x, 0, (1 << this.BitDepth) - 1);

	private bool IsInside(int candR, int candC)
		=> candC >= this.miColStart && candC < this.miColEnd && candR >= this.miRowStart && candR < this.miRowEnd;

	private bool InFrame(int row, int col) => row < this.f.MiRows && col < this.f.MiCols;

	private ref bool BlockDecoded(int plane, int y, int x) => ref this.blockDecoded[plane][((y + 1) * BlockDecodedSize) + x + 1];

	private void ClearBlockDecodedFlags(int r, int c, int sbSize4)
	{
		for (int plane = 0; plane < this.f.NumPlanes; plane++)
		{
			int subX = plane > 0 ? this.SubX : 0;
			int subY = plane > 0 ? this.SubY : 0;
			int sbWidth4 = (this.miColEnd - c) >> subX;
			int sbHeight4 = (this.miRowEnd - r) >> subY;
			for (int y = -1; y <= (sbSize4 >> subY); y++)
			{
				for (int x = -1; x <= (sbSize4 >> subX); x++)
				{
					this.BlockDecoded(plane, y, x) = (y < 0 && x < sbWidth4) || (x < 0 && y < sbHeight4);
				}
			}

			this.BlockDecoded(plane, sbSize4 >> subY, -1) = false;
		}
	}

	private void ClearCdef(int r, int c)
	{
		this.SetCdefIdx(r, c, -1);
		if (this.seq.Use128x128Superblock)
		{
			int cdefSize4 = Av1Tables.Num4x4BlocksWide[BLOCK_64X64];
			this.SetCdefIdx(r, c + cdefSize4, -1);
			this.SetCdefIdx(r + cdefSize4, c, -1);
			this.SetCdefIdx(r + cdefSize4, c + cdefSize4, -1);
		}
	}

	private void SetCdefIdx(int r, int c, int value)
	{
		if (this.InFrame(r, c))
		{
			this.f.CdefIdx[((r >> 4) * this.f.CdefCols) + (c >> 4)] = (sbyte)value;
		}
	}

	private int GetCdefIdx(int r, int c) => this.f.CdefIdx[((r >> 4) * this.f.CdefCols) + (c >> 4)];

	private void DecodePartition(int r, int c, int bSize)
	{
		if (r >= this.f.MiRows || c >= this.f.MiCols)
		{
			return;
		}

		bool availU = this.IsInside(r - 1, c);
		bool availL = this.IsInside(r, c - 1);
		int num4x4 = Av1Tables.Num4x4BlocksWide[bSize];
		int halfBlock4x4 = num4x4 >> 1;
		int quarterBlock4x4 = halfBlock4x4 >> 1;
		bool hasRows = (r + halfBlock4x4) < this.f.MiRows;
		bool hasCols = (c + halfBlock4x4) < this.f.MiCols;
		int partition;
		if (bSize < BLOCK_8X8)
		{
			partition = PARTITION_NONE;
		}
		else if (hasRows && hasCols)
		{
			(ushort[] cdf, int offset, int n) = this.PartitionCdf(r, c, bSize, availU, availL);
			partition = this.S(cdf, offset, n);
		}
		else if (hasCols)
		{
			(ushort[] cdf, int offset, _) = this.PartitionCdf(r, c, bSize, availU, availL);
			int psum = Prob(cdf, offset, PARTITION_VERT) + Prob(cdf, offset, PARTITION_SPLIT) + Prob(cdf, offset, PARTITION_HORZ_A)
				+ Prob(cdf, offset, PARTITION_VERT_A) + Prob(cdf, offset, PARTITION_VERT_B);
			if (bSize != BLOCK_128X128)
			{
				psum += Prob(cdf, offset, PARTITION_VERT_4);
			}

			partition = this.ReadBoolCdf(psum) != 0 ? PARTITION_SPLIT : PARTITION_HORZ;
		}
		else if (hasRows)
		{
			(ushort[] cdf, int offset, _) = this.PartitionCdf(r, c, bSize, availU, availL);
			int psum = Prob(cdf, offset, PARTITION_HORZ) + Prob(cdf, offset, PARTITION_SPLIT) + Prob(cdf, offset, PARTITION_HORZ_A)
				+ Prob(cdf, offset, PARTITION_HORZ_B) + Prob(cdf, offset, PARTITION_VERT_A);
			if (bSize != BLOCK_128X128)
			{
				psum += Prob(cdf, offset, PARTITION_HORZ_4);
			}

			partition = this.ReadBoolCdf(psum) != 0 ? PARTITION_SPLIT : PARTITION_VERT;
		}
		else
		{
			partition = PARTITION_SPLIT;
		}

		int subSize = Av1Tables.PartitionSubsize[(partition * BLOCK_SIZES) + bSize];
		int splitSize = Av1Tables.PartitionSubsize[(PARTITION_SPLIT * BLOCK_SIZES) + bSize];
		switch (partition)
		{
			case PARTITION_NONE:
				this.DecodeBlock(r, c, subSize);
				break;
			case PARTITION_HORZ:
				this.DecodeBlock(r, c, subSize);
				if (hasRows)
				{
					this.DecodeBlock(r + halfBlock4x4, c, subSize);
				}

				break;
			case PARTITION_VERT:
				this.DecodeBlock(r, c, subSize);
				if (hasCols)
				{
					this.DecodeBlock(r, c + halfBlock4x4, subSize);
				}

				break;
			case PARTITION_SPLIT:
				this.DecodePartition(r, c, subSize);
				this.DecodePartition(r, c + halfBlock4x4, subSize);
				this.DecodePartition(r + halfBlock4x4, c, subSize);
				this.DecodePartition(r + halfBlock4x4, c + halfBlock4x4, subSize);
				break;
			case PARTITION_HORZ_A:
				this.DecodeBlock(r, c, splitSize);
				this.DecodeBlock(r, c + halfBlock4x4, splitSize);
				this.DecodeBlock(r + halfBlock4x4, c, subSize);
				break;
			case PARTITION_HORZ_B:
				this.DecodeBlock(r, c, subSize);
				this.DecodeBlock(r + halfBlock4x4, c, splitSize);
				this.DecodeBlock(r + halfBlock4x4, c + halfBlock4x4, splitSize);
				break;
			case PARTITION_VERT_A:
				this.DecodeBlock(r, c, splitSize);
				this.DecodeBlock(r + halfBlock4x4, c, splitSize);
				this.DecodeBlock(r, c + halfBlock4x4, subSize);
				break;
			case PARTITION_VERT_B:
				this.DecodeBlock(r, c, subSize);
				this.DecodeBlock(r, c + halfBlock4x4, splitSize);
				this.DecodeBlock(r + halfBlock4x4, c + halfBlock4x4, splitSize);
				break;
			case PARTITION_HORZ_4:
				this.DecodeBlock(r, c, subSize);
				this.DecodeBlock(r + quarterBlock4x4, c, subSize);
				this.DecodeBlock(r + (quarterBlock4x4 * 2), c, subSize);
				if (r + (quarterBlock4x4 * 3) < this.f.MiRows)
				{
					this.DecodeBlock(r + (quarterBlock4x4 * 3), c, subSize);
				}

				break;
			default:
				this.DecodeBlock(r, c, subSize);
				this.DecodeBlock(r, c + quarterBlock4x4, subSize);
				this.DecodeBlock(r, c + (quarterBlock4x4 * 2), subSize);
				if (c + (quarterBlock4x4 * 3) < this.f.MiCols)
				{
					this.DecodeBlock(r, c + (quarterBlock4x4 * 3), subSize);
				}

				break;
		}

		static int Prob(ushort[] cdf, int offset, int symbol) => cdf[offset + symbol] - cdf[offset + symbol - 1];
	}

	/// <summary>Reads a symbol of the 2-symbol CDF { 32768 - psum, 32768, 0 } (split_or_horz, split_or_vert).</summary>
	private int ReadBoolCdf(int psum)
	{
		this.tmpCdf[0] = (ushort)((1 << 15) - psum);
		this.tmpCdf[1] = 1 << 15;
		this.tmpCdf[2] = 0;
		return this.S(this.tmpCdf, 0, 2);
	}

	private (ushort[] Cdf, int Offset, int N) PartitionCdf(int r, int c, int bSize, bool availU, bool availL)
	{
		int bsl = Av1Tables.MiWidthLog2[bSize];
		bool above = availU && Av1Tables.MiWidthLog2[this.f.MiSizes[this.f.Mi(r - 1, c)]] < bsl;
		bool left = availL && Av1Tables.MiHeightLog2[this.f.MiSizes[this.f.Mi(r, c - 1)]] < bsl;
		int ctx = ((left ? 1 : 0) * 2) + (above ? 1 : 0);
		return bsl switch
		{
			1 => (this.C.PartitionW8, ctx * 5, 4),
			2 => (this.C.PartitionW16, ctx * 11, 10),
			3 => (this.C.PartitionW32, ctx * 11, 10),
			4 => (this.C.PartitionW64, ctx * 11, 10),
			_ => (this.C.PartitionW128, ctx * 9, 8),
		};
	}

	private void DecodeBlock(int r, int c, int subSize)
	{
		Av1Block b = this.b;
		b.MiRow = r;
		b.MiCol = c;
		b.MiSize = subSize;
		int bw4 = Av1Tables.Num4x4BlocksWide[subSize];
		int bh4 = Av1Tables.Num4x4BlocksHigh[subSize];
		if (bh4 == 1 && this.SubY != 0 && (r & 1) == 0)
		{
			b.HasChroma = false;
		}
		else if (bw4 == 1 && this.SubX != 0 && (c & 1) == 0)
		{
			b.HasChroma = false;
		}
		else
		{
			b.HasChroma = this.f.NumPlanes > 1;
		}

		b.AvailU = this.IsInside(r - 1, c);
		b.AvailL = this.IsInside(r, c - 1);
		b.AvailUChroma = b.AvailU;
		b.AvailLChroma = b.AvailL;
		if (b.HasChroma)
		{
			if (this.SubY != 0 && bh4 == 1)
			{
				b.AvailUChroma = this.IsInside(r - 2, c);
			}

			if (this.SubX != 0 && bw4 == 1)
			{
				b.AvailLChroma = this.IsInside(r, c - 2);
			}
		}
		else
		{
			b.AvailUChroma = false;
			b.AvailLChroma = false;
		}

		this.IntraFrameModeInfo();
		this.PaletteTokens();
		this.ReadBlockTxSize();
		if (b.Skip)
		{
			this.ResetBlockContext(bw4, bh4);
		}

		for (int y = 0; y < bh4; y++)
		{
			for (int x = 0; x < bw4; x++)
			{
				if (this.InFrame(r + y, c + x))
				{
					int mi = this.f.Mi(r + y, c + x);
					this.f.YModes[mi] = (byte)b.YMode;
					if (b.HasChroma)
					{
						this.f.UVModes[mi] = (byte)b.UVMode;
					}
				}
			}
		}

		// compute_prediction predicts nothing for intra blocks: the prediction is made per transform block.
		this.Residual();
		for (int y = 0; y < bh4; y++)
		{
			for (int x = 0; x < bw4; x++)
			{
				if (!this.InFrame(r + y, c + x))
				{
					continue;
				}

				int mi = this.f.Mi(r + y, c + x);
				this.f.Skips[mi] = b.Skip;
				this.f.MiSizes[mi] = (byte)b.MiSize;
				this.f.SegmentIds[mi] = (byte)b.SegmentId;
				this.f.PaletteSizes[mi * 2] = (byte)b.PaletteSizeY;
				this.f.PaletteSizes[(mi * 2) + 1] = (byte)b.PaletteSizeUV;
				for (int i = 0; i < b.PaletteSizeY; i++)
				{
					this.f.PaletteColors[(mi * 16) + i] = b.PaletteColorsY[i];
				}

				for (int i = 0; i < b.PaletteSizeUV; i++)
				{
					this.f.PaletteColors[(mi * 16) + 8 + i] = b.PaletteColorsU[i];
				}

				for (int i = 0; i < 4; i++)
				{
					this.f.DeltaLFs[(mi * 4) + i] = (sbyte)this.deltaLF[i];
				}
			}
		}
	}

	private void ResetBlockContext(int bw4, int bh4)
	{
		Av1Block b = this.b;
		for (int plane = 0; plane < 1 + (b.HasChroma ? 2 : 0); plane++)
		{
			int subX = plane > 0 ? this.SubX : 0;
			int subY = plane > 0 ? this.SubY : 0;
			for (int i = b.MiCol >> subX; i < ((b.MiCol + bw4) >> subX); i++)
			{
				this.aboveLevelContext[plane][i] = 0;
				this.aboveDcContext[plane][i] = 0;
			}

			for (int i = b.MiRow >> subY; i < ((b.MiRow + bh4) >> subY); i++)
			{
				this.leftLevelContext[plane][i] = 0;
				this.leftDcContext[plane][i] = 0;
			}
		}
	}

	private void IntraFrameModeInfo()
	{
		Av1Block b = this.b;
		b.Skip = false;
		if (this.hdr.SegIdPreSkip)
		{
			this.IntraSegmentId();
		}

		this.ReadSkip();
		if (!this.hdr.SegIdPreSkip)
		{
			this.IntraSegmentId();
		}

		this.ReadCdef();
		this.ReadDeltaQIndex();
		this.ReadDeltaLf();
		this.readDeltas = false;
		if (this.hdr.AllowIntrabc && this.S(this.C.Intrabc, 0, 2) != 0)
		{
			throw new NotSupportedException("AV1 intra block copy (screen content) is not supported.");
		}

		int aboveCtx = Av1Tables.IntraModeContext[b.AvailU ? this.f.YModes[this.f.Mi(b.MiRow - 1, b.MiCol)] : DC_PRED];
		int leftCtx = Av1Tables.IntraModeContext[b.AvailL ? this.f.YModes[this.f.Mi(b.MiRow, b.MiCol - 1)] : DC_PRED];
		b.YMode = this.S(this.C.IntraFrameYMode, ((aboveCtx * 5) + leftCtx) * 14, 13);
		b.AngleDeltaY = 0;
		if (b.MiSize >= BLOCK_8X8 && IsDirectionalMode(b.YMode))
		{
			b.AngleDeltaY = this.S(this.C.AngleDelta, (b.YMode - V_PRED) * 8, 7) - MAX_ANGLE_DELTA;
		}

		b.UVMode = 0;
		b.AngleDeltaUV = 0;
		b.CflAlphaU = 0;
		b.CflAlphaV = 0;
		if (b.HasChroma)
		{
			bool cflAllowed = (b.Lossless && this.GetPlaneResidualSize(b.MiSize, 1) == BLOCK_4X4)
				|| (!b.Lossless && Math.Max(BlockWidth(b.MiSize), BlockHeight(b.MiSize)) <= 32);
			b.UVMode = cflAllowed
				? this.S(this.C.UVModeCflAllowed, b.YMode * 15, 14)
				: this.S(this.C.UVModeCflNotAllowed, b.YMode * 14, 13);
			if (b.UVMode == UV_CFL_PRED)
			{
				this.ReadCflAlphas();
			}

			if (b.MiSize >= BLOCK_8X8 && IsDirectionalMode(b.UVMode))
			{
				b.AngleDeltaUV = this.S(this.C.AngleDelta, (b.UVMode - V_PRED) * 8, 7) - MAX_ANGLE_DELTA;
			}
		}

		b.PaletteSizeY = 0;
		b.PaletteSizeUV = 0;
		if (b.MiSize >= BLOCK_8X8 && BlockWidth(b.MiSize) <= 64 && BlockHeight(b.MiSize) <= 64 && this.hdr.AllowScreenContentTools)
		{
			this.PaletteModeInfo();
		}

		// filter_intra_mode_info.
		b.UseFilterIntra = false;
		if (this.seq.EnableFilterIntra && b.YMode == DC_PRED && b.PaletteSizeY == 0
			&& Math.Max(BlockWidth(b.MiSize), BlockHeight(b.MiSize)) <= 32)
		{
			b.UseFilterIntra = this.S(this.C.FilterIntra, b.MiSize * 3, 2) != 0;
			if (b.UseFilterIntra)
			{
				b.FilterIntraMode = this.S(this.C.FilterIntraMode, 0, 5);
			}
		}
	}

	private static bool IsDirectionalMode(int mode) => mode >= V_PRED && mode <= D67_PRED;

	private void ReadCflAlphas()
	{
		Av1Block b = this.b;
		int signs = this.S(this.C.CflSign, 0, 8);
		int signU = (signs + 1) / 3;
		int signV = (signs + 1) % 3;
		if (signU != CFL_SIGN_ZERO)
		{
			int ctx = ((signU - 1) * 3) + signV;
			b.CflAlphaU = 1 + this.S(this.C.CflAlpha, ctx * 17, 16);
			if (signU == CFL_SIGN_NEG)
			{
				b.CflAlphaU = -b.CflAlphaU;
			}
		}

		if (signV != CFL_SIGN_ZERO)
		{
			int ctx = ((signV - 1) * 3) + signU;
			b.CflAlphaV = 1 + this.S(this.C.CflAlpha, ctx * 17, 16);
			if (signV == CFL_SIGN_NEG)
			{
				b.CflAlphaV = -b.CflAlphaV;
			}
		}
	}

	private void IntraSegmentId()
	{
		Av1Block b = this.b;
		if (this.hdr.SegmentationEnabled)
		{
			this.ReadSegmentId();
		}
		else
		{
			b.SegmentId = 0;
		}

		b.Lossless = this.hdr.LosslessArray[b.SegmentId];
	}

	private void ReadSegmentId()
	{
		Av1Block b = this.b;
		int prevUL = b.AvailU && b.AvailL ? this.f.SegmentIds[this.f.Mi(b.MiRow - 1, b.MiCol - 1)] : -1;
		int prevU = b.AvailU ? this.f.SegmentIds[this.f.Mi(b.MiRow - 1, b.MiCol)] : -1;
		int prevL = b.AvailL ? this.f.SegmentIds[this.f.Mi(b.MiRow, b.MiCol - 1)] : -1;
		int pred = prevU == -1 ? (prevL == -1 ? 0 : prevL) : prevL == -1 ? prevU : (prevUL == prevU ? prevU : prevL);
		if (b.Skip)
		{
			b.SegmentId = pred;
			return;
		}

		int ctx = prevUL < 0 ? 0
			: prevUL == prevU && prevUL == prevL ? 2
			: prevUL == prevU || prevUL == prevL || prevU == prevL ? 1 : 0;
		int segmentId = this.S(this.C.SegmentId, ctx * 9, 8);
		b.SegmentId = MathCompat.Clamp(NegDeinterleave(segmentId, pred, this.hdr.LastActiveSegId + 1), 0, 7);
	}

	private static int NegDeinterleave(int diff, int reference, int max)
	{
		if (reference == 0)
		{
			return diff;
		}

		if (reference >= max - 1)
		{
			return max - diff - 1;
		}

		if (2 * reference < max)
		{
			if (diff <= 2 * reference)
			{
				return (diff & 1) != 0 ? reference + ((diff + 1) >> 1) : reference - (diff >> 1);
			}

			return diff;
		}

		if (diff <= 2 * (max - reference - 1))
		{
			return (diff & 1) != 0 ? reference + ((diff + 1) >> 1) : reference - (diff >> 1);
		}

		return max - (diff + 1);
	}

	private void ReadSkip()
	{
		Av1Block b = this.b;
		if (this.hdr.SegIdPreSkip && this.hdr.SegFeatureActive(b.SegmentId, SEG_LVL_SKIP))
		{
			b.Skip = true;
			return;
		}

		int ctx = 0;
		if (b.AvailU && this.f.Skips[this.f.Mi(b.MiRow - 1, b.MiCol)])
		{
			ctx++;
		}

		if (b.AvailL && this.f.Skips[this.f.Mi(b.MiRow, b.MiCol - 1)])
		{
			ctx++;
		}

		b.Skip = this.S(this.C.Skip, ctx * 3, 2) != 0;
	}

	private void ReadCdef()
	{
		Av1Block b = this.b;
		if (b.Skip || this.hdr.CodedLossless || !this.seq.EnableCdef || this.hdr.AllowIntrabc)
		{
			return;
		}

		int cdefSize4 = Av1Tables.Num4x4BlocksWide[BLOCK_64X64];
		int cdefMask4 = ~(cdefSize4 - 1);
		int r = b.MiRow & cdefMask4;
		int c = b.MiCol & cdefMask4;
		if (this.GetCdefIdx(r, c) == -1)
		{
			int idx = this.L(this.hdr.CdefBits);
			int w4 = Av1Tables.Num4x4BlocksWide[b.MiSize];
			int h4 = Av1Tables.Num4x4BlocksHigh[b.MiSize];
			for (int i = r; i < r + h4; i += cdefSize4)
			{
				for (int j = c; j < c + w4; j += cdefSize4)
				{
					this.SetCdefIdx(i, j, idx);
				}
			}
		}
	}

	private void ReadDeltaQIndex()
	{
		Av1Block b = this.b;
		int sbSize = this.seq.Use128x128Superblock ? BLOCK_128X128 : BLOCK_64X64;
		if (b.MiSize == sbSize && b.Skip)
		{
			return;
		}

		if (this.readDeltas)
		{
			int deltaQAbs = this.S(this.C.DeltaQ, 0, DELTA_Q_SMALL + 1);
			if (deltaQAbs == DELTA_Q_SMALL)
			{
				int remBits = this.L(3) + 1;
				int absBits = this.L(remBits);
				deltaQAbs = absBits + (1 << remBits) + 1;
			}

			if (deltaQAbs != 0)
			{
				int signBit = this.L(1);
				int reduced = signBit != 0 ? -deltaQAbs : deltaQAbs;
				this.currentQIndex = MathCompat.Clamp(this.currentQIndex + (reduced << this.hdr.DeltaQRes), 1, 255);
			}
		}
	}

	private void ReadDeltaLf()
	{
		Av1Block b = this.b;
		int sbSize = this.seq.Use128x128Superblock ? BLOCK_128X128 : BLOCK_64X64;
		if (b.MiSize == sbSize && b.Skip)
		{
			return;
		}

		if (this.readDeltas && this.hdr.DeltaLfPresent)
		{
			int frameLfCount = 1;
			if (this.hdr.DeltaLfMulti)
			{
				frameLfCount = this.f.NumPlanes > 1 ? FRAME_LF_COUNT : FRAME_LF_COUNT - 2;
			}

			for (int i = 0; i < frameLfCount; i++)
			{
				ushort[] cdf = this.hdr.DeltaLfMulti ? this.C.DeltaLFMulti[i] : this.C.DeltaLF;
				int deltaLfAbs = this.S(cdf, 0, DELTA_LF_SMALL + 1);
				if (deltaLfAbs == DELTA_LF_SMALL)
				{
					int n = this.L(3) + 1;
					int absBits = this.L(n);
					deltaLfAbs = absBits + (1 << n) + 1;
				}

				if (deltaLfAbs != 0)
				{
					int signBit = this.L(1);
					int reduced = signBit != 0 ? -deltaLfAbs : deltaLfAbs;
					this.deltaLF[i] = MathCompat.Clamp(this.deltaLF[i] + (reduced << this.hdr.DeltaLfRes), -MAX_LOOP_FILTER, MAX_LOOP_FILTER);
				}
			}
		}
	}

	private void ReadBlockTxSize()
	{
		Av1Block b = this.b;
		int bw4 = Av1Tables.Num4x4BlocksWide[b.MiSize];
		int bh4 = Av1Tables.Num4x4BlocksHigh[b.MiSize];

		// Intra blocks: read_tx_size( 1 ).
		this.ReadTxSize(true);
		for (int row = b.MiRow; row < b.MiRow + bh4; row++)
		{
			for (int col = b.MiCol; col < b.MiCol + bw4; col++)
			{
				if (this.InFrame(row, col))
				{
					this.interTxSizes[this.f.Mi(row, col)] = (byte)this.txSize;
				}
			}
		}
	}

	private void ReadTxSize(bool allowSelect)
	{
		Av1Block b = this.b;
		if (b.Lossless)
		{
			this.txSize = TX_4X4;
			return;
		}

		int maxRectTxSize = Av1Tables.MaxTxSizeRect[b.MiSize];
		int maxTxDepth = Av1Tables.MaxTxDepth[b.MiSize];
		this.txSize = maxRectTxSize;
		if (b.MiSize > BLOCK_4X4 && allowSelect && this.hdr.TxMode == Av1FrameHeader.TxModeSelect)
		{
			int maxTxWidth = Av1Tables.TxWidth[maxRectTxSize];
			int maxTxHeight = Av1Tables.TxHeight[maxRectTxSize];
			int aboveW = b.AvailU ? this.GetAboveTxWidth(b.MiRow, b.MiCol) : 0;
			int leftH = b.AvailL ? this.GetLeftTxHeight(b.MiRow, b.MiCol) : 0;
			int ctx = (aboveW >= maxTxWidth ? 1 : 0) + (leftH >= maxTxHeight ? 1 : 0);
			int txDepth = maxTxDepth switch
			{
				4 => this.S(this.C.Tx64x64, ctx * 4, 3),
				3 => this.S(this.C.Tx32x32, ctx * 4, 3),
				2 => this.S(this.C.Tx16x16, ctx * 4, 3),
				_ => this.S(this.C.Tx8x8, ctx * 3, 2),
			};
			for (int i = 0; i < txDepth; i++)
			{
				this.txSize = Av1Tables.SplitTxSize[this.txSize];
			}
		}
	}

	private int GetAboveTxWidth(int row, int col)
	{
		// All blocks are intra: the skip && is_inter case of the specification does not arise.
		if (row == this.b.MiRow && !this.b.AvailU)
		{
			return 64;
		}

		return Av1Tables.TxWidth[this.interTxSizes[this.f.Mi(row - 1, col)]];
	}

	private int GetLeftTxHeight(int row, int col)
	{
		if (col == this.b.MiCol && !this.b.AvailL)
		{
			return 64;
		}

		return Av1Tables.TxHeight[this.interTxSizes[this.f.Mi(row, col - 1)]];
	}

	private int GetPlaneResidualSize(int subsize, int plane)
	{
		int subx = plane > 0 ? this.SubX : 0;
		int suby = plane > 0 ? this.SubY : 0;
		int size = Av1Tables.SubsampledSize[(((subsize * 2) + subx) * 2) + suby];
		return size != BLOCK_INVALID ? size : throw new InvalidDataException("The AV1 block size is not valid for the chroma subsampling.");
	}

	private int GetTxSize(int plane, int txSz)
	{
		if (plane == 0)
		{
			return txSz;
		}

		int uvTx = Av1Tables.MaxTxSizeRect[this.GetPlaneResidualSize(this.b.MiSize, plane)];
		if (Av1Tables.TxWidth[uvTx] == 64 || Av1Tables.TxHeight[uvTx] == 64)
		{
			if (Av1Tables.TxWidth[uvTx] == 16)
			{
				return TX_16X32;
			}

			if (Av1Tables.TxHeight[uvTx] == 16)
			{
				return TX_32X16;
			}

			return TX_32X32;
		}

		return uvTx;
	}

	private void Residual()
	{
		Av1Block b = this.b;
		int widthChunks = Math.Max(1, BlockWidth(b.MiSize) >> 6);
		int heightChunks = Math.Max(1, BlockHeight(b.MiSize) >> 6);
		int miSizeChunk = widthChunks > 1 || heightChunks > 1 ? BLOCK_64X64 : b.MiSize;
		for (int chunkY = 0; chunkY < heightChunks; chunkY++)
		{
			for (int chunkX = 0; chunkX < widthChunks; chunkX++)
			{
				for (int plane = 0; plane < 1 + (b.HasChroma ? 2 : 0); plane++)
				{
					int txSz = b.Lossless ? TX_4X4 : this.GetTxSize(plane, this.txSize);
					int stepX = Av1Tables.TxWidth[txSz] >> 2;
					int stepY = Av1Tables.TxHeight[txSz] >> 2;
					int planeSz = this.GetPlaneResidualSize(miSizeChunk, plane);
					int num4x4W = Av1Tables.Num4x4BlocksWide[planeSz];
					int num4x4H = Av1Tables.Num4x4BlocksHigh[planeSz];
					int subX = plane > 0 ? this.SubX : 0;
					int subY = plane > 0 ? this.SubY : 0;
					int baseXBlock = (b.MiCol >> subX) * MI_SIZE;
					int baseYBlock = (b.MiRow >> subY) * MI_SIZE;
					for (int y = 0; y < num4x4H; y += stepY)
					{
						for (int x = 0; x < num4x4W; x += stepX)
						{
							this.TransformBlock(plane, baseXBlock, baseYBlock, txSz, x + ((chunkX << 4) >> subX), y + ((chunkY << 4) >> subY));
						}
					}
				}
			}
		}
	}

	private void TransformBlock(int plane, int baseX, int baseY, int txSz, int x, int y)
	{
		Av1Block b = this.b;
		int startX = baseX + (4 * x);
		int startY = baseY + (4 * y);
		int subX = plane > 0 ? this.SubX : 0;
		int subY = plane > 0 ? this.SubY : 0;
		int row = (startY << subY) >> MI_SIZE_LOG2;
		int col = (startX << subX) >> MI_SIZE_LOG2;
		int sbMask = this.seq.Use128x128Superblock ? 31 : 15;
		int subBlockMiRow = row & sbMask;
		int subBlockMiCol = col & sbMask;
		int stepX = Av1Tables.TxWidth[txSz] >> MI_SIZE_LOG2;
		int stepY = Av1Tables.TxHeight[txSz] >> MI_SIZE_LOG2;
		int maxX = (this.f.MiCols * MI_SIZE) >> subX;
		int maxY = (this.f.MiRows * MI_SIZE) >> subY;
		if (startX >= maxX || startY >= maxY)
		{
			return;
		}

		if ((plane == 0 && b.PaletteSizeY != 0) || (plane != 0 && b.PaletteSizeUV != 0))
		{
			Av1IntraPrediction.PredictPalette(this.f, b, plane, startX, startY, x, y, txSz);
		}
		else
		{
			bool isCfl = plane > 0 && b.UVMode == UV_CFL_PRED;
			int mode = plane == 0 ? b.YMode : isCfl ? DC_PRED : b.UVMode;
			int log2W = Av1Tables.TxWidthLog2[txSz];
			int log2H = Av1Tables.TxHeightLog2[txSz];
			Av1IntraPrediction.PredictIntra(
				this.f,
				b,
				plane,
				startX,
				startY,
				(plane == 0 ? b.AvailL : b.AvailLChroma) || x > 0,
				(plane == 0 ? b.AvailU : b.AvailUChroma) || y > 0,
				this.BlockDecoded(plane, (subBlockMiRow >> subY) - 1, (subBlockMiCol >> subX) + stepX),
				this.BlockDecoded(plane, (subBlockMiRow >> subY) + stepY, (subBlockMiCol >> subX) - 1),
				mode,
				log2W,
				log2H);
			if (isCfl)
			{
				Av1IntraPrediction.PredictChromaFromLuma(this.f, b, plane, startX, startY, txSz);
			}
		}

		if (plane == 0)
		{
			b.MaxLumaW = startX + (stepX * 4);
			b.MaxLumaH = startY + (stepY * 4);
		}

		if (!b.Skip)
		{
			int eob = this.Coeffs(plane, startX, startY, txSz);
			if (eob > 0)
			{
				Av1Reconstruct.Reconstruct(this.f, b, plane, startX, startY, txSz, this.planeTxType, this.currentQIndex, this.quant);
			}
		}

		for (int i = 0; i < stepY; i++)
		{
			for (int j = 0; j < stepX; j++)
			{
				int lr = (row >> subY) + i, lc = (col >> subX) + j;
				int rows = (this.f.MiRows + subY) >> subY, cols = (this.f.MiCols + subX) >> subX;
				if (lr < rows && lc < cols)
				{
					// LoopfilterTxSizes[plane][row][col] in the plane's 4x4 units, stored at the luma mi index of that unit.
					this.f.LoopfilterTxSizes[plane][this.f.Mi(lr, lc)] = (byte)txSz;
				}

				int by = (subBlockMiRow >> subY) + i, bx = (subBlockMiCol >> subX) + j;
				if (by <= MaxSb4 && bx <= MaxSb4)
				{
					this.BlockDecoded(plane, by, bx) = true;
				}
			}
		}
	}

	private int GetTxSet(int txSz)
	{
		int txSzSqr = Av1Tables.TxSizeSqr[txSz];
		int txSzSqrUp = Av1Tables.TxSizeSqrUp[txSz];
		if (txSzSqrUp > TX_32X32)
		{
			return TxSetDctOnly;
		}

		if (txSzSqrUp == TX_32X32)
		{
			return TxSetDctOnly;
		}

		if (this.hdr.ReducedTxSet || txSzSqr == TX_16X16)
		{
			return TX_SET_INTRA_2;
		}

		return TX_SET_INTRA_1;
	}

	private int ComputeTxType(int plane, int txSz, int blockX, int blockY)
	{
		Av1Block b = this.b;
		int txSzSqrUp = Av1Tables.TxSizeSqrUp[txSz];
		if (b.Lossless || txSzSqrUp > TX_32X32)
		{
			return DCT_DCT;
		}

		int txSet = this.GetTxSet(txSz);
		if (plane == 0)
		{
			return this.txTypes[this.f.Mi(blockY, blockX)];
		}

		int txType = Av1Tables.ModeToTxfm[b.UVMode];
		return Av1Tables.TxTypeInSetIntra[(txSet * TX_TYPES) + txType] == 0 ? DCT_DCT : txType;
	}

	private void TransformType(int x4, int y4, int txSz)
	{
		Av1Block b = this.b;
		int set = this.GetTxSet(txSz);
		int txType = DCT_DCT;
		int qidx = this.hdr.SegmentationEnabled ? this.hdr.GetQIndex(true, b.SegmentId, this.currentQIndex) : this.hdr.BaseQIdx;
		if (set > 0 && qidx > 0)
		{
			int intraDir = b.UseFilterIntra ? Av1Tables.FilterIntraModeToIntraDir[b.FilterIntraMode] : b.YMode;
			int sqr = Av1Tables.TxSizeSqr[txSz];
			if (set == TX_SET_INTRA_1)
			{
				txType = Av1Tables.TxTypeIntraInvSet1[this.S(this.C.IntraTxTypeSet1, ((sqr * INTRA_MODES) + intraDir) * 8, 7)];
			}
			else
			{
				txType = Av1Tables.TxTypeIntraInvSet2[this.S(this.C.IntraTxTypeSet2, ((sqr * INTRA_MODES) + intraDir) * 6, 5)];
			}
		}

		this.SetTxTypes(x4, y4, txSz, txType);
	}

	private void SetTxTypes(int x4, int y4, int txSz, int txType)
	{
		for (int i = 0; i < (Av1Tables.TxWidth[txSz] >> 2); i++)
		{
			for (int j = 0; j < (Av1Tables.TxHeight[txSz] >> 2); j++)
			{
				if (this.InFrame(y4 + j, x4 + i))
				{
					this.txTypes[this.f.Mi(y4 + j, x4 + i)] = (byte)txType;
				}
			}
		}
	}

	private static int GetTxClass(int txType) => txType switch
	{
		V_DCT or V_ADST or V_FLIPADST => TX_CLASS_VERT,
		H_DCT or H_ADST or H_FLIPADST => TX_CLASS_HORIZ,
		_ => TX_CLASS_2D,
	};

	private static short[] GetScan(int txSz, int planeTxType)
	{
		if (txSz == TX_16X64)
		{
			return Av1Scans.Default(TX_16X32);
		}

		if (txSz == TX_64X16)
		{
			return Av1Scans.Default(TX_32X16);
		}

		if (Av1Tables.TxSizeSqrUp[txSz] == TX_64X64)
		{
			return Av1Scans.Default(TX_32X32);
		}

		if (planeTxType == IDTX)
		{
			return Av1Scans.Default(txSz);
		}

		bool preferRow = planeTxType is V_DCT or V_ADST or V_FLIPADST;
		bool preferCol = planeTxType is H_DCT or H_ADST or H_FLIPADST;
		return preferRow ? Av1Scans.Mrow(txSz) : preferCol ? Av1Scans.Mcol(txSz) : Av1Scans.Default(txSz);
	}

	private int Coeffs(int plane, int startX, int startY, int txSz)
	{
		int x4 = startX >> 2;
		int y4 = startY >> 2;
		int w4 = Av1Tables.TxWidth[txSz] >> 2;
		int h4 = Av1Tables.TxHeight[txSz] >> 2;
		int txSzCtx = (Av1Tables.TxSizeSqr[txSz] + Av1Tables.TxSizeSqrUp[txSz] + 1) >> 1;
		int ptype = plane > 0 ? 1 : 0;
		int segEob = txSz == TX_16X64 || txSz == TX_64X16 ? 512 : Math.Min(1024, Av1Tables.TxWidth[txSz] * Av1Tables.TxHeight[txSz]);
		int[] q = this.quant;
		Array.Clear(q, 0, segEob);
		int eob = 0;
		int culLevel = 0;
		int dcCategory = 0;

		int allZero = this.S(this.C.TxbSkip, ((txSzCtx * TXB_SKIP_CONTEXTS) + this.AllZeroCtx(plane, txSz, x4, y4, w4, h4)) * 3, 2);
		if (allZero != 0)
		{
			if (plane == 0)
			{
				this.SetTxTypes(x4, y4, txSz, DCT_DCT);
			}
		}
		else
		{
			if (plane == 0)
			{
				this.TransformType(x4, y4, txSz);
			}

			this.planeTxType = this.ComputeTxType(plane, txSz, x4, y4);
			short[] scan = GetScan(txSz, this.planeTxType);
			int eobMultisize = Math.Min((int)Av1Tables.TxWidthLog2[txSz], 5) + Math.Min((int)Av1Tables.TxHeightLog2[txSz], 5) - 4;
			int eobCtx = GetTxClass(this.planeTxType) == TX_CLASS_2D ? 0 : 1;
			int eobPt = 1 + eobMultisize switch
			{
				0 => this.S(this.C.EobPt16, ((ptype * 2) + eobCtx) * 6, 5),
				1 => this.S(this.C.EobPt32, ((ptype * 2) + eobCtx) * 7, 6),
				2 => this.S(this.C.EobPt64, ((ptype * 2) + eobCtx) * 8, 7),
				3 => this.S(this.C.EobPt128, ((ptype * 2) + eobCtx) * 9, 8),
				4 => this.S(this.C.EobPt256, ((ptype * 2) + eobCtx) * 10, 9),
				5 => this.S(this.C.EobPt512, ptype * 11, 10),
				_ => this.S(this.C.EobPt1024, ptype * 12, 11),
			};
			eob = eobPt < 2 ? eobPt : (1 << (eobPt - 2)) + 1;
			int eobShift = Math.Max(-1, eobPt - 3);
			if (eobShift >= 0)
			{
				int eobExtra = this.S(this.C.EobExtra, ((((txSzCtx * PLANE_TYPES) + ptype) * EOB_COEF_CONTEXTS) + (eobPt - 3)) * 3, 2);
				if (eobExtra != 0)
				{
					eob += 1 << eobShift;
				}

				for (int i = 1; i < Math.Max(0, eobPt - 2); i++)
				{
					eobShift = Math.Max(0, eobPt - 2) - 1 - i;
					if (this.L(1) != 0)
					{
						eob += 1 << eobShift;
					}
				}
			}

			int adjTxSz = Av1Tables.AdjustedTxSize[txSz];
			int bwl = Av1Tables.TxWidthLog2[adjTxSz];
			int height = Av1Tables.TxHeight[adjTxSz];
			int txClass = GetTxClass(this.planeTxType);
			for (int c = eob - 1; c >= 0; c--)
			{
				int pos = scan[c];
				int level;
				if (c == eob - 1)
				{
					int ctx = this.CoeffBaseEobCtx(c, bwl, height);
					level = this.S(this.C.CoeffBaseEob, ((((txSzCtx * PLANE_TYPES) + ptype) * SIG_COEF_CONTEXTS_EOB) + ctx) * 4, 3) + 1;
				}
				else
				{
					int ctx = this.CoeffBaseCtx(txSz, bwl, height, txClass, pos);
					level = this.S(this.C.CoeffBase, ((((txSzCtx * PLANE_TYPES) + ptype) * SIG_COEF_CONTEXTS) + ctx) * 5, 4);
				}

				if (level > NUM_BASE_LEVELS)
				{
					int brCtx = this.CoeffBrCtx(bwl, height, txClass, pos);
					int brOffset = ((((Math.Min(txSzCtx, TX_32X32) * PLANE_TYPES) + ptype) * LEVEL_CONTEXTS) + brCtx) * (BR_CDF_SIZE + 1);
					for (int idx = 0; idx < COEFF_BASE_RANGE / (BR_CDF_SIZE - 1); idx++)
					{
						int coeffBr = this.S(this.C.CoeffBr, brOffset, BR_CDF_SIZE);
						level += coeffBr;
						if (coeffBr < BR_CDF_SIZE - 1)
						{
							break;
						}
					}
				}

				q[pos] = level;
			}

			for (int c = 0; c < eob; c++)
			{
				int pos = scan[c];
				int sign = 0;
				if (q[pos] != 0)
				{
					sign = c == 0
						? this.S(this.C.DcSign, ((ptype * DC_SIGN_CONTEXTS) + this.DcSignCtx(plane, x4, y4, w4, h4)) * 3, 2)
						: this.L(1);
				}

				if (q[pos] > NUM_BASE_LEVELS + COEFF_BASE_RANGE)
				{
					int length = 0;
					int golombLengthBit;
					do
					{
						length++;
						golombLengthBit = this.L(1);
						if (length > 32)
						{
							throw new InvalidDataException("An AV1 coefficient is not valid.");
						}
					}
					while (golombLengthBit == 0);

					int x = 1;
					for (int i = length - 2; i >= 0; i--)
					{
						x = (x << 1) | this.L(1);
					}

					q[pos] = x + COEFF_BASE_RANGE + NUM_BASE_LEVELS;
				}

				if (pos == 0 && q[pos] > 0)
				{
					dcCategory = sign != 0 ? 1 : 2;
				}

				q[pos] &= 0xFFFFF;
				culLevel += q[pos];
				if (sign != 0)
				{
					q[pos] = -q[pos];
				}
			}

			culLevel = Math.Min(63, culLevel);
		}

		for (int i = 0; i < w4; i++)
		{
			this.aboveLevelContext[plane][x4 + i] = culLevel;
			this.aboveDcContext[plane][x4 + i] = dcCategory;
		}

		for (int i = 0; i < h4; i++)
		{
			this.leftLevelContext[plane][y4 + i] = culLevel;
			this.leftDcContext[plane][y4 + i] = dcCategory;
		}

		return eob;
	}

	private int AllZeroCtx(int plane, int txSz, int x4, int y4, int w4, int h4)
	{
		int maxX4 = this.f.MiCols, maxY4 = this.f.MiRows;
		if (plane > 0)
		{
			maxX4 >>= this.SubX;
			maxY4 >>= this.SubY;
		}

		int w = Av1Tables.TxWidth[txSz], h = Av1Tables.TxHeight[txSz];
		int bsize = this.GetPlaneResidualSize(this.b.MiSize, plane);
		int bw = BlockWidth(bsize), bh = BlockHeight(bsize);
		if (plane == 0)
		{
			int top = 0, left = 0;
			for (int k = 0; k < w4; k++)
			{
				if (x4 + k < maxX4)
				{
					top = Math.Max(top, this.aboveLevelContext[plane][x4 + k]);
				}
			}

			for (int k = 0; k < h4; k++)
			{
				if (y4 + k < maxY4)
				{
					left = Math.Max(left, this.leftLevelContext[plane][y4 + k]);
				}
			}

			top = Math.Min(top, 255);
			left = Math.Min(left, 255);
			if (bw == w && bh == h)
			{
				return 0;
			}

			if (top == 0 && left == 0)
			{
				return 1;
			}

			if (top == 0 || left == 0)
			{
				return 2 + (Math.Max(top, left) > 3 ? 1 : 0);
			}

			if (Math.Max(top, left) <= 3)
			{
				return 4;
			}

			return Math.Min(top, left) <= 3 ? 5 : 6;
		}

		int above = 0, leftC = 0;
		for (int i = 0; i < w4; i++)
		{
			if (x4 + i < maxX4)
			{
				above |= this.aboveLevelContext[plane][x4 + i];
				above |= this.aboveDcContext[plane][x4 + i];
			}
		}

		for (int i = 0; i < h4; i++)
		{
			if (y4 + i < maxY4)
			{
				leftC |= this.leftLevelContext[plane][y4 + i];
				leftC |= this.leftDcContext[plane][y4 + i];
			}
		}

		int ctx = (above != 0 ? 1 : 0) + (leftC != 0 ? 1 : 0) + 7;
		if (bw * bh > w * h)
		{
			ctx += 3;
		}

		return ctx;
	}

	private int CoeffBaseEobCtx(int c, int bwl, int height)
	{
		// get_coeff_base_ctx( ..., isEob = 1 ) - SIG_COEF_CONTEXTS + SIG_COEF_CONTEXTS_EOB.
		if (c == 0)
		{
			return 0;
		}

		if (c <= (height << bwl) / 8)
		{
			return 1;
		}

		if (c <= (height << bwl) / 4)
		{
			return 2;
		}

		return 3;
	}

	private int CoeffBaseCtx(int txSz, int bwl, int height, int txClass, int pos)
	{
		int width = 1 << bwl;
		int row = pos >> bwl;
		int col = pos - (row << bwl);
		int mag = 0;
		int[] q = this.quant;
		for (int idx = 0; idx < SIG_REF_DIFF_OFFSET_NUM; idx++)
		{
			int refRow = row + Av1Tables.SigRefDiffOffset[((txClass * SIG_REF_DIFF_OFFSET_NUM) + idx) * 2];
			int refCol = col + Av1Tables.SigRefDiffOffset[(((txClass * SIG_REF_DIFF_OFFSET_NUM) + idx) * 2) + 1];
			if (refRow >= 0 && refCol >= 0 && refRow < height && refCol < width)
			{
				mag += Math.Min(Math.Abs(q[(refRow << bwl) + refCol]), 3);
			}
		}

		int ctx = Math.Min((mag + 1) >> 1, 4);
		if (txClass == TX_CLASS_2D)
		{
			if (row == 0 && col == 0)
			{
				return 0;
			}

			return ctx + Av1Tables.CoeffBaseCtxOffset[(((txSz * 5) + Math.Min(row, 4)) * 5) + Math.Min(col, 4)];
		}

		int index = txClass == TX_CLASS_VERT ? row : col;
		return ctx + Av1Tables.CoeffBasePosCtxOffset[Math.Min(index, 2)];
	}

	private int CoeffBrCtx(int bwl, int txh, int txClass, int pos)
	{
		int txw = 1 << bwl;
		int row = pos >> bwl;
		int col = pos - (row << bwl);
		int mag = 0;
		int[] q = this.quant;
		for (int idx = 0; idx < 3; idx++)
		{
			int refRow = row + Av1Tables.MagRefOffsetWithTxClass[((txClass * 3) + idx) * 2];
			int refCol = col + Av1Tables.MagRefOffsetWithTxClass[(((txClass * 3) + idx) * 2) + 1];
			if (refRow >= 0 && refCol >= 0 && refRow < txh && refCol < (1 << bwl))
			{
				mag += Math.Min(q[(refRow * txw) + refCol], COEFF_BASE_RANGE + NUM_BASE_LEVELS + 1);
			}
		}

		mag = Math.Min((mag + 1) >> 1, 6);
		if (pos == 0)
		{
			return mag;
		}

		if (txClass == 0)
		{
			return row < 2 && col < 2 ? mag + 7 : mag + 14;
		}

		if (txClass == 1)
		{
			return col == 0 ? mag + 7 : mag + 14;
		}

		return row == 0 ? mag + 7 : mag + 14;
	}

	private int DcSignCtx(int plane, int x4, int y4, int w4, int h4)
	{
		int maxX4 = this.f.MiCols, maxY4 = this.f.MiRows;
		if (plane > 0)
		{
			maxX4 >>= this.SubX;
			maxY4 >>= this.SubY;
		}

		int dcSign = 0;
		for (int k = 0; k < w4; k++)
		{
			if (x4 + k < maxX4)
			{
				int sign = this.aboveDcContext[plane][x4 + k];
				dcSign += sign == 1 ? -1 : sign == 2 ? 1 : 0;
			}
		}

		for (int k = 0; k < h4; k++)
		{
			if (y4 + k < maxY4)
			{
				int sign = this.leftDcContext[plane][y4 + k];
				dcSign += sign == 1 ? -1 : sign == 2 ? 1 : 0;
			}
		}

		return dcSign < 0 ? 1 : dcSign > 0 ? 2 : 0;
	}

	private void PaletteModeInfo()
	{
		Av1Block b = this.b;
		int bsizeCtx = Av1Tables.MiWidthLog2[b.MiSize] + Av1Tables.MiHeightLog2[b.MiSize] - 2;
		if (b.YMode == DC_PRED)
		{
			int ctx = 0;
			if (b.AvailU && this.f.PaletteSizes[this.f.Mi(b.MiRow - 1, b.MiCol) * 2] > 0)
			{
				ctx++;
			}

			if (b.AvailL && this.f.PaletteSizes[this.f.Mi(b.MiRow, b.MiCol - 1) * 2] > 0)
			{
				ctx++;
			}

			if (this.S(this.C.PaletteYMode, ((bsizeCtx * 3) + ctx) * 3, 2) != 0)
			{
				b.PaletteSizeY = this.S(this.C.PaletteYSize, bsizeCtx * 8, 7) + 2;
				this.ReadPaletteColors(0, b.PaletteSizeY, b.PaletteColorsY, true);
			}
		}

		if (b.HasChroma && b.UVMode == DC_PRED)
		{
			if (this.S(this.C.PaletteUVMode, (b.PaletteSizeY > 0 ? 1 : 0) * 3, 2) != 0)
			{
				b.PaletteSizeUV = this.S(this.C.PaletteUVSize, bsizeCtx * 8, 7) + 2;
				this.ReadPaletteColors(1, b.PaletteSizeUV, b.PaletteColorsU, false);

				if (this.L(1) != 0)
				{
					int minBits = this.BitDepth - 4;
					int maxVal = 1 << this.BitDepth;
					int paletteBits = minBits + this.L(2);
					b.PaletteColorsV[0] = (ushort)this.L(this.BitDepth);
					for (int idx = 1; idx < b.PaletteSizeUV; idx++)
					{
						int delta = this.L(paletteBits);
						if (delta != 0 && this.L(1) != 0)
						{
							delta = -delta;
						}

						int val = b.PaletteColorsV[idx - 1] + delta;
						if (val < 0)
						{
							val += maxVal;
						}

						if (val >= maxVal)
						{
							val -= maxVal;
						}

						b.PaletteColorsV[idx] = (ushort)this.Clip1(val);
					}
				}
				else
				{
					for (int idx = 0; idx < b.PaletteSizeUV; idx++)
					{
						b.PaletteColorsV[idx] = (ushort)this.L(this.BitDepth);
					}
				}
			}
		}
	}

	/// <summary>Reads the colors of the Y palette (isY) or of the U palette.</summary>
	private void ReadPaletteColors(int plane, int size, ushort[] colors, bool isY)
	{
		int cacheN = this.GetPaletteCache(plane);
		int idx = 0;
		for (int i = 0; i < cacheN && idx < size; i++)
		{
			if (this.L(1) != 0)
			{
				colors[idx++] = this.paletteCache[i];
			}
		}

		if (idx < size)
		{
			colors[idx++] = (ushort)this.L(this.BitDepth);
		}

		int paletteBits = 0;
		if (idx < size)
		{
			int minBits = this.BitDepth - 3;
			paletteBits = minBits + this.L(2);
		}

		while (idx < size)
		{
			int delta = this.L(paletteBits);
			if (isY)
			{
				delta++;
			}

			colors[idx] = (ushort)this.Clip1(colors[idx - 1] + delta);
			int range = (1 << this.BitDepth) - colors[idx] - (isY ? 1 : 0);
			paletteBits = Math.Min(paletteBits, CeilLog2(range));
			idx++;
		}

		Array.Sort(colors, 0, size);
	}

	private int GetPaletteCache(int plane)
	{
		Av1Block b = this.b;
		int aboveN = 0;
		if (((b.MiRow * MI_SIZE) % 64) != 0)
		{
			aboveN = this.f.PaletteSizes[(this.f.Mi(b.MiRow - 1, b.MiCol) * 2) + plane];
		}

		int leftN = 0;
		if (b.AvailL)
		{
			leftN = this.f.PaletteSizes[(this.f.Mi(b.MiRow, b.MiCol - 1) * 2) + plane];
		}

		int aboveBase = ((this.f.Mi(b.MiRow - 1, b.MiCol) * 2) + plane) * 8;
		int leftBase = b.AvailL ? ((this.f.Mi(b.MiRow, b.MiCol - 1) * 2) + plane) * 8 : 0;
		int aboveIdx = 0, leftIdx = 0, n = 0;
		ushort[] colors = this.f.PaletteColors;
		while (aboveIdx < aboveN && leftIdx < leftN)
		{
			ushort aboveC = colors[aboveBase + aboveIdx];
			ushort leftC = colors[leftBase + leftIdx];
			if (leftC < aboveC)
			{
				if (n == 0 || leftC != this.paletteCache[n - 1])
				{
					this.paletteCache[n++] = leftC;
				}

				leftIdx++;
			}
			else
			{
				if (n == 0 || aboveC != this.paletteCache[n - 1])
				{
					this.paletteCache[n++] = aboveC;
				}

				aboveIdx++;
				if (leftC == aboveC)
				{
					leftIdx++;
				}
			}
		}

		while (aboveIdx < aboveN)
		{
			ushort val = colors[aboveBase + aboveIdx++];
			if (n == 0 || val != this.paletteCache[n - 1])
			{
				this.paletteCache[n++] = val;
			}
		}

		while (leftIdx < leftN)
		{
			ushort val = colors[leftBase + leftIdx++];
			if (n == 0 || val != this.paletteCache[n - 1])
			{
				this.paletteCache[n++] = val;
			}
		}

		return n;
	}

	private void PaletteTokens()
	{
		Av1Block b = this.b;
		int blockHeight = BlockHeight(b.MiSize);
		int blockWidth = BlockWidth(b.MiSize);
		int onscreenHeight = Math.Min(blockHeight, (this.f.MiRows - b.MiRow) * MI_SIZE);
		int onscreenWidth = Math.Min(blockWidth, (this.f.MiCols - b.MiCol) * MI_SIZE);
		if (b.PaletteSizeY != 0)
		{
			this.ReadColorMap(b.ColorMapY, b.PaletteSizeY, this.C.PaletteYColor, blockWidth, blockHeight, onscreenWidth, onscreenHeight);
		}

		if (b.PaletteSizeUV != 0)
		{
			blockHeight >>= this.SubY;
			blockWidth >>= this.SubX;
			onscreenHeight >>= this.SubY;
			onscreenWidth >>= this.SubX;
			if (blockWidth < 4)
			{
				blockWidth += 2;
				onscreenWidth += 2;
			}

			if (blockHeight < 4)
			{
				blockHeight += 2;
				onscreenHeight += 2;
			}

			this.ReadColorMap(b.ColorMapUV, b.PaletteSizeUV, this.C.PaletteUVColor, blockWidth, blockHeight, onscreenWidth, onscreenHeight);
		}
	}

	private void ReadColorMap(byte[] map, int n, ushort[][] colorCdfs, int blockWidth, int blockHeight, int onscreenWidth, int onscreenHeight)
	{
		const int Stride = Av1Block.ColorMapStride;
		map[0] = (byte)this.NS(n);
		ushort[] cdf = colorCdfs[n - 2];
		for (int i = 1; i < onscreenHeight + onscreenWidth - 1; i++)
		{
			for (int j = Math.Min(i, onscreenWidth - 1); j >= Math.Max(0, i - onscreenHeight + 1); j--)
			{
				this.GetPaletteColorContext(map, i - j, j, n);
				int ctx = Av1Tables.PaletteColorContext[this.colorContextHash];
				int idx = this.S(cdf, ctx * (n + 1), n);
				map[((i - j) * Stride) + j] = (byte)this.colorOrder[idx];
			}
		}

		for (int i = 0; i < onscreenHeight; i++)
		{
			for (int j = onscreenWidth; j < blockWidth; j++)
			{
				map[(i * Stride) + j] = map[(i * Stride) + onscreenWidth - 1];
			}
		}

		for (int i = onscreenHeight; i < blockHeight; i++)
		{
			for (int j = 0; j < blockWidth; j++)
			{
				map[(i * Stride) + j] = map[((onscreenHeight - 1) * Stride) + j];
			}
		}
	}

	private void GetPaletteColorContext(byte[] colorMap, int r, int c, int n)
	{
		const int Stride = Av1Block.ColorMapStride;
		int[] sc = this.scores;
		for (int i = 0; i < PALETTE_COLORS; i++)
		{
			sc[i] = 0;
			this.colorOrder[i] = i;
		}

		if (c > 0)
		{
			sc[colorMap[(r * Stride) + c - 1]] += 2;
		}

		if (r > 0 && c > 0)
		{
			sc[colorMap[((r - 1) * Stride) + c - 1]] += 1;
		}

		if (r > 0)
		{
			sc[colorMap[((r - 1) * Stride) + c]] += 2;
		}

		for (int i = 0; i < PALETTE_NUM_NEIGHBORS; i++)
		{
			int maxScore = sc[i];
			int maxIdx = i;
			for (int j = i + 1; j < n; j++)
			{
				if (sc[j] > maxScore)
				{
					maxScore = sc[j];
					maxIdx = j;
				}
			}

			if (maxIdx != i)
			{
				maxScore = sc[maxIdx];
				int maxColorOrder = this.colorOrder[maxIdx];
				for (int k = maxIdx; k > i; k--)
				{
					sc[k] = sc[k - 1];
					this.colorOrder[k] = this.colorOrder[k - 1];
				}

				sc[i] = maxScore;
				this.colorOrder[i] = maxColorOrder;
			}
		}

		this.colorContextHash = 0;
		for (int i = 0; i < PALETTE_NUM_NEIGHBORS; i++)
		{
			this.colorContextHash += sc[i] * Av1Tables.PaletteColorHashMultipliers[i];
		}
	}

	private void ReadLr(int r, int c, int bSize)
	{
		if (this.hdr.AllowIntrabc)
		{
			return;
		}

		int w = Av1Tables.Num4x4BlocksWide[bSize];
		int h = Av1Tables.Num4x4BlocksHigh[bSize];
		for (int plane = 0; plane < this.f.NumPlanes; plane++)
		{
			if (this.hdr.FrameRestorationType[plane] == Av1FrameHeader.RestoreNone || this.f.Lr[plane] is not { } lr)
			{
				continue;
			}

			int subX = plane == 0 ? 0 : this.SubX;
			int subY = plane == 0 ? 0 : this.SubY;
			int unitSize = lr.UnitSize;
			int unitRows = lr.UnitRows;
			int unitCols = lr.UnitCols;
			int unitRowStart = ((r * (MI_SIZE >> subY)) + unitSize - 1) / unitSize;
			int unitRowEnd = Math.Min(unitRows, (((r + h) * (MI_SIZE >> subY)) + unitSize - 1) / unitSize);
			int numerator, denominator;
			if (this.hdr.UseSuperres)
			{
				numerator = (MI_SIZE >> subX) * this.hdr.SuperresDenom;
				denominator = unitSize * SUPERRES_NUM;
			}
			else
			{
				numerator = MI_SIZE >> subX;
				denominator = unitSize;
			}

			int unitColStart = ((c * numerator) + denominator - 1) / denominator;
			int unitColEnd = Math.Min(unitCols, (((c + w) * numerator) + denominator - 1) / denominator);
			for (int unitRow = unitRowStart; unitRow < unitRowEnd; unitRow++)
			{
				for (int unitCol = unitColStart; unitCol < unitColEnd; unitCol++)
				{
					this.ReadLrUnit(plane, lr, unitRow, unitCol);
				}
			}
		}
	}

	private void ReadLrUnit(int plane, Av1LrPlane lr, int unitRow, int unitCol)
	{
		int type = this.hdr.FrameRestorationType[plane];
		int restorationType;
		if (type == Av1FrameHeader.RestoreWiener)
		{
			restorationType = this.S(this.C.UseWiener, 0, 2) != 0 ? Av1FrameHeader.RestoreWiener : Av1FrameHeader.RestoreNone;
		}
		else if (type == Av1FrameHeader.RestoreSgrproj)
		{
			restorationType = this.S(this.C.UseSgrproj, 0, 2) != 0 ? Av1FrameHeader.RestoreSgrproj : Av1FrameHeader.RestoreNone;
		}
		else
		{
			restorationType = this.S(this.C.RestorationType, 0, 3);
		}

		int unit = (unitRow * lr.UnitCols) + unitCol;
		lr.Type[unit] = (byte)restorationType;
		if (restorationType == Av1FrameHeader.RestoreWiener)
		{
			for (int pass = 0; pass < 2; pass++)
			{
				int firstCoeff;
				if (plane != 0)
				{
					firstCoeff = 1;
					lr.Wiener[((unit * 2) + pass) * 3] = 0;
				}
				else
				{
					firstCoeff = 0;
				}

				for (int j = firstCoeff; j < 3; j++)
				{
					int min = Av1Tables.WienerTapsMin[j];
					int max = Av1Tables.WienerTapsMax[j];
					int k = Av1Tables.WienerTapsK[j];
					int v = this.DecodeSignedSubexpWithRefBool(min, max + 1, k, this.refLrWiener[plane, pass, j]);
					lr.Wiener[(((unit * 2) + pass) * 3) + j] = (short)v;
					this.refLrWiener[plane, pass, j] = v;
				}
			}
		}
		else if (restorationType == Av1FrameHeader.RestoreSgrproj)
		{
			int set = this.L(SGRPROJ_PARAMS_BITS);
			lr.SgrSet[unit] = (byte)set;
			for (int i = 0; i < 2; i++)
			{
				int radius = Av1Tables.SgrParams[(set * 4) + (i * 2)];
				int min = Av1Tables.SgrprojXqdMin[i];
				int max = Av1Tables.SgrprojXqdMax[i];
				int v;
				if (radius != 0)
				{
					v = this.DecodeSignedSubexpWithRefBool(min, max + 1, SGRPROJ_PRJ_SUBEXP_K, this.refSgrXqd[plane, i]);
				}
				else
				{
					v = 0;
					if (i == 1)
					{
						v = MathCompat.Clamp((1 << SGRPROJ_PRJ_BITS) - this.refSgrXqd[plane, 0], min, max);
					}
				}

				lr.SgrXqd[(unit * 2) + i] = (short)v;
				this.refSgrXqd[plane, i] = v;
			}
		}
	}

	private int DecodeSignedSubexpWithRefBool(int low, int high, int k, int r)
	{
		int x = this.DecodeUnsignedSubexpWithRefBool(high - low, k, r - low);
		return x + low;
	}

	private int DecodeUnsignedSubexpWithRefBool(int mx, int k, int r)
	{
		int v = this.DecodeSubexpBool(mx, k);
		return (r << 1) <= mx ? InverseRecenter(r, v) : mx - 1 - InverseRecenter(mx - 1 - r, v);
	}

	private int DecodeSubexpBool(int numSyms, int k)
	{
		int i = 0, mk = 0;
		while (true)
		{
			int b2 = i != 0 ? k + i - 1 : k;
			int a = 1 << b2;
			if (numSyms <= mk + (3 * a))
			{
				return this.NS(numSyms - mk) + mk;
			}

			if (this.L(1) != 0)
			{
				i++;
				mk += a;
			}
			else
			{
				return this.L(b2) + mk;
			}
		}
	}

	private static int InverseRecenter(int r, int v)
	{
		if (v > 2 * r)
		{
			return v;
		}

		return (v & 1) != 0 ? r - ((v + 1) >> 1) : r + (v >> 1);
	}
}
