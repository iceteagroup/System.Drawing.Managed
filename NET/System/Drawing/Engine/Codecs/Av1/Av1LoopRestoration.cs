// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>
/// The loop restoration process (AV1 specification, 7.17): the Wiener filter and the self guided filter applied per
/// restoration unit, in stripes of 64 luma rows offset upwards by 8 rows, reading UpscaledCdefFrame inside the stripe
/// and UpscaledCurrFrame (deblocked, not CDEF filtered) on the 2 rows above and below it.
/// </summary>
/// <remarks>
/// The specification filters 4x4 luma blocks (and the matching chroma blocks); as its note in 7.17.1 allows, this
/// implementation filters the larger rectangles where a stripe meets a restoration unit, which have the same stripe,
/// unit and outputs: the stripes and the unit rows both start 8 luma rows above a multiple of 64, and a unit is a
/// multiple of 64 luma rows high.
/// </remarks>
internal sealed class Av1LoopRestoration
{
	/// <summary>The number of rows and columns read outside a block by the filters (3 for the 7-tap Wiener filter, and
	/// the radius 2 box plus 1 for the self guided filter).</summary>
	private const int Border = 3;

	private readonly int bitDepth;
	private readonly int[] source;
	private readonly int[] intermediate;
	private readonly int[] boxA;
	private readonly int[] boxB;
	private readonly int[] colSum;
	private readonly int[] colSq;
	private readonly int[] flt0;
	private readonly int[] flt1;
	private readonly int maxW;
	private readonly int maxH;
	private int sourceStride;

	/// <summary>Initializes a new instance of the <see cref="Av1LoopRestoration"/> class with the buffers for blocks of
	/// at most <paramref name="maxW"/> x <paramref name="maxH"/> samples.</summary>
	/// <param name="bitDepth">BitDepth.</param>
	/// <param name="maxW">The largest block width.</param>
	/// <param name="maxH">The largest block height.</param>
	internal Av1LoopRestoration(int bitDepth, int maxW, int maxH)
	{
		this.bitDepth = bitDepth;
		this.maxW = maxW;
		this.maxH = maxH;
		int padW = maxW + (2 * Border), padH = maxH + (2 * Border);
		this.source = new int[padW * padH];
		this.intermediate = new int[maxW * padH];
		this.boxA = new int[(maxW + 2) * (maxH + 2)];
		this.boxB = new int[(maxW + 2) * (maxH + 2)];
		this.colSum = new int[padW];
		this.colSq = new int[padW];
		this.flt0 = new int[maxW * maxH];
		this.flt1 = new int[maxW * maxH];
	}

	/// <summary>Runs the loop restoration process (7.17).</summary>
	/// <param name="frame">The frame (sizes, LrType, LrWiener, LrSgrSet, LrSgrXqd).</param>
	/// <param name="upscaledCurr">UpscaledCurrFrame.</param>
	/// <param name="upscaledCdef">UpscaledCdefFrame.</param>
	/// <param name="lrFrame">LrFrame, holding a copy of UpscaledCdefFrame (at least the visible frame of each plane);
	/// receives the restored samples.</param>
	public static void Apply(Av1Frame frame, Av1Plane[] upscaledCurr, Av1Plane[] upscaledCdef, Av1Plane[] lrFrame)
	{
		Av1FrameHeader hdr = frame.Header;
		if (!hdr.UsesLr)
		{
			return;
		}

		for (int plane = 0; plane < frame.NumPlanes; plane++)
		{
			Av1LrPlane? lr = frame.Lr[plane];
			if (hdr.FrameRestorationType[plane] == Av1Const.RESTORE_NONE || lr == null)
			{
				continue;
			}

			int subX = plane > 0 ? frame.SubX : 0;
			int subY = plane > 0 ? frame.SubY : 0;
			int unitSize = hdr.LoopRestorationSize[plane];
			int planeW = Round2(hdr.UpscaledWidth, subX);
			int planeH = Round2(hdr.FrameHeight, subY);
			var lrp = new Av1LoopRestoration(frame.BitDepth, Math.Min(planeW, 2 * unitSize), 64 >> subY);
			lrp.RestorePlane(lr, upscaledCurr[plane], upscaledCdef[plane], lrFrame[plane], unitSize, planeW, planeH, hdr.FrameHeight, subY);
		}
	}

	/// <summary>Restores one plane (7.17 and 7.17.1), stripe by stripe and unit by unit.</summary>
	/// <param name="lr">The restoration units of the plane.</param>
	/// <param name="curr">UpscaledCurrFrame[plane].</param>
	/// <param name="cdef">UpscaledCdefFrame[plane].</param>
	/// <param name="dst">LrFrame[plane].</param>
	/// <param name="unitSize">LoopRestorationSize[plane].</param>
	/// <param name="planeW">Round2(UpscaledWidth, subX).</param>
	/// <param name="planeH">Round2(FrameHeight, subY).</param>
	/// <param name="frameHeight">FrameHeight.</param>
	/// <param name="subY">The vertical subsampling of the plane.</param>
	internal void RestorePlane(Av1LrPlane lr, Av1Plane curr, Av1Plane cdef, Av1Plane dst, int unitSize, int planeW, int planeH, int frameHeight, int subY)
	{
		int unitRows = Math.Min(CountUnitsInFrame(unitSize, planeH), lr.UnitRows);
		int unitCols = Math.Min(CountUnitsInFrame(unitSize, planeW), lr.UnitCols);
		int planeEndX = planeW - 1, planeEndY = planeH - 1;

		// 7.17.1: the luma rows of the 4x4 blocks of stripe stripeNum are those with (lumaY + 8) / 64 == stripeNum.
		for (int stripeNum = 0; Math.Max(0, (stripeNum * 64) - 8) < frameHeight; stripeNum++)
		{
			int stripeStartY = ((-8) + (stripeNum * 64)) >> subY;
			int stripeEndY = stripeStartY + (64 >> subY) - 1;
			int lumaY = Math.Max(0, (stripeNum * 64) - 8);
			int y0 = Math.Max(0, stripeStartY);
			int y1 = Math.Min(planeEndY, stripeEndY);
			int unitRow = Math.Min(unitRows - 1, ((lumaY + 8) >> subY) / unitSize);
			for (int unitCol = 0; unitCol < unitCols; unitCol++)
			{
				int x0 = unitCol * unitSize;
				int x1 = unitCol == unitCols - 1 ? planeEndX : ((unitCol + 1) * unitSize) - 1;
				int unit = (unitRow * lr.UnitCols) + unitCol;
				int rType = lr.Type[unit];
				if (rType == Av1Const.RESTORE_NONE)
				{
					continue;
				}

				int w = x1 - x0 + 1, h = y1 - y0 + 1;
				this.GatherSource(curr, cdef, x0, y0, w, h, stripeStartY, stripeEndY, planeEndX, planeEndY);
				if (rType == Av1Const.RESTORE_WIENER)
				{
					this.Wiener(dst, x0, y0, w, h, lr.Wiener.AsSpan(unit * 6, 6));
				}
				else if (rType == Av1Const.RESTORE_SGRPROJ)
				{
					this.SelfGuided(dst, x0, y0, w, h, lr.SgrSet[unit], lr.SgrXqd[unit * 2], lr.SgrXqd[(unit * 2) + 1]);
				}
			}
		}
	}

	/// <summary>Restores one block whose rows all lie in one stripe and whose samples all belong to one unit.</summary>
	/// <param name="curr">UpscaledCurrFrame[plane].</param>
	/// <param name="cdef">UpscaledCdefFrame[plane].</param>
	/// <param name="dst">LrFrame[plane].</param>
	/// <param name="x0">The left column.</param>
	/// <param name="y0">The top row.</param>
	/// <param name="w">The width.</param>
	/// <param name="h">The height.</param>
	/// <param name="stripeStartY">StripeStartY.</param>
	/// <param name="stripeEndY">StripeEndY.</param>
	/// <param name="planeEndX">PlaneEndX.</param>
	/// <param name="planeEndY">PlaneEndY.</param>
	/// <param name="rType">RESTORE_WIENER or RESTORE_SGRPROJ.</param>
	/// <param name="wiener">LrWiener[plane][unitRow][unitCol]: the 3 vertical then the 3 horizontal coefficients.</param>
	/// <param name="set">LrSgrSet[plane][unitRow][unitCol].</param>
	/// <param name="xqd0">LrSgrXqd[plane][unitRow][unitCol][0].</param>
	/// <param name="xqd1">LrSgrXqd[plane][unitRow][unitCol][1].</param>
	internal void RestoreBlock(Av1Plane curr, Av1Plane cdef, Av1Plane dst, int x0, int y0, int w, int h, int stripeStartY, int stripeEndY, int planeEndX, int planeEndY, int rType, ReadOnlySpan<short> wiener, int set, int xqd0, int xqd1)
	{
		this.GatherSource(curr, cdef, x0, y0, w, h, stripeStartY, stripeEndY, planeEndX, planeEndY);
		if (rType == Av1Const.RESTORE_WIENER)
		{
			this.Wiener(dst, x0, y0, w, h, wiener);
		}
		else if (rType == Av1Const.RESTORE_SGRPROJ)
		{
			this.SelfGuided(dst, x0, y0, w, h, set, xqd0, xqd1);
		}
	}

	/// <summary>count_units_in_frame (5.9.20).</summary>
	/// <param name="unitSize">The unit size.</param>
	/// <param name="frameSize">The size of the plane.</param>
	/// <returns>The number of units.</returns>
	private static int CountUnitsInFrame(int unitSize, int frameSize) => Math.Max((frameSize + (unitSize >> 1)) / unitSize, 1);

	/// <summary>Round2 (4.7).</summary>
	/// <param name="x">The value.</param>
	/// <param name="n">The number of bits.</param>
	/// <returns>The rounded value.</returns>
	private static int Round2(int x, int n) => n == 0 ? x : (x + (1 << (n - 1))) >> n;

	/// <summary>Round2 (4.7) of a 64-bit value.</summary>
	/// <param name="x">The value.</param>
	/// <param name="n">The number of bits.</param>
	/// <returns>The rounded value.</returns>
	private static long Round2(long x, int n) => n == 0 ? x : (x + (1L << (n - 1))) >> n;

	/// <summary>
	/// The get source sample process (7.17.6) for the block and <see cref="Border"/> samples around it, into
	/// <see cref="source"/> (row r, column c of the block at (r + Border) * sourceStride + c + Border).
	/// </summary>
	private void GatherSource(Av1Plane curr, Av1Plane cdef, int x0, int y0, int w, int h, int stripeStartY, int stripeEndY, int planeEndX, int planeEndY)
	{
		if (w > this.maxW || h > this.maxH)
		{
			throw new InvalidOperationException("The loop restoration block is larger than the buffers.");
		}

		int stride = w + (2 * Border);
		this.sourceStride = stride;
		int[] src = this.source;
		for (int r = -Border; r < h + Border; r++)
		{
			int y = MathCompat.Clamp(y0 + r, 0, planeEndY);
			Av1Plane p;
			if (y < stripeStartY)
			{
				y = Math.Max(stripeStartY - 2, y);
				p = curr;
			}
			else if (y > stripeEndY)
			{
				y = Math.Min(stripeEndY + 2, y);
				p = curr;
			}
			else
			{
				p = cdef;
			}

			ushort[] data = p.Data;
			int row = y * p.Stride;
			int o = (r + Border) * stride;
			for (int c = -Border; c < w + Border; c++)
			{
				int x = MathCompat.Clamp(x0 + c, 0, planeEndX);
				src[o + c + Border] = data[row + x];
			}
		}
	}

	/// <summary>The Wiener filter process (7.17.4) of a block, with the Wiener coefficient process (7.17.5).</summary>
	private void Wiener(Av1Plane dst, int x0, int y0, int w, int h, ReadOnlySpan<short> coeffs)
	{
		// 7.17.5: vfilter from LrWiener[...][0], hfilter from LrWiener[...][1].
		Span<int> vfilter = stackalloc int[7];
		Span<int> hfilter = stackalloc int[7];
		vfilter[3] = 128;
		hfilter[3] = 128;
		for (int i = 0; i < 3; i++)
		{
			int c = coeffs[i];
			vfilter[i] = c;
			vfilter[6 - i] = c;
			vfilter[3] -= 2 * c;
			c = coeffs[3 + i];
			hfilter[i] = c;
			hfilter[6 - i] = c;
			hfilter[3] -= 2 * c;
		}

		// 7.11.3.2 with isCompound equal to 0.
		int interRound0 = this.bitDepth == 12 ? 5 : 3;
		int interRound1 = this.bitDepth == 12 ? 9 : 11;
		int offset = 1 << (this.bitDepth + Av1Const.FILTER_BITS - interRound0 - 1);
		int limit = (1 << (this.bitDepth + 1 + Av1Const.FILTER_BITS - interRound0)) - 1;
		int[] src = this.source;
		int stride = this.sourceStride;
		int[] inter = this.intermediate;
		for (int r = 0; r < h + 6; r++)
		{
			int s0 = r * stride;
			int o = r * w;
			for (int c = 0; c < w; c++)
			{
				int s = 0;
				int p = s0 + c;
				for (int t = 0; t < 7; t++)
				{
					s += hfilter[t] * src[p + t];
				}

				inter[o + c] = MathCompat.Clamp(Round2(s, interRound0), -offset, limit - offset);
			}
		}

		int maxValue = (1 << this.bitDepth) - 1;
		ushort[] d = dst.Data;
		for (int r = 0; r < h; r++)
		{
			int o = ((y0 + r) * dst.Stride) + x0;
			for (int c = 0; c < w; c++)
			{
				int s = 0;
				for (int t = 0; t < 7; t++)
				{
					s += vfilter[t] * inter[((r + t) * w) + c];
				}

				d[o + c] = (ushort)MathCompat.Clamp(Round2(s, interRound1), 0, maxValue);
			}
		}
	}

	/// <summary>The self guided filter process (7.17.2) of a block.</summary>
	private void SelfGuided(Av1Plane dst, int x0, int y0, int w, int h, int set, int xqd0, int xqd1)
	{
		byte[] sgr = Av1Tables.SgrParams;
		int r0 = sgr[set * 4], r1 = sgr[(set * 4) + 2];
		if (r0 != 0)
		{
			this.BoxFilter(w, h, set, 0, this.flt0);
		}

		if (r1 != 0)
		{
			this.BoxFilter(w, h, set, 1, this.flt1);
		}

		int w0 = xqd0;
		int w1 = xqd1;
		int w2 = (1 << Av1Const.SGRPROJ_PRJ_BITS) - w0 - w1;
		int maxValue = (1 << this.bitDepth) - 1;
		int[] src = this.source;
		int stride = this.sourceStride;
		ushort[] d = dst.Data;
		for (int i = 0; i < h; i++)
		{
			int o = ((y0 + i) * dst.Stride) + x0;
			int so = ((i + Border) * stride) + Border;
			for (int j = 0; j < w; j++)
			{
				int u = src[so + j] << Av1Const.SGRPROJ_RST_BITS;
				int v = w1 * u;
				v += r0 != 0 ? w0 * this.flt0[(i * w) + j] : w0 * u;
				v += r1 != 0 ? w2 * this.flt1[(i * w) + j] : w2 * u;
				int s = Round2(v, Av1Const.SGRPROJ_RST_BITS + Av1Const.SGRPROJ_PRJ_BITS);
				d[o + j] = (ushort)MathCompat.Clamp(s, 0, maxValue);
			}
		}
	}

	/// <summary>The box filter process (7.17.3) of a block, into <paramref name="f"/> (row i at i * w).</summary>
	private void BoxFilter(int w, int h, int set, int pass, int[] f)
	{
		byte[] sgr = Av1Tables.SgrParams;
		int r = sgr[(set * 4) + (pass * 2)];
		int eps = sgr[(set * 4) + (pass * 2) + 1];
		int n = ((2 * r) + 1) * ((2 * r) + 1);
		int n2e = n * n * eps;
		int s = ((1 << Av1Const.SGRPROJ_MTABLE_BITS) + (n2e / 2)) / n2e;
		int oneOverN = ((1 << Av1Const.SGRPROJ_RECIP_BITS) + (n / 2)) / n;
		int shiftA = 2 * (this.bitDepth - 8), shiftB = this.bitDepth - 8;
		int[] src = this.source;
		int stride = this.sourceStride;
		int[] colSum = this.colSum, colSq = this.colSq;
		int[] boxA = this.boxA, boxB = this.boxB;
		int abStride = w + 2;

		// A[i][j] and B[i][j] for i = -1..h, j = -1..w, at (i + 1) * abStride + j + 1. When pass is 0 only the odd rows
		// are used.
		for (int i = -1; i < h + 1; i++)
		{
			if (pass == 0 && (i & 1) == 0)
			{
				continue;
			}

			// The sums over dy = -r..r of each source column.
			for (int c = 0; c < stride; c++)
			{
				int sum = 0, sq = 0;
				for (int dy = -r; dy <= r; dy++)
				{
					int v = src[((i + dy + Border) * stride) + c];
					sum += v;
					sq += v * v;
				}

				colSum[c] = sum;
				colSq[c] = sq;
			}

			int o = (i + 1) * abStride;
			for (int j = -1; j < w + 1; j++)
			{
				int a = 0, b = 0;
				for (int dx = -r; dx <= r; dx++)
				{
					a += colSq[j + dx + Border];
					b += colSum[j + dx + Border];
				}

				a = Round2(a, shiftA);
				int dd = Round2(b, shiftB);
				long p = Math.Max(0L, ((long)a * n) - ((long)dd * dd));
				long z = Round2(p * s, Av1Const.SGRPROJ_MTABLE_BITS);
				int a2;
				if (z >= 255)
				{
					a2 = 256;
				}
				else if (z == 0)
				{
					a2 = 1;
				}
				else
				{
					a2 = (int)(((z << Av1Const.SGRPROJ_SGR_BITS) + (z / 2)) / (z + 1));
				}

				long b2 = (long)((1 << Av1Const.SGRPROJ_SGR_BITS) - a2) * b * oneOverN;
				boxA[o + j + 1] = a2;
				boxB[o + j + 1] = (int)Round2(b2, Av1Const.SGRPROJ_RECIP_BITS);
			}
		}

		for (int i = 0; i < h; i++)
		{
			int shift = pass == 0 && (i & 1) != 0 ? 4 : 5;
			int so = ((i + Border) * stride) + Border;
			for (int j = 0; j < w; j++)
			{
				int a = 0, b = 0;
				for (int dy = -1; dy <= 1; dy++)
				{
					int ro = ((i + dy + 1) * abStride) + j + 1;
					for (int dx = -1; dx <= 1; dx++)
					{
						int weight;
						if (pass == 0)
						{
							weight = ((i + dy) & 1) != 0 ? (dx == 0 ? 6 : 5) : 0;
						}
						else
						{
							weight = dx == 0 || dy == 0 ? 4 : 3;
						}

						if (weight != 0)
						{
							a += weight * boxA[ro + dx];
							b += weight * boxB[ro + dx];
						}
					}
				}

				int v = (a * src[so + j]) + b;
				f[(i * w) + j] = Round2(v, Av1Const.SGRPROJ_SGR_BITS + shift - Av1Const.SGRPROJ_RST_BITS);
			}
		}
	}
}

/// <summary>The post filters of decode_frame_wrapup (AV1 specification, 7.4) that follow the loop filter.</summary>
internal static class Av1PostFilter
{
	/// <summary>
	/// The post filters of decode_frame_wrapup after the loop filter: CDEF (7.15, when enabled for the frame),
	/// superres upscaling (7.16, when use_superres), loop restoration (7.17, when UsesLr). Stages that are off pass
	/// their input through.
	/// </summary>
	/// <param name="frame">The frame; frame.CurrFrame holds the deblocked frame on entry (it may be modified or reused).</param>
	/// <returns>The planes of LrFrame, sized exactly to the visible frame of each plane:
	/// ((UpscaledWidth + subX) &gt;&gt; subX) x ((FrameHeight + subY) &gt;&gt; subY).</returns>
	public static Av1Plane[] Apply(Av1Frame frame)
	{
		Av1FrameHeader hdr = frame.Header;

		// decode_frame_wrapup step 2: CdefFrame from CurrFrame.
		Av1Plane[] cdef = Av1Cdef.Apply(frame);

		bool usesLr = false;
		if (hdr.UsesLr)
		{
			for (int plane = 0; plane < frame.NumPlanes; plane++)
			{
				usesLr |= hdr.FrameRestorationType[plane] != Av1Const.RESTORE_NONE && frame.Lr[plane] != null;
			}
		}

		// Steps 3 and 4: UpscaledCdefFrame and UpscaledCurrFrame (only read by loop restoration; the same planes when
		// CDEF changed nothing).
		Av1Plane[] upscaledCdef = Av1Superres.Upscale(frame, cdef);
		Av1Plane[]? upscaledCurr = null;
		if (usesLr)
		{
			upscaledCurr = ReferenceEquals(cdef, frame.CurrFrame) ? upscaledCdef : Av1Superres.Upscale(frame, frame.CurrFrame);
		}

		// Step 5: LrFrame is a copy of UpscaledCdefFrame, restored where the units ask for it.
		var lrFrame = new Av1Plane[frame.NumPlanes];
		for (int plane = 0; plane < frame.NumPlanes; plane++)
		{
			int subX = plane > 0 ? frame.SubX : 0;
			int subY = plane > 0 ? frame.SubY : 0;
			int w = (hdr.UpscaledWidth + subX) >> subX;
			int h = (hdr.FrameHeight + subY) >> subY;
			Av1Plane src = upscaledCdef[plane];
			if (!usesLr && src.Width == w && src.Height == h && src.Stride == w)
			{
				lrFrame[plane] = src;
				continue;
			}

			var dst = new Av1Plane(w, h);
			for (int y = 0; y < h; y++)
			{
				Array.Copy(src.Data, y * src.Stride, dst.Data, y * dst.Stride, w);
			}

			lrFrame[plane] = dst;
		}

		if (usesLr)
		{
			Av1LoopRestoration.Apply(frame, upscaledCurr!, upscaledCdef, lrFrame);
		}

		return lrFrame;
	}
}
