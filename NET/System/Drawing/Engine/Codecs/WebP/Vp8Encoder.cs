// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
#endif

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>
/// Encodes ARGB pixels as a VP8 key frame (RFC 6386), the lossy bit stream of WebP.
/// </summary>
/// <remarks>
/// <para>One quantizer for the frame, derived from the quality (0-100). Per macroblock the encoder chooses between the
/// four 16×16 luma modes and B_PRED (each 4×4 subblock with the best of its ten modes) by prediction error plus an
/// estimate of the mode's bit cost, and the chroma mode by prediction error. Residues are transformed, quantized with a
/// dead zone and reconstructed exactly as the decoder will, so prediction never drifts.</para>
/// <para>Tokens are written with probabilities re-estimated from the frame (an update is sent when it saves bits),
/// skipped macroblocks use the skip flag, and the normal loop filter level follows the quantizer.</para>
/// </remarks>
[SkipLocalsInit]
internal sealed class Vp8Encoder
{
	/// <summary>Above this many macroblocks the tokens are written in one pass with the default probabilities.</summary>
	private const int MaxMacroblocksForStatistics = 1 << 18;

	/// <summary>The largest first partition (19-bit size field).</summary>
	private const int MaxFirstPartition = (1 << 19) - 1;

	private static readonly int[] BitCost = BuildBitCosts();

	/// <summary>The bit cost (1/256 bit) of each subblock mode in each (above, left) context: [(above * 10 + left) * 10 + mode].</summary>
	private static readonly int[] BModeCosts = BuildBModeCosts();

	private readonly Vp8Frame source;
	private readonly Vp8Frame recon;
	private readonly int qIndex;
	private readonly int effort;
	private readonly bool allowBPred;
	private readonly short[] q = new short[6];
	private readonly int lambda;
	private readonly MacroblockInfo[] macroblocks;
	private readonly byte[] tokenProbabilities = Vp8Tables.DefaultCoefficientProbabilities.ToArray();
	private readonly uint[] tokenCounts = new uint[Vp8Tables.TokenTableSize * 2];
	private readonly byte[] scratch = new byte[16 * 16];
	private readonly byte[] scratch4 = new byte[16];

	private Vp8Encoder(Vp8Frame source, int quality, int effort, bool allowBPred)
	{
		this.source = source;
		this.recon = new Vp8Frame(source.Width, source.Height);
		this.effort = effort;
		this.allowBPred = allowBPred;
		this.qIndex = QualityToIndex(quality);
		ReadOnlySpan<short> dc = Vp8Tables.DcQuantizer;
		ReadOnlySpan<short> ac = Vp8Tables.AcQuantizer;
		this.q[0] = dc[this.qIndex];
		this.q[1] = ac[this.qIndex];
		this.q[2] = (short)(dc[this.qIndex] * 2);
		this.q[3] = (short)Math.Max(ac[this.qIndex] * 155 / 100, 8);
		this.q[4] = (short)Math.Min((int)dc[this.qIndex], 132);
		this.q[5] = ac[this.qIndex];
		this.lambda = Math.Max(1, this.q[1] / 4);
		this.macroblocks = new MacroblockInfo[source.MacroblocksWide * source.MacroblocksHigh];
	}

	/// <summary>Encodes pixels as a VP8 frame.</summary>
	/// <param name="argb">The pixels (0xAARRGGBB), row by row; alpha is ignored.</param>
	/// <param name="width">The width (1-16383).</param>
	/// <param name="height">The height (1-16383).</param>
	/// <param name="quality">The quality, 0-100.</param>
	/// <param name="effort">The effort, 0-9.</param>
	/// <returns>The VP8 bit stream ('VP8 ' chunk payload).</returns>
	public static byte[] Encode(ReadOnlySpan<uint> argb, int width, int height, int quality, int effort)
	{
		if (width < 1 || height < 1 || width > 16383 || height > 16383)
		{
			throw new ArgumentOutOfRangeException(nameof(width), "WebP lossy images are limited to 16383 × 16383 pixels.");
		}

		var source = new Vp8Frame(width, height);
		WebPYuv.FromArgb(argb, source);
		byte[]? result = new Vp8Encoder(source, quality, effort, effort > 0).Run();

		// The modes of a huge image may not fit the 19-bit first partition: retry without B_PRED (fewer mode bits).
		result ??= new Vp8Encoder(source, quality, effort, false).Run();
		return result ?? throw new ArgumentOutOfRangeException(nameof(width), "The image is too large for a WebP lossy first partition.");
	}

	/// <summary>Maps a quality (0-100) to a quantizer index (127-0).</summary>
	/// <param name="quality">The quality.</param>
	/// <returns>The quantizer index.</returns>
	public static int QualityToIndex(int quality)
	{
		// Quadratic in (100 - quality): fine steps at high quality, coarse at low quality.
		double t = (100 - MathCompat.Clamp(quality, 0, 100)) / 100.0;
		return MathCompat.Clamp((int)Math.Round(127 * ((0.55 * t) + (0.45 * t * t))), 0, 127);
	}

	private static int[] BuildBitCosts()
	{
		// Cost in 1/256 bit of coding a zero with probability p/256 (index p), for p = 0..255 (0 treated as 1).
		int[] costs = new int[256];
		for (int p = 0; p < 256; p++)
		{
			costs[p] = (int)Math.Round(-MathCompat.Log2(Math.Max(p, 1) / 256.0) * 256);
		}

		return costs;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int Cost(int probability, int bit) => bit == 0 ? BitCost[probability] : BitCost[256 - probability >= 256 ? 255 : 256 - probability];

	private static int YModeCost(int mode) => mode switch
	{
		Vp8Intra.BPred => Cost(145, 0),
		Vp8Intra.DcPred => Cost(145, 1) + Cost(156, 0) + Cost(163, 0),
		Vp8Intra.VPred => Cost(145, 1) + Cost(156, 0) + Cost(163, 1),
		Vp8Intra.HPred => Cost(145, 1) + Cost(156, 1) + Cost(128, 0),
		_ => Cost(145, 1) + Cost(156, 1) + Cost(128, 1),
	};

	/// <summary>Returns the tree path of a subblock mode as (probability index, bit) pairs, packed: count, then index*2+bit.</summary>
	private static ReadOnlySpan<byte> BModePath(int mode) => mode switch
	{
		Vp8Intra.BDc => new byte[] { 1, 0 },
		Vp8Intra.BTm => new byte[] { 2, 1, 2 },
		Vp8Intra.BVe => new byte[] { 3, 1, 3, 4 },
		Vp8Intra.BHe => new byte[] { 5, 1, 3, 5, 6, 8 },
		Vp8Intra.BRd => new byte[] { 6, 1, 3, 5, 6, 9, 10 },
		Vp8Intra.BVr => new byte[] { 6, 1, 3, 5, 6, 9, 11 },
		Vp8Intra.BLd => new byte[] { 5, 1, 3, 5, 7, 12 },
		Vp8Intra.BVl => new byte[] { 6, 1, 3, 5, 7, 13, 14 },
		Vp8Intra.BHd => new byte[] { 7, 1, 3, 5, 7, 13, 15, 16 },
		_ => new byte[] { 7, 1, 3, 5, 7, 13, 15, 17 },
	};

	private static int[] BuildBModeCosts()
	{
		int[] costs = new int[100 * Vp8Intra.BModeCount];
		ReadOnlySpan<byte> probabilities = Vp8Tables.KeyFrameBModeProbabilities;
		for (int context = 0; context < 100; context++)
		{
			for (int mode = 0; mode < Vp8Intra.BModeCount; mode++)
			{
				costs[(context * Vp8Intra.BModeCount) + mode] = BModeCost(mode, probabilities.Slice(context * 9, 9));
			}
		}

		return costs;
	}

	private static int BModeCost(int mode, ReadOnlySpan<byte> probabilities)
	{
		ReadOnlySpan<byte> path = BModePath(mode);
		int cost = 0;
		for (int i = 1; i <= path[0]; i++)
		{
			cost += Cost(probabilities[path[i] >> 1], path[i] & 1);
		}

		return cost;
	}

	private static void WriteBMode(Vp8BoolEncoder e, int mode, ReadOnlySpan<byte> probabilities)
	{
		ReadOnlySpan<byte> path = BModePath(mode);
		for (int i = 1; i <= path[0]; i++)
		{
			e.WriteBit(probabilities[path[i] >> 1], (path[i] & 1) != 0);
		}
	}

	private static int Sad(byte[] a, int aOffset, int aStride, byte[] b, int bOffset, int bStride, int size)
	{
		int sum = 0;
#if NET
		if (size == 16 && SimdMath.UseVector128)
		{
			Vector128<ushort> total = Vector128<ushort>.Zero;
			for (int r = 0; r < 16; r++)
			{
				total += AbsDiffSum(Vector128.Create<byte>(a.AsSpan(aOffset + (r * aStride), 16)), Vector128.Create<byte>(b.AsSpan(bOffset + (r * bStride), 16)));
			}

			return (int)Vector128.Sum(Vector128.WidenLower(total) + Vector128.WidenUpper(total));
		}
#endif

		for (int r = 0; r < size; r++)
		{
			int ao = aOffset + (r * aStride);
			int bo = bOffset + (r * bStride);
			for (int c = 0; c < size; c++)
			{
				sum += Math.Abs(a[ao + c] - b[bo + c]);
			}
		}

		return sum;
	}

#if NET
	/// <summary>Sums |a - b| over 16 bytes into 8 16-bit lanes.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector128<ushort> AbsDiffSum(Vector128<byte> a, Vector128<byte> b)
	{
		Vector128<byte> d = Vector128.Max(a, b) - Vector128.Min(a, b);
		return Vector128.WidenLower(d) + Vector128.WidenUpper(d);
	}

	/// <summary>The SAD of a 4×4 source block (as 16 bytes) against 16 prediction bytes.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int Sad4(Vector128<byte> source, ReadOnlySpan<byte> prediction)
	{
		if (SimdMath.UseVector128)
		{
			Vector128<ushort> s = AbsDiffSum(source, Vector128.Create<byte>(prediction));
			return (int)Vector128.Sum(Vector128.WidenLower(s) + Vector128.WidenUpper(s));
		}

		int sum = 0;
		for (int i = 0; i < 16; i++)
		{
			sum += Math.Abs(source.GetElement(i) - prediction[i]);
		}

		return sum;
	}
#else
	/// <summary>The SAD of a 4×4 source block against 16 prediction bytes.</summary>
	private static int Sad4((byte[] Plane, int Offset, int Stride) source, ReadOnlySpan<byte> prediction)
	{
		int sum = 0;
		for (int i = 0; i < 16; i++)
		{
			sum += Math.Abs(source.Plane[source.Offset + ((i >> 2) * source.Stride) + (i & 3)] - prediction[i]);
		}

		return sum;
	}
#endif

	private static void CopyBlock(byte[] source, int sourceOffset, int sourceStride, byte[] destination, int destinationOffset, int destinationStride, int size)
	{
		for (int r = 0; r < size; r++)
		{
			Buffer.BlockCopy(source, sourceOffset + (r * sourceStride), destination, destinationOffset + (r * destinationStride), size);
		}
	}

	private byte[]? Run()
	{
		this.AnalyzeAndReconstruct();
		bool statistics = this.macroblocks.Length <= MaxMacroblocksForStatistics;
		if (statistics)
		{
			this.WriteTokens(null);
			this.OptimizeProbabilities();
		}

		var header = new Vp8BoolEncoder(Math.Max(1024, this.macroblocks.Length * 4));
		var tokens = new Vp8BoolEncoder(Math.Max(1024, this.macroblocks.Length * 64));
		this.WriteHeader(header, statistics);
		this.WriteModes(header);
		this.WriteTokens(tokens);
		byte[] first = header.Finish();
		if (first.Length > MaxFirstPartition)
		{
			return null;
		}

		byte[] second = tokens.Finish();
		byte[] frame = new byte[10 + first.Length + second.Length];
		int tag = (first.Length << 5) | (1 << 4); // key frame, version 0, shown
		frame[0] = (byte)tag;
		frame[1] = (byte)(tag >> 8);
		frame[2] = (byte)(tag >> 16);
		frame[3] = 0x9D;
		frame[4] = 0x01;
		frame[5] = 0x2A;
		frame[6] = (byte)this.source.Width;
		frame[7] = (byte)(this.source.Width >> 8);
		frame[8] = (byte)this.source.Height;
		frame[9] = (byte)(this.source.Height >> 8);
		first.CopyTo(frame, 10);
		second.CopyTo(frame, 10 + first.Length);
		return frame;
	}

	private void AnalyzeAndReconstruct()
	{
		Vp8Frame src = this.source;
		Vp8Frame rec = this.recon;
		int mbw = src.MacroblocksWide;
		int mbh = src.MacroblocksHigh;
		byte[] intraTop = new byte[mbw * 4];
		Span<byte> intraLeft = stackalloc byte[4];
		Span<byte> trialTop = stackalloc byte[4];
		Span<byte> trialLeft = stackalloc byte[4];
		Span<byte> predictions = stackalloc byte[16 * Vp8Intra.BModeCount];
		for (int my = 0; my < mbh; my++)
		{
			intraLeft.Clear();
			for (int mx = 0; mx < mbw; mx++)
			{
				var mb = new MacroblockInfo();
				this.macroblocks[(my * mbw) + mx] = mb;
				int yOffset = rec.YOrigin + (my * 16 * rec.YStride) + (mx * 16);

				// 16×16 candidates by prediction error plus mode cost.
				int best16 = Vp8Intra.DcPred;
				long score16 = long.MaxValue;
				for (int mode = 0; mode < 4; mode++)
				{
					Vp8Intra.PredictBlock(mode, 16, rec.Y, yOffset, rec.YStride, my > 0, mx > 0, this.scratch, 0, 16);
					long s = (Sad(src.Y, yOffset, src.YStride, this.scratch, 0, 16, 16) * 256L) + ((long)this.lambda * YModeCost(mode));
					if (s < score16)
					{
						score16 = s;
						best16 = mode;
					}
				}

				bool useBPred = false;
				if (this.allowBPred)
				{
					// Trial B_PRED: reconstructs into the frame; undone below if 16×16 wins.
					long score4 = (long)this.lambda * YModeCost(Vp8Intra.BPred);
					intraTop.AsSpan(mx * 4, 4).CopyTo(trialTop);
					intraLeft.CopyTo(trialLeft);
					for (int n = 0; n < 16 && score4 < score16; n++)
					{
						int bx = n & 3;
						int by = n >> 2;
						int offset = yOffset + (by * 4 * rec.YStride) + (bx * 4);
						int context = (trialTop[bx] * 10) + trialLeft[by];
						ReadOnlySpan<byte> aboveRight = bx == 3 ? this.AboveRight(mx, my, yOffset) : rec.Y.AsSpan(offset - rec.YStride + 4, 4);
						int bestMode = 0;
						long bestScore = long.MaxValue;
						int modes = this.effort >= 3 ? Vp8Intra.BModeCount : 4;
						Vp8Intra.PredictAllSubblocks(rec.Y, offset, rec.YStride, aboveRight, predictions);
#if NET
						Vector128<byte> block = Vector128.Create(
							MemoryMarshal.Read<uint>(src.Y.AsSpan(offset, 4)),
							MemoryMarshal.Read<uint>(src.Y.AsSpan(offset + src.YStride, 4)),
							MemoryMarshal.Read<uint>(src.Y.AsSpan(offset + (2 * src.YStride), 4)),
							MemoryMarshal.Read<uint>(src.Y.AsSpan(offset + (3 * src.YStride), 4))).AsByte();
#else
						(byte[] Plane, int Offset, int Stride) block = (src.Y, offset, src.YStride);
#endif
						for (int mode = 0; mode < modes; mode++)
						{
							long s = (Sad4(block, predictions.Slice(mode * 16, 16)) * 256L) + ((long)this.lambda * BModeCosts[(context * Vp8Intra.BModeCount) + mode]);
							if (s < bestScore)
							{
								bestScore = s;
								bestMode = mode;
							}
						}

						score4 += bestScore;
						mb.BModes[n] = (byte)bestMode;
						trialTop[bx] = (byte)bestMode;
						trialLeft[by] = (byte)bestMode;
						for (int r = 0; r < 4; r++)
						{
							predictions.Slice((bestMode * 16) + (r * 4), 4).CopyTo(rec.Y.AsSpan(offset + (r * rec.YStride), 4));
						}

						this.CodeBlock(src.Y, offset, src.YStride, rec.Y, offset, rec.YStride, this.q[0], this.q[1], mb.Levels.AsSpan(n * 16, 16), true);
					}

					if (score4 < score16)
					{
						useBPred = true;
						trialTop.CopyTo(intraTop.AsSpan(mx * 4, 4));
						trialLeft.CopyTo(intraLeft);
					}
					else
					{
						Array.Clear(mb.Levels, 0, 16 * 16);
					}
				}

				if (useBPred)
				{
					mb.YMode = Vp8Intra.BPred;
				}
				else
				{
					mb.YMode = best16;
					byte implied = best16 switch
					{
						Vp8Intra.VPred => Vp8Intra.BVe,
						Vp8Intra.HPred => Vp8Intra.BHe,
						Vp8Intra.TmPred => Vp8Intra.BTm,
						_ => Vp8Intra.BDc,
					};
					intraTop.AsSpan(mx * 4, 4).Fill(implied);
					intraLeft.Fill(implied);
					Vp8Intra.PredictBlock(best16, 16, rec.Y, yOffset, rec.YStride, my > 0, mx > 0, rec.Y, yOffset, rec.YStride);
					this.CodeLuma16(mb, yOffset);
				}

				// Chroma.
				int uvOffset = rec.UVOrigin + (my * 8 * rec.UVStride) + (mx * 8);
				int bestUv = 0;
				int bestUvScore = int.MaxValue;
				for (int mode = 0; mode < 4; mode++)
				{
					Vp8Intra.PredictBlock(mode, 8, rec.U, uvOffset, rec.UVStride, my > 0, mx > 0, this.scratch, 0, 16);
					Vp8Intra.PredictBlock(mode, 8, rec.V, uvOffset, rec.UVStride, my > 0, mx > 0, this.scratch, 8, 16);
					int s = Sad(src.U, uvOffset, src.UVStride, this.scratch, 0, 16, 8) + Sad(src.V, uvOffset, src.UVStride, this.scratch, 8, 16, 8);
					if (s < bestUvScore)
					{
						bestUvScore = s;
						bestUv = mode;
					}
				}

				mb.UVMode = bestUv;
				Vp8Intra.PredictBlock(bestUv, 8, rec.U, uvOffset, rec.UVStride, my > 0, mx > 0, rec.U, uvOffset, rec.UVStride);
				Vp8Intra.PredictBlock(bestUv, 8, rec.V, uvOffset, rec.UVStride, my > 0, mx > 0, rec.V, uvOffset, rec.UVStride);
				for (int n = 0; n < 4; n++)
				{
					int offset = uvOffset + ((n >> 1) * 4 * rec.UVStride) + ((n & 1) * 4);
					this.CodeBlock(src.U, offset, src.UVStride, rec.U, offset, rec.UVStride, this.q[4], this.q[5], mb.Levels.AsSpan((16 + n) * 16, 16), true);
					this.CodeBlock(src.V, offset, src.UVStride, rec.V, offset, rec.UVStride, this.q[4], this.q[5], mb.Levels.AsSpan((20 + n) * 16, 16), true);
				}

				mb.Skip = mb.Levels.AsSpan().IndexOfAnyExcept((short)0) < 0;
			}
		}
	}

	/// <summary>The four pixels above-right of the macroblock's right-column subblocks, as the decoder sees them.</summary>
	private ReadOnlySpan<byte> AboveRight(int mx, int my, int yOffset)
	{
		byte[] y = this.recon.Y;
		int rowAbove = yOffset - this.recon.YStride;
		if (my == 0)
		{
			return y.AsSpan(rowAbove + 16, 4); // the 127 border
		}

		if (mx < this.recon.MacroblocksWide - 1)
		{
			return y.AsSpan(rowAbove + 16, 4);
		}

		this.scratch.AsSpan(0, 4).Fill(y[rowAbove + 15]);
		return this.scratch.AsSpan(0, 4);
	}

	/// <summary>
	/// Transforms, quantizes and reconstructs one 4×4 block whose prediction is already in <paramref name="rec"/>.
	/// Levels are stored in raster order.
	/// </summary>
	private void CodeBlock(byte[] src, int srcOffset, int srcStride, byte[] rec, int recOffset, int recStride, short dcq, short acq, Span<short> levels, bool withDc)
	{
		Span<int> coefficients = stackalloc int[16];
		Vp8Transforms.ForwardDct(src, srcOffset, srcStride, rec, recOffset, recStride, coefficients);
		Span<short> dequantized = stackalloc short[16];
		bool any = false;
		for (int i = withDc ? 0 : 1; i < 16; i++)
		{
			short qs = i == 0 ? dcq : acq;
			int level = Quantize(coefficients[i], qs, i == 0);
			levels[i] = (short)level;
			dequantized[i] = (short)(level * qs);
			any |= level != 0;
		}

		if (!withDc)
		{
			dequantized[0] = 0;
		}

		if (any)
		{
			Vp8Transforms.InverseDctAdd(dequantized, rec, recOffset, recStride);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int Quantize(int coefficient, int quantizer, bool dc)
	{
		// Dead zone: round at 1/2 for DC, at about 1/3 for AC. Division by a 17-bit reciprocal.
		int bias = dc ? quantizer >> 1 : (quantizer * 11) >> 5;
		int magnitude = (int)(((long)(Math.Abs(coefficient) + bias) * ((1 << 17) / quantizer)) >> 17);
		int limit = Math.Min(2114, 32767 / quantizer);
		if (magnitude > limit)
		{
			magnitude = limit;
		}

		return coefficient < 0 ? -magnitude : magnitude;
	}

	private void CodeLuma16(MacroblockInfo mb, int yOffset)
	{
		Vp8Frame src = this.source;
		Vp8Frame rec = this.recon;
		Span<int> coefficients = stackalloc int[16 * 16];
		Span<int> dcs = stackalloc int[16];
		for (int n = 0; n < 16; n++)
		{
			int offset = ((n >> 2) * 4 * rec.YStride) + ((n & 3) * 4);
			Vp8Transforms.ForwardDct(src.Y, yOffset + offset, src.YStride, rec.Y, yOffset + offset, rec.YStride, coefficients.Slice(n * 16, 16));
			dcs[n] = coefficients[n * 16];
		}

		// Y2: forward WHT of the DCs, quantize, then reconstruct the DCs exactly as the decoder will.
		Span<int> y2 = stackalloc int[16];
		Vp8Transforms.ForwardWalsh(dcs, y2);
		Span<short> y2Levels = mb.Levels.AsSpan(24 * 16, 16);
		Span<short> y2Dequantized = stackalloc short[16];
		int y2Last = 0;
		for (int i = 0; i < 16; i++)
		{
			short qs = i == 0 ? this.q[2] : this.q[3];
			int level = Quantize(y2[i], qs, i == 0);
			y2Levels[i] = (short)level;
			y2Dequantized[i] = (short)(level * qs);
			if (level != 0)
			{
				y2Last = i + 1;
			}
		}

		Span<short> dcRec = stackalloc short[16];
		if (y2Last == 0)
		{
			dcRec.Clear();
		}
		else
		{
			Vp8Transforms.InverseWalsh(y2Dequantized, dcRec);
		}

		Span<short> dequantized = stackalloc short[16];
		for (int n = 0; n < 16; n++)
		{
			Span<short> levels = mb.Levels.AsSpan(n * 16, 16);
			bool any = dcRec[n] != 0;
			dequantized[0] = dcRec[n];
			levels[0] = 0;
			for (int i = 1; i < 16; i++)
			{
				int level = Quantize(coefficients[(n * 16) + i], this.q[1], false);
				levels[i] = (short)level;
				dequantized[i] = (short)(level * this.q[1]);
				any |= level != 0;
			}

			if (any)
			{
				int offset = yOffset + ((n >> 2) * 4 * rec.YStride) + ((n & 3) * 4);
				Vp8Transforms.InverseDctAdd(dequantized, rec.Y, offset, rec.YStride);
			}
		}
	}

	private int FilterLevel()
	{
		// Stronger filtering for coarser quantizers.
		int level = ((this.qIndex * 5) + 8) / 12;
		return MathCompat.Clamp(level, 0, 63);
	}

	private void WriteHeader(Vp8BoolEncoder e, bool updateProbabilities)
	{
		e.WriteLiteral(0, 1); // colour space
		e.WriteLiteral(0, 1); // clamping type
		e.WriteLiteral(0, 1); // segmentation disabled
		e.WriteLiteral(0, 1); // normal loop filter
		e.WriteLiteral(this.FilterLevel(), 6);
		e.WriteLiteral(0, 3); // sharpness
		e.WriteLiteral(0, 1); // no loop filter deltas
		e.WriteLiteral(0, 2); // one token partition
		e.WriteLiteral(this.qIndex, 7);
		for (int i = 0; i < 5; i++)
		{
			e.WriteLiteral(0, 1); // no quantizer deltas
		}

		e.WriteLiteral(0, 1); // refresh_entropy_probs
		ReadOnlySpan<byte> update = Vp8Tables.CoefficientUpdateProbabilities;
		ReadOnlySpan<byte> defaults = Vp8Tables.DefaultCoefficientProbabilities;
		for (int i = 0; i < Vp8Tables.TokenTableSize; i++)
		{
			bool changed = updateProbabilities && this.tokenProbabilities[i] != defaults[i];
			e.WriteBit(update[i], changed);
			if (changed)
			{
				e.WriteLiteral(this.tokenProbabilities[i], 8);
			}
		}

		e.WriteLiteral(1, 1); // mb_no_skip_coeff
		e.WriteLiteral(this.SkipProbability(), 8);
	}

	private int SkipProbability()
	{
		int skipped = 0;
		foreach (MacroblockInfo mb in this.macroblocks)
		{
			if (mb.Skip)
			{
				skipped++;
			}
		}

		// Probability of "not skipped" (bit 0).
		int p = (int)Math.Round(255.0 * (this.macroblocks.Length - skipped) / this.macroblocks.Length);
		return MathCompat.Clamp(p, 1, 255);
	}

	private void WriteModes(Vp8BoolEncoder e)
	{
		int mbw = this.source.MacroblocksWide;
		byte[] intraTop = new byte[mbw * 4];
		Span<byte> intraLeft = stackalloc byte[4];
		ReadOnlySpan<byte> bmodeProbabilities = Vp8Tables.KeyFrameBModeProbabilities;
		int skipProbability = this.SkipProbability();
		for (int i = 0; i < this.macroblocks.Length; i++)
		{
			int mx = i % mbw;
			if (mx == 0)
			{
				intraLeft.Clear();
			}

			MacroblockInfo mb = this.macroblocks[i];
			e.WriteBit(skipProbability, mb.Skip);
			int y = mb.YMode;
			if (y == Vp8Intra.BPred)
			{
				e.WriteBit(145, false);
				for (int n = 0; n < 16; n++)
				{
					int bx = n & 3;
					int by = n >> 2;
					int mode = mb.BModes[n];
					WriteBMode(e, mode, bmodeProbabilities.Slice(((intraTop[(mx * 4) + bx] * 10) + intraLeft[by]) * 9, 9));
					intraTop[(mx * 4) + bx] = (byte)mode;
					intraLeft[by] = (byte)mode;
				}
			}
			else
			{
				e.WriteBit(145, true);
				e.WriteBit(156, y >= Vp8Intra.HPred);
				if (y < Vp8Intra.HPred)
				{
					e.WriteBit(163, y == Vp8Intra.VPred);
				}
				else
				{
					e.WriteBit(128, y == Vp8Intra.TmPred);
				}

				byte implied = y switch
				{
					Vp8Intra.VPred => Vp8Intra.BVe,
					Vp8Intra.HPred => Vp8Intra.BHe,
					Vp8Intra.TmPred => Vp8Intra.BTm,
					_ => Vp8Intra.BDc,
				};
				intraTop.AsSpan(mx * 4, 4).Fill(implied);
				intraLeft.Fill(implied);
			}

			int uv = mb.UVMode;
			e.WriteBit(142, uv != Vp8Intra.DcPred);
			if (uv != Vp8Intra.DcPred)
			{
				e.WriteBit(114, uv != Vp8Intra.VPred);
				if (uv != Vp8Intra.VPred)
				{
					e.WriteBit(183, uv == Vp8Intra.TmPred);
				}
			}
		}
	}

	/// <summary>Writes (or, with <c>null</c>, counts the branch statistics of) the residual tokens of every macroblock.</summary>
	private void WriteTokens(Vp8BoolEncoder? e)
	{
		if (e == null)
		{
			Array.Clear(this.tokenCounts, 0, this.tokenCounts.Length);
		}

		int mbw = this.source.MacroblocksWide;
		byte[] nzTop = new byte[mbw * 9];
		Span<byte> nzLeft = stackalloc byte[9];
		for (int i = 0; i < this.macroblocks.Length; i++)
		{
			int mx = i % mbw;
			if (mx == 0)
			{
				nzLeft.Clear();
			}

			MacroblockInfo mb = this.macroblocks[i];
			Span<byte> top = nzTop.AsSpan(mx * 9, 9);
			bool hasY2 = mb.YMode != Vp8Intra.BPred;
			if (mb.Skip)
			{
				top.Slice(0, 8).Clear();
				nzLeft.Slice(0, 8).Clear();
				if (hasY2)
				{
					top[8] = 0;
					nzLeft[8] = 0;
				}

				continue;
			}

			int first = 0;
			int lumaType = 3;
			if (hasY2)
			{
				int nz = this.TokenBlock(e, 1, top[8] + nzLeft[8], 0, mb.Levels.AsSpan(24 * 16, 16));
				top[8] = nzLeft[8] = (byte)nz;
				first = 1;
				lumaType = 0;
			}

			for (int n = 0; n < 16; n++)
			{
				int bx = n & 3;
				int by = n >> 2;
				int nz = this.TokenBlock(e, lumaType, top[bx] + nzLeft[by], first, mb.Levels.AsSpan(n * 16, 16));
				top[bx] = nzLeft[by] = (byte)nz;
			}

			for (int plane = 0; plane < 2; plane++)
			{
				int b = 4 + (plane * 2);
				for (int n = 0; n < 4; n++)
				{
					int bx = n & 1;
					int by = n >> 1;
					int nz = this.TokenBlock(e, 2, top[b + bx] + nzLeft[b + by], 0, mb.Levels.AsSpan((16 + (plane * 4) + n) * 16, 16));
					top[b + bx] = nzLeft[b + by] = (byte)nz;
				}
			}
		}
	}

	/// <summary>Writes or counts one block's tokens (levels in raster order); returns 1 when it has a non-zero level.</summary>
	private int TokenBlock(Vp8BoolEncoder? e, int type, int ctx, int first, ReadOnlySpan<short> levels)
	{
		ReadOnlySpan<byte> zigzag = Vp8Tables.ZigZag;
		ReadOnlySpan<byte> bands = Vp8Tables.Bands;
		int last = -1;
		for (int i = 15; i >= first; i--)
		{
			if (levels[zigzag[i]] != 0)
			{
				last = i;
				break;
			}
		}

		int typeBase = type * Vp8Tables.TokenTypeStride;
		int p = typeBase + (((bands[first] * 3) + ctx) * Vp8Tables.TokenProbabilities);
		if (last < 0)
		{
			this.Put(e, p, 0);
			return 0;
		}

		bool afterZero = false;
		for (int i = first; i <= last; i++)
		{
			int level = levels[zigzag[i]];
			int v = Math.Abs(level);
			if (!afterZero)
			{
				this.Put(e, p, 1);
			}

			if (v == 0)
			{
				this.Put(e, p + 1, 0);
				afterZero = true;
				p = typeBase + (bands[i + 1] * 3 * Vp8Tables.TokenProbabilities);
				continue;
			}

			this.Put(e, p + 1, 1);
			int nextCtx = 2;
			if (v == 1)
			{
				this.Put(e, p + 2, 0);
				nextCtx = 1;
			}
			else
			{
				this.Put(e, p + 2, 1);
				if (v <= 4)
				{
					this.Put(e, p + 3, 0);
					if (v == 2)
					{
						this.Put(e, p + 4, 0);
					}
					else
					{
						this.Put(e, p + 4, 1);
						this.Put(e, p + 5, v == 4 ? 1 : 0);
					}
				}
				else
				{
					this.Put(e, p + 3, 1);
					if (v <= 10)
					{
						this.Put(e, p + 6, 0);
						if (v <= 6)
						{
							this.Put(e, p + 7, 0);
							e?.WriteBit(159, v == 6);
						}
						else
						{
							this.Put(e, p + 7, 1);
							e?.WriteBit(165, ((v - 7) & 2) != 0);
							e?.WriteBit(145, ((v - 7) & 1) != 0);
						}
					}
					else
					{
						this.Put(e, p + 6, 1);
						if (v <= 34)
						{
							this.Put(e, p + 8, 0);
							if (v <= 18)
							{
								this.Put(e, p + 9, 0);
								WriteExtra(e, v - 11, Vp8Tables.Cat3);
							}
							else
							{
								this.Put(e, p + 9, 1);
								WriteExtra(e, v - 19, Vp8Tables.Cat4);
							}
						}
						else
						{
							this.Put(e, p + 8, 1);
							if (v <= 66)
							{
								this.Put(e, p + 10, 0);
								WriteExtra(e, v - 35, Vp8Tables.Cat5);
							}
							else
							{
								this.Put(e, p + 10, 1);
								WriteExtra(e, v - 67, Vp8Tables.Cat6);
							}
						}
					}
				}
			}

			e?.WriteBit(128, level < 0);
			afterZero = false;
			if (i < 15)
			{
				p = typeBase + (((bands[i + 1] * 3) + nextCtx) * Vp8Tables.TokenProbabilities);
			}
		}

		if (last < 15)
		{
			this.Put(e, p, 0); // dct_eob
		}

		return 1;
	}

	private static void WriteExtra(Vp8BoolEncoder? e, int value, ReadOnlySpan<byte> probabilities)
	{
		if (e == null)
		{
			return;
		}

		for (int i = 0; i < probabilities.Length; i++)
		{
			e.WriteBit(probabilities[i], ((value >> (probabilities.Length - 1 - i)) & 1) != 0);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private void Put(Vp8BoolEncoder? e, int index, int bit)
	{
		if (e == null)
		{
			this.tokenCounts[(index * 2) + bit]++;
		}
		else
		{
			e.WriteBit(this.tokenProbabilities[index], bit != 0);
		}
	}

	/// <summary>Replaces each token probability by the frame's statistics when that saves more than the update costs.</summary>
	private void OptimizeProbabilities()
	{
		ReadOnlySpan<byte> update = Vp8Tables.CoefficientUpdateProbabilities;
		for (int i = 0; i < Vp8Tables.TokenTableSize; i++)
		{
			long zeros = this.tokenCounts[2 * i];
			long ones = this.tokenCounts[(2 * i) + 1];
			long total = zeros + ones;
			byte old = this.tokenProbabilities[i];
			if (total == 0)
			{
				continue;
			}

			int p = (int)MathCompat.Clamp(((zeros * 256) + (total / 2)) / total, 1, 255);
			long oldCost = (zeros * Cost(old, 0)) + (ones * Cost(old, 1)) + Cost(update[i], 0);
			long newCost = (zeros * Cost(p, 0)) + (ones * Cost(p, 1)) + Cost(update[i], 1) + (8 * 256);
			if (newCost < oldCost)
			{
				this.tokenProbabilities[i] = (byte)p;
			}
		}
	}

	/// <summary>The decisions and quantized levels of one macroblock.</summary>
	private sealed class MacroblockInfo
	{
		/// <summary>Gets the levels: 16 luma blocks, 4 U, 4 V, then Y2, 16 each in raster order.</summary>
		public short[] Levels { get; } = new short[25 * 16];

		/// <summary>Gets the subblock modes (B_PRED).</summary>
		public byte[] BModes { get; } = new byte[16];

		/// <summary>Gets or sets the luma mode.</summary>
		public int YMode { get; set; }

		/// <summary>Gets or sets the chroma mode.</summary>
		public int UVMode { get; set; }

		/// <summary>Gets or sets a value indicating whether every level is zero.</summary>
		public bool Skip { get; set; }
	}
}
