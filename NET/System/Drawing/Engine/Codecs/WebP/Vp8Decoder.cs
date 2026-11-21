// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>
/// Decodes a VP8 key frame (RFC 6386), the lossy bit stream of WebP, into Y'CbCr 4:2:0 planes.
/// </summary>
/// <remarks>
/// Implements the frame header (segmentation, loop filter deltas, token partitions, quantizer deltas, token probability
/// updates), the per-macroblock modes (all 16×16, chroma and 4×4 intra modes with their contexts), token decoding,
/// dequantization, the inverse WHT/DCT, and the normal and simple loop filters. Interframes are rejected: WebP only
/// uses key frames.
/// </remarks>
[SkipLocalsInit]
internal sealed class Vp8Decoder
{
	private readonly byte[] data;
	private readonly byte[] tokenProbabilities = Vp8Tables.DefaultCoefficientProbabilities.ToArray();
	private readonly short[] coefficients = new short[25 * 16];
	private readonly short[][] quantizers = new short[4][];
	private readonly int[] segmentFilterLevel = new int[4];
	private readonly int[] segmentQuantizer = new int[4];
	private readonly int[] segmentLoopFilter = new int[4];
	private readonly byte[] segmentProbabilities = { 255, 255, 255 };
	private readonly int[] refLoopFilterDelta = new int[4];
	private readonly int[] modeLoopFilterDelta = new int[4];
	private Vp8BoolDecoder[] partitions = Array.Empty<Vp8BoolDecoder>();
	private bool segmentationEnabled;
	private bool updateSegmentMap;
	private bool segmentAbsolute;
	private bool simpleFilter;
	private int filterLevel;
	private int sharpness;
	private bool loopFilterDeltas;
	private bool noSkipCoefficients;
	private int skipProbability;

	private Vp8Decoder(byte[] data)
	{
		this.data = data;
	}

	/// <summary>Reads the frame tag and key frame header and returns the frame size.</summary>
	/// <param name="data">The VP8 chunk payload.</param>
	/// <param name="width">Receives the width.</param>
	/// <param name="height">Receives the height.</param>
	public static void ReadHeader(ReadOnlySpan<byte> data, out int width, out int height)
	{
		if (data.Length < 10)
		{
			throw new InvalidDataException("The VP8 frame header is truncated.");
		}

		int tag = data[0] | (data[1] << 8) | (data[2] << 16);
		if ((tag & 1) != 0)
		{
			throw new InvalidDataException("The VP8 frame is not a key frame.");
		}

		if (((tag >> 1) & 7) > 3)
		{
			throw new InvalidDataException("The VP8 frame has an unknown version.");
		}

		if (data[3] != 0x9D || data[4] != 0x01 || data[5] != 0x2A)
		{
			throw new InvalidDataException("The VP8 start code is missing.");
		}

		// The scale bits (top two of each size) only ask for upscaling on display and are ignored, like other WebP readers.
		width = (data[6] | (data[7] << 8)) & 0x3FFF;
		height = (data[8] | (data[9] << 8)) & 0x3FFF;
		if (width == 0 || height == 0)
		{
			throw new InvalidDataException("The VP8 frame has no pixels.");
		}
	}

	/// <summary>Decodes a VP8 chunk payload.</summary>
	/// <param name="data">The bytes.</param>
	/// <param name="offset">The offset of the payload.</param>
	/// <param name="length">The payload length.</param>
	/// <param name="limits">The limits.</param>
	/// <returns>The reconstructed, loop-filtered planes.</returns>
	public static Vp8Frame Decode(byte[] data, int offset, int length, CodecLimits limits)
	{
		ReadHeader(data.AsSpan(offset, length), out int width, out int height);
		Common.CodecGuard.CheckDimensions(width, height, limits);
		int tag = data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16);
		int firstPartitionSize = tag >> 5;
		if (firstPartitionSize > length - 10)
		{
			throw new InvalidDataException("The VP8 first partition is truncated.");
		}

		var decoder = new Vp8Decoder(data);
		var frame = new Vp8Frame(width, height);
		var header = new Vp8BoolDecoder(data, offset + 10, firstPartitionSize);
		decoder.ParseHeader(header, offset + 10 + firstPartitionSize, length - 10 - firstPartitionSize);
		decoder.DecodeMacroblocks(header, frame);
		decoder.Filter(frame);
		return frame;
	}

	private static int Clip(int v, int max) => v < 0 ? 0 : v > max ? max : v;

	private void ParseHeader(Vp8BoolDecoder br, int partitionsOffset, int partitionsLength)
	{
		br.ReadLiteral(1); // colour space: only 0 (BT.601) is defined; output conversion ignores it.
		br.ReadLiteral(1); // clamping type: the decoder always clamps.
		this.segmentationEnabled = br.ReadBit(128) != 0;
		if (this.segmentationEnabled)
		{
			this.updateSegmentMap = br.ReadBit(128) != 0;
			if (br.ReadBit(128) != 0)
			{
				this.segmentAbsolute = br.ReadBit(128) != 0;
				for (int i = 0; i < 4; i++)
				{
					this.segmentQuantizer[i] = br.ReadOptionalSigned(7);
				}

				for (int i = 0; i < 4; i++)
				{
					this.segmentLoopFilter[i] = br.ReadOptionalSigned(6);
				}
			}

			if (this.updateSegmentMap)
			{
				for (int i = 0; i < 3; i++)
				{
					this.segmentProbabilities[i] = br.ReadBit(128) != 0 ? (byte)br.ReadLiteral(8) : (byte)255;
				}
			}
		}

		this.simpleFilter = br.ReadBit(128) != 0;
		this.filterLevel = br.ReadLiteral(6);
		this.sharpness = br.ReadLiteral(3);
		this.loopFilterDeltas = br.ReadBit(128) != 0;
		if (this.loopFilterDeltas && br.ReadBit(128) != 0)
		{
			for (int i = 0; i < 4; i++)
			{
				this.refLoopFilterDelta[i] = br.ReadOptionalSigned(6);
			}

			for (int i = 0; i < 4; i++)
			{
				this.modeLoopFilterDelta[i] = br.ReadOptionalSigned(6);
			}
		}

		this.SetupPartitions(br.ReadLiteral(2), partitionsOffset, partitionsLength);

		int yac = br.ReadLiteral(7);
		int ydcDelta = br.ReadOptionalSigned(4);
		int y2dcDelta = br.ReadOptionalSigned(4);
		int y2acDelta = br.ReadOptionalSigned(4);
		int uvdcDelta = br.ReadOptionalSigned(4);
		int uvacDelta = br.ReadOptionalSigned(4);
		ReadOnlySpan<short> dcTable = Vp8Tables.DcQuantizer;
		ReadOnlySpan<short> acTable = Vp8Tables.AcQuantizer;
		for (int s = 0; s < 4; s++)
		{
			int q = yac;
			int level = this.filterLevel;
			if (this.segmentationEnabled)
			{
				q = this.segmentAbsolute ? this.segmentQuantizer[s] : q + this.segmentQuantizer[s];
				level = this.segmentAbsolute ? this.segmentLoopFilter[s] : level + this.segmentLoopFilter[s];
			}

			q = Clip(q, 127);
			this.segmentFilterLevel[s] = Clip(level, 63);

			// Order: Y1 DC, Y1 AC, Y2 DC, Y2 AC, UV DC, UV AC.
			short[] factors = new short[6];
			factors[0] = dcTable[Clip(q + ydcDelta, 127)];
			factors[1] = acTable[q];
			factors[2] = (short)(dcTable[Clip(q + y2dcDelta, 127)] * 2);
			factors[3] = (short)Math.Max(acTable[Clip(q + y2acDelta, 127)] * 155 / 100, 8);
			factors[4] = (short)Math.Min((int)dcTable[Clip(q + uvdcDelta, 127)], 132);
			factors[5] = acTable[Clip(q + uvacDelta, 127)];
			this.quantizers[s] = factors;
		}

		br.ReadLiteral(1); // refresh_entropy_probs: irrelevant for a single frame.
		ReadOnlySpan<byte> update = Vp8Tables.CoefficientUpdateProbabilities;
		for (int i = 0; i < Vp8Tables.TokenTableSize; i++)
		{
			if (br.ReadBit(update[i]) != 0)
			{
				this.tokenProbabilities[i] = (byte)br.ReadLiteral(8);
			}
		}

		this.noSkipCoefficients = br.ReadBit(128) != 0;
		this.skipProbability = this.noSkipCoefficients ? br.ReadLiteral(8) : 0;
	}

	private void SetupPartitions(int log2Count, int offset, int length)
	{
		int count = 1 << log2Count;
		int table = 3 * (count - 1);
		if (length < table)
		{
			throw new InvalidDataException("The VP8 partition table is truncated.");
		}

		this.partitions = new Vp8BoolDecoder[count];
		int start = offset + table;
		int end = offset + length;
		for (int i = 0; i < count; i++)
		{
			int size;
			if (i < count - 1)
			{
				int p = offset + (3 * i);
				size = this.data[p] | (this.data[p + 1] << 8) | (this.data[p + 2] << 16);
				size = Math.Min(size, end - start);
			}
			else
			{
				size = end - start;
			}

			this.partitions[i] = new Vp8BoolDecoder(this.data, start, size);
			start += size;
		}
	}

	private void DecodeMacroblocks(Vp8BoolDecoder br, Vp8Frame frame)
	{
		int mbw = frame.MacroblocksWide;
		int mbh = frame.MacroblocksHigh;
		byte[] intraTop = new byte[mbw * 4];
		Span<byte> intraLeft = stackalloc byte[4];
		byte[] nzTop = new byte[mbw * 9];
		Span<byte> nzLeft = stackalloc byte[9];
		Span<byte> bModes = stackalloc byte[16];
		Span<byte> aboveRight = stackalloc byte[4];
		ReadOnlySpan<byte> bmodeProbabilities = Vp8Tables.KeyFrameBModeProbabilities;
		byte[] y = frame.Y;
		byte[] u = frame.U;
		byte[] v = frame.V;
		int ys = frame.YStride;
		int uvs = frame.UVStride;
		short[] coeffs = this.coefficients;
		for (int my = 0; my < mbh; my++)
		{
			intraLeft.Clear();
			nzLeft.Clear();
			Vp8BoolDecoder tokens = this.partitions[my & (this.partitions.Length - 1)];
			for (int mx = 0; mx < mbw; mx++)
			{
				int segment = 0;
				if (this.updateSegmentMap)
				{
					segment = br.ReadBit(this.segmentProbabilities[0]) == 0
						? br.ReadBit(this.segmentProbabilities[1])
						: 2 + br.ReadBit(this.segmentProbabilities[2]);
				}

				bool skip = this.noSkipCoefficients && br.ReadBit(this.skipProbability) != 0;
				int yMode;
				if (br.ReadBit(145) == 0)
				{
					yMode = Vp8Intra.BPred;
					for (int by = 0; by < 4; by++)
					{
						int left = intraLeft[by];
						for (int bx = 0; bx < 4; bx++)
						{
							int above = intraTop[(mx * 4) + bx];
							int p = ((above * 10) + left) * 9;
							int mode = ReadBMode(br, bmodeProbabilities.Slice(p, 9));
							bModes[(by * 4) + bx] = (byte)mode;
							intraTop[(mx * 4) + bx] = (byte)mode;
							left = mode;
						}

						intraLeft[by] = (byte)left;
					}
				}
				else
				{
					yMode = br.ReadBit(156) == 0
						? (br.ReadBit(163) == 0 ? Vp8Intra.DcPred : Vp8Intra.VPred)
						: (br.ReadBit(128) == 0 ? Vp8Intra.HPred : Vp8Intra.TmPred);
					byte implied = yMode switch
					{
						Vp8Intra.VPred => Vp8Intra.BVe,
						Vp8Intra.HPred => Vp8Intra.BHe,
						Vp8Intra.TmPred => Vp8Intra.BTm,
						_ => Vp8Intra.BDc,
					};
					intraTop.AsSpan(mx * 4, 4).Fill(implied);
					intraLeft.Fill(implied);
				}

				int uvMode = br.ReadBit(142) == 0
					? Vp8Intra.DcPred
					: br.ReadBit(114) == 0 ? Vp8Intra.VPred : br.ReadBit(183) == 0 ? Vp8Intra.HPred : Vp8Intra.TmPred;

				// Residual tokens. nz bits: 0-15 luma blocks, 16-19 U, 20-23 V, 24 Y2 present with coefficients.
				Span<byte> top = nzTop.AsSpan(mx * 9, 9);
				int nonZero = 0;
				Array.Clear(coeffs, 0, coeffs.Length);
				if (!skip)
				{
					nonZero = this.DecodeResiduals(tokens, yMode != Vp8Intra.BPred, this.quantizers[segment], top, nzLeft);
				}
				else
				{
					// A skipped macroblock leaves empty contexts; the Y2 context only changes when the macroblock has a Y2 block.
					top.Slice(0, 8).Clear();
					nzLeft.Slice(0, 8).Clear();
					if (yMode != Vp8Intra.BPred)
					{
						top[8] = 0;
						nzLeft[8] = 0;
					}
				}

				// Loop filter parameters.
				int level = this.segmentFilterLevel[segment];
				if (this.loopFilterDeltas)
				{
					level += this.refLoopFilterDelta[0];
					if (yMode == Vp8Intra.BPred)
					{
						level += this.modeLoopFilterDelta[0];
					}

					level = Clip(level, 63);
				}

				int mb = (my * mbw) + mx;
				frame.FilterLevels[mb] = (byte)level;
				frame.InnerEdges[mb] = yMode == Vp8Intra.BPred || nonZero != 0;

				// Reconstruction: prediction plus residue.
				int yOffset = frame.YOrigin + (my * 16 * ys) + (mx * 16);
				if (yMode == Vp8Intra.BPred)
				{
					int rowAbove = yOffset - ys;
					if (my == 0)
					{
						aboveRight.Fill(127);
					}
					else if (mx < mbw - 1)
					{
						y.AsSpan(rowAbove + 16, 4).CopyTo(aboveRight);
					}
					else
					{
						aboveRight.Fill(y[rowAbove + 15]);
					}

					for (int n = 0; n < 16; n++)
					{
						int bx = n & 3;
						int by = n >> 2;
						int offset = yOffset + (by * 4 * ys) + (bx * 4);
						ReadOnlySpan<byte> ar = bx == 3 ? aboveRight : y.AsSpan(offset - ys + 4, 4);
						Vp8Intra.PredictSubblock(bModes[n], y, offset, ys, ar, y, offset, ys);
						AddResidual(coeffs.AsSpan(n * 16, 16), (nonZero >> n) & 1, y, offset, ys);
					}
				}
				else
				{
					Vp8Intra.PredictBlock(yMode, 16, y, yOffset, ys, my > 0, mx > 0, y, yOffset, ys);
					if (nonZero != 0)
					{
						for (int n = 0; n < 16; n++)
						{
							int offset = yOffset + ((n >> 2) * 4 * ys) + ((n & 3) * 4);
							AddResidual(coeffs.AsSpan(n * 16, 16), (nonZero >> n) & 1, y, offset, ys);
						}
					}
				}

				int uvOffset = frame.UVOrigin + (my * 8 * uvs) + (mx * 8);
				Vp8Intra.PredictBlock(uvMode, 8, u, uvOffset, uvs, my > 0, mx > 0, u, uvOffset, uvs);
				Vp8Intra.PredictBlock(uvMode, 8, v, uvOffset, uvs, my > 0, mx > 0, v, uvOffset, uvs);
				if (nonZero != 0)
				{
					for (int n = 0; n < 4; n++)
					{
						int offset = uvOffset + ((n >> 1) * 4 * uvs) + ((n & 1) * 4);
						AddResidual(coeffs.AsSpan((16 + n) * 16, 16), (nonZero >> (16 + n)) & 1, u, offset, uvs);
						AddResidual(coeffs.AsSpan((20 + n) * 16, 16), (nonZero >> (20 + n)) & 1, v, offset, uvs);
					}
				}
			}
		}
	}

	/// <summary>Adds a block's residue: nothing for an empty block, else the inverse DCT (DC only when the AC coefficients are 0).</summary>
	private static void AddResidual(ReadOnlySpan<short> block, int hasAc, byte[] plane, int offset, int stride)
	{
		if (hasAc != 0)
		{
			Vp8Transforms.InverseDctAdd(block, plane, offset, stride);
		}
		else if (block[0] != 0)
		{
			Vp8Transforms.InverseDcAdd(block[0], plane, offset, stride);
		}
	}

	private static int ReadBMode(Vp8BoolDecoder br, ReadOnlySpan<byte> p)
	{
		if (br.ReadBit(p[0]) == 0)
		{
			return Vp8Intra.BDc;
		}

		if (br.ReadBit(p[1]) == 0)
		{
			return Vp8Intra.BTm;
		}

		if (br.ReadBit(p[2]) == 0)
		{
			return Vp8Intra.BVe;
		}

		if (br.ReadBit(p[3]) == 0)
		{
			if (br.ReadBit(p[4]) == 0)
			{
				return Vp8Intra.BHe;
			}

			return br.ReadBit(p[5]) == 0 ? Vp8Intra.BRd : Vp8Intra.BVr;
		}

		if (br.ReadBit(p[6]) == 0)
		{
			return Vp8Intra.BLd;
		}

		if (br.ReadBit(p[7]) == 0)
		{
			return Vp8Intra.BVl;
		}

		return br.ReadBit(p[8]) == 0 ? Vp8Intra.BHd : Vp8Intra.BHu;
	}

	/// <summary>
	/// Decodes the residual tokens of one macroblock into <see cref="coefficients"/> (dequantized, raster order per
	/// block; for a macroblock with Y2 the inverse WHT fills the luma DCs). Returns a mask: bit n (0-23) is set when
	/// block n has AC coefficients (needs the full inverse DCT), bit 24 when any coefficient was coded at all.
	/// </summary>
	private int DecodeResiduals(Vp8BoolDecoder br, bool hasY2, short[] q, Span<byte> top, Span<byte> left)
	{
		short[] coeffs = this.coefficients;
		int mask = 0;
		int firstLuma = 0;
		int lumaType = 3;
		if (hasY2)
		{
			Span<short> y2 = coeffs.AsSpan(24 * 16, 16);
			int ctx = top[8] + left[8];
			int last = this.DecodeBlock(br, 1, ctx, 0, q[2], q[3], y2);
			top[8] = left[8] = (byte)(last > 0 ? 1 : 0);
			if (last > 0)
			{
				mask |= 1 << 24;
				Span<short> dcs = stackalloc short[16];
				if (last > 1)
				{
					Vp8Transforms.InverseWalsh(y2, dcs);
				}
				else
				{
					// Only the DC of the WHT: every output is (dc + 3) >> 3.
					dcs.Fill((short)((y2[0] + 3) >> 3));
				}

				for (int n = 0; n < 16; n++)
				{
					coeffs[n * 16] = dcs[n];
				}
			}

			firstLuma = 1;
			lumaType = 0;
		}

		for (int n = 0; n < 16; n++)
		{
			int bx = n & 3;
			int by = n >> 2;
			int ctx = top[bx] + left[by];
			int last = this.DecodeBlock(br, lumaType, ctx, firstLuma, q[0], q[1], coeffs.AsSpan(n * 16, 16));
			bool coded = last > firstLuma;
			top[bx] = left[by] = (byte)(coded ? 1 : 0);
			if (coded)
			{
				mask |= 1 << 24;
			}

			if (last > 1)
			{
				mask |= 1 << n;
			}
		}

		for (int plane = 0; plane < 2; plane++)
		{
			int baseIndex = 4 + (plane * 2);
			for (int n = 0; n < 4; n++)
			{
				int bx = n & 1;
				int by = n >> 1;
				int ctx = top[baseIndex + bx] + left[baseIndex + by];
				int block = 16 + (plane * 4) + n;
				int last = this.DecodeBlock(br, 2, ctx, 0, q[4], q[5], coeffs.AsSpan(block * 16, 16));
				top[baseIndex + bx] = left[baseIndex + by] = (byte)(last > 0 ? 1 : 0);
				if (last > 0)
				{
					mask |= 1 << 24;
				}

				if (last > 1)
				{
					mask |= 1 << block;
				}
			}
		}

		return mask;
	}

	/// <summary>
	/// Decodes the tokens of one block (RFC 6386 section 13) into dequantized coefficients and returns the scan
	/// position after the last non-zero coefficient (0 when there is none).
	/// </summary>
	private int DecodeBlock(Vp8BoolDecoder br, int type, int ctx, int first, short dcq, short acq, Span<short> output)
	{
		byte[] probs = this.tokenProbabilities;
		ReadOnlySpan<byte> bands = Vp8Tables.Bands;
		ReadOnlySpan<byte> zigzag = Vp8Tables.ZigZag;
		br.Save(out uint range, out ulong value, out int bits, out int pos);
		byte[] data = br.Data;
		int end = br.End;
		int typeBase = type * Vp8Tables.TokenTypeStride;
		int i = first;
		int p = typeBase + (((bands[i] * 3) + ctx) * Vp8Tables.TokenProbabilities);
		int last = 0;
		bool afterZero = false;
		while (i < 16)
		{
			if (!afterZero && Vp8BoolDecoder.Bit(ref range, ref value, ref bits, ref pos, data, end, probs[p]) == 0)
			{
				break; // dct_eob
			}

			if (Vp8BoolDecoder.Bit(ref range, ref value, ref bits, ref pos, data, end, probs[p + 1]) == 0)
			{
				// DCT_0: the next token cannot be dct_eob.
				i++;
				afterZero = true;
				if (i < 16)
				{
					p = typeBase + (bands[i] * 3 * Vp8Tables.TokenProbabilities);
				}

				continue;
			}

			int v;
			int nextCtx;
			if (Vp8BoolDecoder.Bit(ref range, ref value, ref bits, ref pos, data, end, probs[p + 2]) == 0)
			{
				v = 1;
				nextCtx = 1;
			}
			else
			{
				nextCtx = 2;
				if (Vp8BoolDecoder.Bit(ref range, ref value, ref bits, ref pos, data, end, probs[p + 3]) == 0)
				{
					v = Vp8BoolDecoder.Bit(ref range, ref value, ref bits, ref pos, data, end, probs[p + 4]) == 0
						? 2
						: 3 + Vp8BoolDecoder.Bit(ref range, ref value, ref bits, ref pos, data, end, probs[p + 5]);
				}
				else
				{
					br.Restore(range, value, bits, pos);
					v = ReadLargeValue(br, probs, p);
					br.Save(out range, out value, out bits, out pos);
				}
			}

			if (Vp8BoolDecoder.Bit(ref range, ref value, ref bits, ref pos, data, end, 128) != 0)
			{
				v = -v;
			}

			output[zigzag[i]] = (short)(v * (i > 0 ? acq : dcq));
			i++;
			last = i;
			afterZero = false;
			if (i < 16)
			{
				p = typeBase + (((bands[i] * 3) + nextCtx) * Vp8Tables.TokenProbabilities);
			}
		}

		br.Restore(range, value, bits, pos);
		return last;
	}

	/// <summary>Reads the dct_cat1 ... dct_cat6 tokens (after the "greater than 4" branch) with their extra bits.</summary>
	private static int ReadLargeValue(Vp8BoolDecoder br, byte[] probs, int p)
	{
		if (br.ReadBit(probs[p + 6]) == 0)
		{
			return br.ReadBit(probs[p + 7]) == 0
				? 5 + br.ReadBit(159)
				: 7 + (br.ReadBit(165) << 1) + br.ReadBit(145);
		}

		if (br.ReadBit(probs[p + 8]) == 0)
		{
			return br.ReadBit(probs[p + 9]) == 0 ? 11 + ReadExtra(br, Vp8Tables.Cat3) : 19 + ReadExtra(br, Vp8Tables.Cat4);
		}

		return br.ReadBit(probs[p + 10]) == 0 ? 35 + ReadExtra(br, Vp8Tables.Cat5) : 67 + ReadExtra(br, Vp8Tables.Cat6);
	}

	private static int ReadExtra(Vp8BoolDecoder br, ReadOnlySpan<byte> probabilities)
	{
		int v = 0;
		foreach (byte p in probabilities)
		{
			v = (v << 1) | br.ReadBit(p);
		}

		return v;
	}

	private void Filter(Vp8Frame frame)
	{
		if (this.filterLevel == 0 && !this.segmentationEnabled)
		{
			return;
		}

		int mbw = frame.MacroblocksWide;
		int mbh = frame.MacroblocksHigh;
		byte[] y = frame.Y;
		byte[] u = frame.U;
		byte[] v = frame.V;
		int ys = frame.YStride;
		int uvs = frame.UVStride;
		for (int my = 0; my < mbh; my++)
		{
			for (int mx = 0; mx < mbw; mx++)
			{
				int mb = (my * mbw) + mx;
				int level = frame.FilterLevels[mb];
				if (level == 0)
				{
					continue;
				}

				int interior = Vp8LoopFilter.InteriorLimit(level, this.sharpness);
				int hev = Vp8LoopFilter.HevThreshold(level);
				int mbLimit = ((level + 2) * 2) + interior;
				int subLimit = (level * 2) + interior;
				bool inner = frame.InnerEdges[mb];
				int yo = frame.YOrigin + (my * 16 * ys) + (mx * 16);
				int uvo = frame.UVOrigin + (my * 8 * uvs) + (mx * 8);
				if (this.simpleFilter)
				{
					if (mx > 0)
					{
						Vp8LoopFilter.Edge(y, yo, 1, ys, 16, Vp8LoopFilter.KindSimple, mbLimit, 0, 0);
					}

					if (inner)
					{
						for (int x = 4; x < 16; x += 4)
						{
							Vp8LoopFilter.Edge(y, yo + x, 1, ys, 16, Vp8LoopFilter.KindSimple, subLimit, 0, 0);
						}
					}

					if (my > 0)
					{
						Vp8LoopFilter.Edge(y, yo, ys, 1, 16, Vp8LoopFilter.KindSimple, mbLimit, 0, 0);
					}

					if (inner)
					{
						for (int r = 4; r < 16; r += 4)
						{
							Vp8LoopFilter.Edge(y, yo + (r * ys), ys, 1, 16, Vp8LoopFilter.KindSimple, subLimit, 0, 0);
						}
					}

					continue;
				}

				if (mx > 0)
				{
					Vp8LoopFilter.Edge(y, yo, 1, ys, 16, Vp8LoopFilter.KindMacroblock, mbLimit, interior, hev);
					Vp8LoopFilter.Edge(u, uvo, 1, uvs, 8, Vp8LoopFilter.KindMacroblock, mbLimit, interior, hev);
					Vp8LoopFilter.Edge(v, uvo, 1, uvs, 8, Vp8LoopFilter.KindMacroblock, mbLimit, interior, hev);
				}

				if (inner)
				{
					for (int x = 4; x < 16; x += 4)
					{
						Vp8LoopFilter.Edge(y, yo + x, 1, ys, 16, Vp8LoopFilter.KindSubblock, subLimit, interior, hev);
					}

					Vp8LoopFilter.Edge(u, uvo + 4, 1, uvs, 8, Vp8LoopFilter.KindSubblock, subLimit, interior, hev);
					Vp8LoopFilter.Edge(v, uvo + 4, 1, uvs, 8, Vp8LoopFilter.KindSubblock, subLimit, interior, hev);
				}

				if (my > 0)
				{
					Vp8LoopFilter.Edge(y, yo, ys, 1, 16, Vp8LoopFilter.KindMacroblock, mbLimit, interior, hev);
					Vp8LoopFilter.Edge(u, uvo, uvs, 1, 8, Vp8LoopFilter.KindMacroblock, mbLimit, interior, hev);
					Vp8LoopFilter.Edge(v, uvo, uvs, 1, 8, Vp8LoopFilter.KindMacroblock, mbLimit, interior, hev);
				}

				if (inner)
				{
					for (int r = 4; r < 16; r += 4)
					{
						Vp8LoopFilter.Edge(y, yo + (r * ys), ys, 1, 16, Vp8LoopFilter.KindSubblock, subLimit, interior, hev);
					}

					Vp8LoopFilter.Edge(u, uvo + (4 * uvs), uvs, 1, 8, Vp8LoopFilter.KindSubblock, subLimit, interior, hev);
					Vp8LoopFilter.Edge(v, uvo + (4 * uvs), uvs, 1, 8, Vp8LoopFilter.KindSubblock, subLimit, interior, hev);
				}
			}
		}
	}
}
