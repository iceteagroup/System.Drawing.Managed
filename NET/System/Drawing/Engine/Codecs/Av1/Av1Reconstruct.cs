// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>
/// The reconstruction and dequantization of the AV1 specification (7.12): the dequantization functions (7.12.2) and
/// the reconstruct process (7.12.3), which dequantizes a transform block, inverse transforms it (7.13) and adds the
/// residual to CurrFrame.
/// </summary>
internal static class Av1Reconstruct
{
	/// <summary>The resource name of Quantizer_Matrix[ 15 ][ 2 ][ QM_TOTAL_SIZE ] (bytes).</summary>
	private const string QuantizerMatrixResource = "System.Drawing.Engine.Codecs.Av1.Av1QuantizerMatrix.bin";

	/// <summary>QM_TOTAL_SIZE: the number of values of a quantizer matrix set of a level and plane type.</summary>
	private const int QmTotalSize = 3344;

	/// <summary>The lock of the lazy load of the quantizer matrices.</summary>
	private static readonly object QuantizerMatrixLock = new();

	/// <summary>Quantizer_Matrix, loaded on first use.</summary>
	private static byte[]? quantizerMatrix;

	/// <summary>The scratch buffers of the current thread.</summary>
	[ThreadStatic]
	private static Scratch? scratch;

	/// <summary>Gets Quantizer_Matrix[ 15 ][ 2 ][ QM_TOTAL_SIZE ], loaded from the embedded resource on first use.</summary>
	internal static byte[] QuantizerMatrix
	{
		get
		{
			byte[]? qm = Volatile.Read(ref quantizerMatrix);
			if (qm != null)
			{
				return qm;
			}

			lock (QuantizerMatrixLock)
			{
				qm = quantizerMatrix;
				if (qm == null)
				{
					qm = LoadQuantizerMatrix();
					Volatile.Write(ref quantizerMatrix, qm);
				}

				return qm;
			}
		}
	}

	/// <summary>
	/// 7.12.3 reconstruct( plane, x, y, txSz ): dequantizes <paramref name="quant"/> (Quant[ i * tw + j ], tw = Min( 32,
	/// w ), as the coeffs( ) syntax writes it), applies the 2D inverse transform of type <paramref name="planeTxType"/>
	/// and adds the residual to CurrFrame[ plane ] at (x, y), clipped to the bit depth. Samples outside the plane are not
	/// written.
	/// </summary>
	/// <param name="frame">The frame (CurrFrame, BitDepth and the frame header).</param>
	/// <param name="block">The block (segment_id).</param>
	/// <param name="plane">The plane.</param>
	/// <param name="x">The column of the top left sample of the transform block in the plane.</param>
	/// <param name="y">The row of the top left sample of the transform block in the plane.</param>
	/// <param name="txSz">The transform size.</param>
	/// <param name="planeTxType">PlaneTxType.</param>
	/// <param name="currentQIndex">CurrentQIndex.</param>
	/// <param name="quant">Quant; not modified.</param>
	public static void Reconstruct(Av1Frame frame, Av1Block block, int plane, int x, int y, int txSz, int planeTxType, int currentQIndex, int[] quant)
	{
		Av1FrameHeader header = frame.Header;
		Scratch s = scratch ??= new Scratch();
		int bitDepth = frame.BitDepth;
		int segmentId = block.SegmentId;
		bool lossless = header.LosslessArray[segmentId];

		// dqDenom.
		int dqDenom = txSz switch
		{
			Av1Const.TX_32X32 or Av1Const.TX_16X32 or Av1Const.TX_32X16 or Av1Const.TX_16X64 or Av1Const.TX_64X16 => 2,
			Av1Const.TX_64X64 or Av1Const.TX_32X64 or Av1Const.TX_64X32 => 4,
			_ => 1,
		};

		int log2W = Av1Tables.TxWidthLog2[txSz];
		int log2H = Av1Tables.TxHeightLog2[txSz];
		int w = 1 << log2W;
		int h = 1 << log2H;
		int tw = Math.Min(32, w);
		int th = Math.Min(32, h);
		bool flipUD = planeTxType is Av1Const.FLIPADST_DCT or Av1Const.FLIPADST_ADST or Av1Const.V_FLIPADST or Av1Const.FLIPADST_FLIPADST;
		bool flipLR = planeTxType is Av1Const.DCT_FLIPADST or Av1Const.ADST_FLIPADST or Av1Const.H_FLIPADST or Av1Const.FLIPADST_FLIPADST;

		// 7.12.2 get_dc_quant( plane ) and get_ac_quant( plane ).
		int qindex = header.GetQIndex(false, segmentId, currentQIndex);
		int dcQ = DcQ(bitDepth, qindex + (plane == 0 ? header.DeltaQYDc : plane == 1 ? header.DeltaQUDc : header.DeltaQVDc));
		int acQ = AcQ(bitDepth, qindex + (plane == 0 ? 0 : plane == 1 ? header.DeltaQUAc : header.DeltaQVAc));

		// The quantizer matrix, when using_qmatrix is 1, PlaneTxType is below IDTX and SegQMLevel is below 15.
		byte[]? qm = null;
		int qmOffset = 0;
		if (header.UsingQmatrix && planeTxType < Av1Const.IDTX)
		{
			int qmLevel = header.SegQMLevel[plane, segmentId];
			if (qmLevel < 15)
			{
				qm = QuantizerMatrix;
				qmOffset = (((qmLevel * 2) + (plane > 0 ? 1 : 0)) * QmTotalSize) + Av1Tables.QmOffset[txSz];
			}
		}

		// 1. Dequant[ i ][ j ] for i = 0..(th-1), j = 0..(tw-1).
		int[] dequant = s.Dequant;
		long dqMin = -(1L << (7 + bitDepth)), dqMax = (1L << (7 + bitDepth)) - 1;
		for (int i = 0; i < th; i++)
		{
			for (int j = 0; j < tw; j++)
			{
				int pos = (i * tw) + j;
				int coeff = quant[pos];
				if (coeff == 0)
				{
					dequant[pos] = 0;
					continue;
				}

				long q = pos == 0 ? dcQ : acQ;
				if (qm != null)
				{
					q = Av1InverseTransform.Round2(q * qm[qmOffset + pos], 5);
				}

				long dq = coeff * q;
				long dq2 = dq < 0 ? -((-dq & 0xFFFFFF) / dqDenom) : (dq & 0xFFFFFF) / dqDenom;
				dequant[pos] = (int)MathCompat.Clamp(dq2, dqMin, dqMax);
			}
		}

		// 2. The 2D inverse transform (7.13.3) into Residual.
		int[] residual = s.Residual;
		Av1InverseTransform.Inverse2D(dequant, txSz, planeTxType, lossless, bitDepth, residual);

		// 3. CurrFrame[ plane ][ y + yy ][ x + xx ] = Clip1( CurrFrame[ plane ][ y + yy ][ x + xx ] + Residual[ i ][ j ] ),
		// for the samples inside the plane.
		Av1Plane p = frame.CurrFrame[plane];
		ushort[] data = p.Data;
		int stride = p.Stride;
		int maxValue = (1 << bitDepth) - 1;
		for (int i = 0; i < h; i++)
		{
			int yy = y + (flipUD ? h - i - 1 : i);
			if (yy < 0 || yy >= p.Height)
			{
				continue;
			}

			int rowOffset = yy * stride;
			int resOffset = i * w;
			for (int j = 0; j < w; j++)
			{
				int xx = x + (flipLR ? w - j - 1 : j);
				if (xx < 0 || xx >= p.Width)
				{
					continue;
				}

				int index = rowOffset + xx;
				data[index] = (ushort)MathCompat.Clamp(data[index] + residual[resOffset + j], 0, maxValue);
			}
		}
	}

	/// <summary>dc_q( b ) (7.12.2): Dc_Qlookup[ ( BitDepth - 8 ) &gt;&gt; 1 ][ Clip3( 0, 255, b ) ].</summary>
	/// <param name="bitDepth">BitDepth.</param>
	/// <param name="b">The quantizer index.</param>
	/// <returns>The dc quantizer.</returns>
	internal static int DcQ(int bitDepth, int b) => Av1Tables.DcQlookup[(((bitDepth - 8) >> 1) * 256) + MathCompat.Clamp(b, 0, 255)];

	/// <summary>ac_q( b ) (7.12.2): Ac_Qlookup[ ( BitDepth - 8 ) &gt;&gt; 1 ][ Clip3( 0, 255, b ) ].</summary>
	/// <param name="bitDepth">BitDepth.</param>
	/// <param name="b">The quantizer index.</param>
	/// <returns>The ac quantizer.</returns>
	internal static int AcQ(int bitDepth, int b) => Av1Tables.AcQlookup[(((bitDepth - 8) >> 1) * 256) + MathCompat.Clamp(b, 0, 255)];

	/// <summary>Reads the quantizer matrices from the embedded resource.</summary>
	/// <returns>The matrices.</returns>
	private static byte[] LoadQuantizerMatrix()
	{
		using Stream stream = typeof(Av1Reconstruct).Assembly.GetManifestResourceStream(QuantizerMatrixResource)
			?? throw new InvalidOperationException("The AV1 quantizer matrix resource is missing.");
		var qm = new byte[15 * 2 * QmTotalSize];
		int read = 0;
		while (read < qm.Length)
		{
			int n = stream.Read(qm, read, qm.Length - read);
			if (n <= 0)
			{
				throw new InvalidOperationException("The AV1 quantizer matrix resource is truncated.");
			}

			read += n;
		}

		return qm;
	}

	/// <summary>The per-thread scratch arrays.</summary>
	private sealed class Scratch
	{
		/// <summary>Gets Dequant[ i ][ j ] at i * tw + j.</summary>
		public int[] Dequant { get; } = new int[32 * 32];

		/// <summary>Gets Residual[ i ][ j ] at i * w + j.</summary>
		public int[] Residual { get; } = new int[64 * 64];
	}
}
