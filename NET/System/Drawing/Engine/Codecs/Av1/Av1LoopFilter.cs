// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>
/// The deblocking loop filter of the AV1 specification (7.14), applied in place to <see cref="Av1Frame.CurrFrame"/>.
/// </summary>
/// <remarks>
/// The edge, size and level derivations follow 7.14.2 to 7.14.5 literally; the sample filters (7.14.6) work on the
/// plane buffers directly, with the sample offset along the filter direction as a stride, for every bit depth.
/// </remarks>
internal static class Av1LoopFilter
{
	/// <summary>The number of samples along an edge filtered by one call of the edge loop filter process (MI_SIZE).</summary>
	private const int MiSize = Av1Const.MI_SIZE;

	/// <summary>
	/// 7.14.1: applies the loop filter to <c>frame.CurrFrame</c> in place, for every plane, when loop_filter_level[0]
	/// or loop_filter_level[1] is nonzero (7.21, decode frame wrapup, step 1).
	/// </summary>
	/// <param name="frame">The frame.</param>
	public static void Apply(Av1Frame frame)
	{
		Av1FrameHeader header = frame.Header;
		if (header.LoopFilterLevel[0] == 0 && header.LoopFilterLevel[1] == 0)
		{
			return;
		}

		// The samples p(n+1) .. q(n) of the wide filter (7.14.6.4): at most 7 + 7.
		Span<int> taps = stackalloc int[14];
		for (int plane = 0; plane < frame.NumPlanes; plane++)
		{
			if (plane != 0 && header.LoopFilterLevel[1 + plane] == 0)
			{
				continue;
			}

			int rowStep = plane == 0 ? 1 : 1 << frame.SubY;
			int colStep = plane == 0 ? 1 : 1 << frame.SubX;

			// All vertical edges (pass 0) of the plane, then all horizontal edges (pass 1).
			for (int pass = 0; pass < 2; pass++)
			{
				for (int row = 0; row < frame.MiRows; row += rowStep)
				{
					for (int col = 0; col < frame.MiCols; col += colStep)
					{
						EdgeLoopFilter(frame, plane, pass, row, col, taps);
					}
				}
			}
		}
	}

	/// <summary>7.14.2: the edge loop filter process of the MI_SIZE samples of one edge.</summary>
	/// <param name="frame">The frame.</param>
	/// <param name="plane">The plane.</param>
	/// <param name="pass">0 for a vertical edge, 1 for a horizontal edge.</param>
	/// <param name="row">The luma mi row.</param>
	/// <param name="col">The luma mi column.</param>
	/// <param name="taps">Scratch space for the wide filter.</param>
	private static void EdgeLoopFilter(Av1Frame frame, int plane, int pass, int row, int col, Span<int> taps)
	{
		Av1FrameHeader header = frame.Header;
		int subX = plane == 0 ? 0 : frame.SubX;
		int subY = plane == 0 ? 0 : frame.SubY;
		int dx = pass == 0 ? 1 : 0;
		int dy = pass == 0 ? 0 : 1;
		int x = col * MiSize;
		int y = row * MiSize;
		row |= subY;
		col |= subX;

		// onScreen: both sides of the boundary lie in the visible area.
		if (x >= header.FrameWidth || y >= header.FrameHeight || (pass == 0 && x == 0) || (pass == 1 && y == 0))
		{
			return;
		}

		int xP = x >> subX;
		int yP = y >> subY;
		int prevRow = row - (dy << subY);
		int prevCol = col - (dx << subX);
		int mi = frame.Mi(row, col);
		int miSize = frame.MiSizes[mi];
		byte[] lfTxSizes = frame.LoopfilterTxSizes[plane];
		int txSz = lfTxSizes[frame.Mi(row >> subY, col >> subX)];
		bool skip = frame.Skips[mi];

		// isIntra: RefFrames[row][col][0] <= INTRA_FRAME, which holds for every block of an intra frame.
		const bool IsIntra = true;
		int prevTxSz = lfTxSizes[frame.Mi(prevRow >> subY, prevCol >> subX)];

		// isTxEdge: the samples cross a transform block edge.
		bool isTxEdge = pass == 0 ? (xP % Av1Tables.TxWidth[txSz]) == 0 : (yP % Av1Tables.TxHeight[txSz]) == 0;

		// applyFilter: isTxEdge && (isBlockEdge || !skip || isIntra); isBlockEdge is evaluated only when needed.
		bool applyFilter = isTxEdge && (IsIntra || !skip || IsBlockEdge(frame, miSize, plane, pass, xP, yP));
		if (!applyFilter)
		{
			return;
		}

		// 7.14.3: filter size process.
		int baseSize = pass == 0
			? Math.Min(Av1Tables.TxWidth[prevTxSz], Av1Tables.TxWidth[txSz])
			: Math.Min(Av1Tables.TxHeight[prevTxSz], Av1Tables.TxHeight[txSz]);
		int filterSize = Math.Min(plane == 0 ? 16 : 8, baseSize);

		// 7.14.4: adaptive filter strength, from the block on the other side of the boundary when lvl is 0.
		int lvl = FilterLevel(frame, row, col, plane, pass);
		if (lvl == 0)
		{
			lvl = FilterLevel(frame, prevRow, prevCol, plane, pass);
		}

		if (lvl == 0)
		{
			return;
		}

		GetLimits(header.LoopFilterSharpness, lvl, out int limit, out int blimit, out int thresh);
		Av1Plane p = frame.CurrFrame[plane];
		int stride = p.Stride;

		// Offset of a sample across the boundary (dx, dy) and along it (dy, dx).
		int step = pass == 0 ? 1 : stride;
		int along = pass == 0 ? stride : 1;
		int pos = (yP * stride) + xP;
		for (int i = 0; i < MiSize; i++, pos += along)
		{
			SampleFilter(p.Data, pos, step, plane, limit, blimit, thresh, filterSize, frame.BitDepth, taps);
		}
	}

	/// <summary>7.14.2: isBlockEdge, whether the samples cross a prediction block edge.</summary>
	/// <param name="frame">The frame.</param>
	/// <param name="miSize">MiSize of the block.</param>
	/// <param name="plane">The plane.</param>
	/// <param name="pass">The pass.</param>
	/// <param name="xP">The column in the plane.</param>
	/// <param name="yP">The row in the plane.</param>
	/// <returns>isBlockEdge.</returns>
	private static bool IsBlockEdge(Av1Frame frame, int miSize, int plane, int pass, int xP, int yP)
	{
		// planeSize = get_plane_residual_size(MiSize, plane) (5.11.38).
		int subX = plane > 0 ? frame.SubX : 0;
		int subY = plane > 0 ? frame.SubY : 0;
		int planeSize = Av1Tables.SubsampledSize[(((miSize * 2) + subX) * 2) + subY];
		if (planeSize >= Av1Const.BLOCK_SIZES)
		{
			// BLOCK_INVALID, which conformance excludes.
			return true;
		}

		return pass == 0
			? (xP % (Av1Tables.Num4x4BlocksWide[planeSize] * 4)) == 0
			: (yP % (Av1Tables.Num4x4BlocksHigh[planeSize] * 4)) == 0;
	}

	/// <summary>7.14.4 and 7.14.5: the filter level lvl of the block at a mi position.</summary>
	/// <param name="frame">The frame.</param>
	/// <param name="row">The mi row.</param>
	/// <param name="col">The mi column.</param>
	/// <param name="plane">The plane.</param>
	/// <param name="pass">The pass.</param>
	/// <returns>lvl.</returns>
	private static int FilterLevel(Av1Frame frame, int row, int col, int plane, int pass)
	{
		Av1FrameHeader header = frame.Header;
		int mi = frame.Mi(row, col);
		int segment = frame.SegmentIds[mi];

		// ref = RefFrames[row][col][0]: INTRA_FRAME in an intra frame.
		const int Ref = Av1Const.INTRA_FRAME;
		int mode = frame.YModes[mi];
		int modeType = mode >= Av1Const.NEARESTMV && mode != Av1Const.GLOBALMV && mode != Av1Const.GLOBAL_GLOBALMV ? 1 : 0;

		// 7.14.5: i = (plane == 0) ? pass : (plane + 1).
		int i = plane == 0 ? pass : plane + 1;

		// deltaLF: DeltaLFs stay 0 when delta_lf_present is 0 (5.11.4).
		int deltaLF = 0;
		if (header.DeltaLfPresent)
		{
			deltaLF = frame.DeltaLFs[(mi * 4) + (header.DeltaLfMulti ? i : 0)];
		}

		int baseFilterLevel = MathCompat.Clamp(deltaLF + header.LoopFilterLevel[i], 0, Av1Const.MAX_LOOP_FILTER);
		int lvlSeg = baseFilterLevel;
		int feature = Av1Const.SEG_LVL_ALT_LF_Y_V + i;
		if (header.SegFeatureActive(segment, feature))
		{
			lvlSeg = MathCompat.Clamp(header.FeatureData[segment, feature] + lvlSeg, 0, Av1Const.MAX_LOOP_FILTER);
		}

		if (header.LoopFilterDeltaEnabled)
		{
			int nShift = lvlSeg >> 5;
#pragma warning disable CS0162 // Unreachable code: the inter branch is kept to mirror the specification.
			if (Ref == Av1Const.INTRA_FRAME)
			{
				lvlSeg += header.LoopFilterRefDeltas[Av1Const.INTRA_FRAME] << nShift;
			}
			else
			{
				lvlSeg += (header.LoopFilterRefDeltas[Ref] << nShift) + (header.LoopFilterModeDeltas[modeType] << nShift);
			}
#pragma warning restore CS0162

			lvlSeg = MathCompat.Clamp(lvlSeg, 0, Av1Const.MAX_LOOP_FILTER);
		}

		return lvlSeg;
	}

	/// <summary>7.14.4: limit, blimit and thresh from lvl and loop_filter_sharpness.</summary>
	/// <param name="sharpness">loop_filter_sharpness.</param>
	/// <param name="lvl">The filter level.</param>
	/// <param name="limit">The limit.</param>
	/// <param name="blimit">The blimit.</param>
	/// <param name="thresh">The thresh.</param>
	internal static void GetLimits(int sharpness, int lvl, out int limit, out int blimit, out int thresh)
	{
		int shift = sharpness > 4 ? 2 : sharpness > 0 ? 1 : 0;
		limit = sharpness > 0 ? MathCompat.Clamp(lvl >> shift, 1, 9 - sharpness) : Math.Max(1, lvl >> shift);
		blimit = (2 * (lvl + 2)) + limit;
		thresh = lvl >> 4;
	}

	/// <summary>7.14.6: the sample filtering process across the boundary before the sample at <paramref name="pos"/>.</summary>
	/// <param name="data">The plane samples.</param>
	/// <param name="pos">The index of q0.</param>
	/// <param name="step">The index offset of one sample across the boundary (dx, dy).</param>
	/// <param name="plane">The plane.</param>
	/// <param name="limit">The limit.</param>
	/// <param name="blimit">The blimit.</param>
	/// <param name="thresh">The thresh.</param>
	/// <param name="filterSize">The maximum filter size.</param>
	/// <param name="bitDepth">BitDepth.</param>
	/// <param name="taps">Scratch space of 14 samples for the wide filter.</param>
	internal static void SampleFilter(ushort[] data, int pos, int step, int plane, int limit, int blimit, int thresh, int filterSize, int bitDepth, Span<int> taps)
	{
		// 7.14.6.2: filter mask process.
		int bd = bitDepth - 8;
		int q0 = data[pos], q1 = data[pos + step];
		int p0 = data[pos - step], p1 = data[pos - (2 * step)];

		int threshBd = thresh << bd;
		bool hevMask = Math.Abs(p1 - p0) > threshBd || Math.Abs(q1 - q0) > threshBd;

		int filterLen = filterSize == 4 ? 4 : plane != 0 ? 6 : filterSize == 8 ? 8 : 16;

		int limitBd = limit << bd;
		int blimitBd = blimit << bd;
		if (Math.Abs(p1 - p0) > limitBd || Math.Abs(q1 - q0) > limitBd
			|| (Math.Abs(p0 - q0) * 2) + (Math.Abs(p1 - q1) / 2) > blimitBd)
		{
			return;
		}

		int p2 = 0, q2 = 0, p3 = 0, q3 = 0;
		if (filterLen >= 6)
		{
			p2 = data[pos - (3 * step)];
			q2 = data[pos + (2 * step)];
			if (Math.Abs(p2 - p1) > limitBd || Math.Abs(q2 - q1) > limitBd)
			{
				return;
			}
		}

		if (filterLen >= 8)
		{
			p3 = data[pos - (4 * step)];
			q3 = data[pos + (3 * step)];
			if (Math.Abs(p3 - p2) > limitBd || Math.Abs(q3 - q2) > limitBd)
			{
				return;
			}
		}

		// filterMask is 1 here.
		int thresholdBd = 1 << bd;
		bool flatMask = false;
		if (filterSize >= 8)
		{
			flatMask = Math.Abs(p1 - p0) <= thresholdBd && Math.Abs(q1 - q0) <= thresholdBd
				&& Math.Abs(p2 - p0) <= thresholdBd && Math.Abs(q2 - q0) <= thresholdBd;
			if (filterLen >= 8)
			{
				flatMask &= Math.Abs(p3 - p0) <= thresholdBd && Math.Abs(q3 - q0) <= thresholdBd;
			}
		}

		if (filterSize == 4 || !flatMask)
		{
			NarrowFilter(data, pos, step, hevMask, p1, p0, q0, q1, bd);
			return;
		}

		bool flatMask2 = false;
		if (filterSize >= 16)
		{
			flatMask2 = Math.Abs(data[pos - (7 * step)] - p0) <= thresholdBd
				&& Math.Abs(data[pos + (6 * step)] - q0) <= thresholdBd
				&& Math.Abs(data[pos - (6 * step)] - p0) <= thresholdBd
				&& Math.Abs(data[pos + (5 * step)] - q0) <= thresholdBd
				&& Math.Abs(data[pos - (5 * step)] - p0) <= thresholdBd
				&& Math.Abs(data[pos + (4 * step)] - q0) <= thresholdBd;
		}

		WideFilter(data, pos, step, plane, filterSize == 8 || !flatMask2 ? 3 : 4, taps);
	}

	/// <summary>7.14.6.3: the narrow filter process.</summary>
	/// <param name="data">The plane samples.</param>
	/// <param name="pos">The index of q0.</param>
	/// <param name="step">The index offset of one sample across the boundary.</param>
	/// <param name="hevMask">hevMask.</param>
	/// <param name="p1">The sample p1.</param>
	/// <param name="p0">The sample p0.</param>
	/// <param name="q0">The sample q0.</param>
	/// <param name="q1">The sample q1.</param>
	/// <param name="bd">BitDepth - 8.</param>
	private static void NarrowFilter(ushort[] data, int pos, int step, bool hevMask, int p1, int p0, int q0, int q1, int bd)
	{
		// filter4_clamp: Clip3(-(1 << (BitDepth - 1)), (1 << (BitDepth - 1)) - 1, value).
		int lo = -(1 << (bd + 7)), hi = (1 << (bd + 7)) - 1;
		int offset = 0x80 << bd;
		int ps1 = p1 - offset, ps0 = p0 - offset, qs0 = q0 - offset, qs1 = q1 - offset;
		int filter = hevMask ? MathCompat.Clamp(ps1 - qs1, lo, hi) : 0;
		filter = MathCompat.Clamp(filter + (3 * (qs0 - ps0)), lo, hi);
		int filter1 = MathCompat.Clamp(filter + 4, lo, hi) >> 3;
		int filter2 = MathCompat.Clamp(filter + 3, lo, hi) >> 3;
		data[pos] = (ushort)(MathCompat.Clamp(qs0 - filter1, lo, hi) + offset);
		data[pos - step] = (ushort)(MathCompat.Clamp(ps0 + filter2, lo, hi) + offset);
		if (!hevMask)
		{
			// Round2(filter1, 1).
			filter = (filter1 + 1) >> 1;
			data[pos + step] = (ushort)(MathCompat.Clamp(qs1 - filter, lo, hi) + offset);
			data[pos - (2 * step)] = (ushort)(MathCompat.Clamp(ps1 + filter, lo, hi) + offset);
		}
	}

	/// <summary>7.14.6.4: the wide filter process.</summary>
	/// <param name="data">The plane samples.</param>
	/// <param name="pos">The index of q0.</param>
	/// <param name="step">The index offset of one sample across the boundary.</param>
	/// <param name="plane">The plane.</param>
	/// <param name="log2Size">The base 2 logarithm of the number of taps (3 or 4).</param>
	/// <param name="taps">Scratch space of 14 samples.</param>
	private static void WideFilter(ushort[] data, int pos, int step, int plane, int log2Size, Span<int> taps)
	{
		int n = log2Size == 4 ? 6 : plane == 0 ? 3 : 2;
		int n2 = log2Size == 3 && plane == 0 ? 0 : 1;

		// taps[k + n + 1] holds the sample at offset k, for k = -(n + 1) .. n, so that every F[i] reads unfiltered samples.
		for (int k = -(n + 1); k <= n; k++)
		{
			taps[k + n + 1] = data[pos + (k * step)];
		}

		int round = 1 << (log2Size - 1);
		for (int i = -n; i < n; i++)
		{
			int t = 0;
			for (int j = -n; j <= n; j++)
			{
				int p = MathCompat.Clamp(i + j, -(n + 1), n);
				int tap = Math.Abs(j) <= n2 ? 2 : 1;
				t += taps[p + n + 1] * tap;
			}

			// F[i] = Round2(t, log2Size).
			data[pos + (i * step)] = (ushort)((t + round) >> log2Size);
		}
	}
}
