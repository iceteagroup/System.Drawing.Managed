// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>
/// The CDEF process (AV1 specification, 7.15): the constrained directional enhancement filter, applied to each 8x8
/// block of the deblocked frame (CurrFrame), producing CdefFrame.
/// </summary>
internal static class Av1Cdef
{
	/// <summary>The value of a sample of the padded block that lies outside the frame (CdefAvailable equal to 0).</summary>
	private const int Unavailable = int.MinValue;

	/// <summary>The stride of the padded block: 8 samples and 2 on each side.</summary>
	private const int PadStride = 12;

	/// <summary>Returns whether the CDEF process changes any sample of the frame: some 64x64 block has a cdef_idx other
	/// than -1 whose strengths are not all zero (otherwise CdefFrame equals CurrFrame).</summary>
	/// <param name="frame">The frame.</param>
	/// <returns><see langword="true"/> when filtering is needed.</returns>
	public static bool IsActive(Av1Frame frame)
	{
		Av1FrameHeader h = frame.Header;
		foreach (sbyte idx in frame.CdefIdx)
		{
			if (idx < 0)
			{
				continue;
			}

			int strengths = h.CdefYPriStrength[idx] | h.CdefYSecStrength[idx];
			if (frame.NumPlanes > 1)
			{
				strengths |= h.CdefUvPriStrength[idx] | h.CdefUvSecStrength[idx];
			}

			if (strengths != 0)
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Runs the CDEF process (7.15) on frame.CurrFrame.</summary>
	/// <param name="frame">The frame, CurrFrame holding the deblocked samples (not modified).</param>
	/// <returns>CdefFrame: new planes the size of the CurrFrame planes, or frame.CurrFrame itself when no sample changes.</returns>
	public static Av1Plane[] Apply(Av1Frame frame)
	{
		if (!IsActive(frame))
		{
			return frame.CurrFrame;
		}

		// 7.15.1: every 8x8 block is first copied to CdefFrame; filtered blocks are overwritten below.
		var cdef = new Av1Plane[frame.NumPlanes];
		for (int plane = 0; plane < frame.NumPlanes; plane++)
		{
			cdef[plane] = frame.CurrFrame[plane].Clone();
		}

		int[] pad = new int[PadStride * PadStride];
		for (int r = 0; r < frame.MiRows; r += 2)
		{
			for (int c = 0; c < frame.MiCols; c += 2)
			{
				int idx = frame.CdefIdx[((r >> 4) * frame.CdefCols) + (c >> 4)];
				if (idx >= 0)
				{
					FilterBlock8x8(frame, cdef, pad, r, c, idx);
				}
			}
		}

		return cdef;
	}

	/// <summary>The CDEF block process (7.15.1) after the copy, for a block with idx not equal to -1.</summary>
	/// <param name="frame">The frame.</param>
	/// <param name="cdef">CdefFrame.</param>
	/// <param name="pad">A scratch buffer of 12x12 values.</param>
	/// <param name="r">The mi row of the 8x8 block.</param>
	/// <param name="c">The mi column of the 8x8 block.</param>
	/// <param name="idx">cdef_idx of the 64x64 block.</param>
	private static void FilterBlock8x8(Av1Frame frame, Av1Plane[] cdef, int[] pad, int r, int c, int idx)
	{
		bool[] skips = frame.Skips;
		if (skips[frame.Mi(r, c)] && skips[frame.Mi(r + 1, c)] && skips[frame.Mi(r, c + 1)] && skips[frame.Mi(r + 1, c + 1)])
		{
			return;
		}

		Av1FrameHeader h = frame.Header;
		int coeffShift = frame.BitDepth - 8;
		int yPri = h.CdefYPriStrength[idx] << coeffShift;
		int ySec = h.CdefYSecStrength[idx] << coeffShift;
		int uvPri = frame.NumPlanes > 1 ? h.CdefUvPriStrength[idx] << coeffShift : 0;
		int uvSec = frame.NumPlanes > 1 ? h.CdefUvSecStrength[idx] << coeffShift : 0;

		// 7.15.2: the direction is only used when a primary strength is not zero (dir is 0 and priStr is 0 otherwise).
		int yDir = 0, var = 0;
		if (yPri != 0 || uvPri != 0)
		{
			Av1Plane luma = frame.CurrFrame[0];
			yDir = Direction(luma.Data, (r * 4 * luma.Stride) + (c * 4), luma.Stride, frame.BitDepth, out var);
		}

		// 7.15.1 steps 1-7: luma.
		int priStr = yPri;
		int secStr = ySec;
		int dir = priStr == 0 ? 0 : yDir;
		int varStr = (var >> 6) != 0 ? Math.Min(FloorLog2(var >> 6), 12) : 0;
		priStr = var != 0 ? ((priStr * (4 + varStr)) + 8) >> 4 : 0;
		int damping = h.CdefDamping + coeffShift;
		if (priStr != 0 || secStr != 0)
		{
			FilterBlock(frame.CurrFrame[0], cdef[0], pad, c * 4, r * 4, 8, 8, frame.MiCols * 4, frame.MiRows * 4, priStr, secStr, damping, dir, coeffShift);
		}

		if (frame.NumPlanes == 1 || (uvPri == 0 && uvSec == 0))
		{
			return;
		}

		// 7.15.1 steps 8-13: chroma.
		int subX = frame.SubX, subY = frame.SubY;
		dir = uvPri == 0 ? 0 : Av1Tables.CdefUvDir[(((subX * 2) + subY) * 8) + yDir];
		damping = h.CdefDamping + coeffShift - 1;
		int x0 = (c * 4) >> subX, y0 = (r * 4) >> subY;
		int availW = (frame.MiCols * 4) >> subX, availH = (frame.MiRows * 4) >> subY;
		for (int plane = 1; plane < 3; plane++)
		{
			FilterBlock(frame.CurrFrame[plane], cdef[plane], pad, x0, y0, 8 >> subX, 8 >> subY, availW, availH, uvPri, uvSec, damping, dir, coeffShift);
		}
	}

	/// <summary>The CDEF direction process (7.15.2) of the 8x8 luma block at <paramref name="offset"/>.</summary>
	/// <param name="data">The luma samples.</param>
	/// <param name="offset">The index of the top-left sample of the block.</param>
	/// <param name="stride">The distance between rows.</param>
	/// <param name="bitDepth">BitDepth.</param>
	/// <param name="var">Receives var, the variance of the block.</param>
	/// <returns>yDir, the direction of the block.</returns>
	internal static int Direction(ushort[] data, int offset, int stride, int bitDepth, out int var)
	{
		Span<int> partial = stackalloc int[8 * 15];
		Span<long> cost = stackalloc long[8];
		partial.Clear();
		cost.Clear();
		int shift = bitDepth - 8;
		for (int i = 0; i < 8; i++)
		{
			int row = offset + (i * stride);
			for (int j = 0; j < 8; j++)
			{
				int x = (data[row + j] >> shift) - 128;
				partial[(0 * 15) + i + j] += x;
				partial[(1 * 15) + i + (j / 2)] += x;
				partial[(2 * 15) + i] += x;
				partial[(3 * 15) + 3 + i - (j / 2)] += x;
				partial[(4 * 15) + 7 + i - j] += x;
				partial[(5 * 15) + 3 - (i / 2) + j] += x;
				partial[(6 * 15) + j] += x;
				partial[(7 * 15) + (i / 2) + j] += x;
			}
		}

		ushort[] div = Av1Tables.DivTable;
		for (int i = 0; i < 8; i++)
		{
			cost[2] += (long)partial[(2 * 15) + i] * partial[(2 * 15) + i];
			cost[6] += (long)partial[(6 * 15) + i] * partial[(6 * 15) + i];
		}

		cost[2] *= div[8];
		cost[6] *= div[8];
		for (int i = 0; i < 7; i++)
		{
			cost[0] += (((long)partial[i] * partial[i]) + ((long)partial[14 - i] * partial[14 - i])) * div[i + 1];
			cost[4] += (((long)partial[(4 * 15) + i] * partial[(4 * 15) + i]) + ((long)partial[(4 * 15) + 14 - i] * partial[(4 * 15) + 14 - i])) * div[i + 1];
		}

		cost[0] += (long)partial[7] * partial[7] * div[8];
		cost[4] += (long)partial[(4 * 15) + 7] * partial[(4 * 15) + 7] * div[8];
		for (int i = 1; i < 8; i += 2)
		{
			int p = i * 15;
			for (int j = 0; j < 4 + 1; j++)
			{
				cost[i] += (long)partial[p + 3 + j] * partial[p + 3 + j];
			}

			cost[i] *= div[8];
			for (int j = 0; j < 4 - 1; j++)
			{
				cost[i] += (((long)partial[p + j] * partial[p + j]) + ((long)partial[p + 10 - j] * partial[p + 10 - j])) * div[(2 * j) + 2];
			}
		}

		long bestCost = 0;
		int yDir = 0;
		for (int i = 0; i < 8; i++)
		{
			if (cost[i] > bestCost)
			{
				bestCost = cost[i];
				yDir = i;
			}
		}

		var = (int)((bestCost - cost[(yDir + 4) & 7]) >> 10);
		return yDir;
	}

	/// <summary>The CDEF filter process (7.15.3) of one block of a plane.</summary>
	/// <param name="src">The plane of CurrFrame.</param>
	/// <param name="dst">The plane of CdefFrame.</param>
	/// <param name="pad">A scratch buffer of 12x12 values.</param>
	/// <param name="x0">The left column of the block in the plane.</param>
	/// <param name="y0">The top row of the block in the plane.</param>
	/// <param name="w">The width of the block (4 or 8).</param>
	/// <param name="h">The height of the block (4 or 8).</param>
	/// <param name="availW">The number of columns inside the filter region (is_inside_filter_region: MiCols * 4 luma
	/// samples, shifted by the subsampling).</param>
	/// <param name="availH">The number of rows inside the filter region.</param>
	/// <param name="priStr">The primary strength.</param>
	/// <param name="secStr">The secondary strength.</param>
	/// <param name="damping">The damping.</param>
	/// <param name="dir">The direction.</param>
	/// <param name="coeffShift">BitDepth - 8.</param>
	internal static void FilterBlock(Av1Plane src, Av1Plane dst, int[] pad, int x0, int y0, int w, int h, int availW, int availH, int priStr, int secStr, int damping, int dir, int coeffShift)
	{
		// cdef_get_at: the block and 2 samples around it, Unavailable outside the filter region (CdefAvailable = 0).
		ushort[] s = src.Data;
		int stride = src.Stride;
		for (int i = -2; i < h + 2; i++)
		{
			int y = y0 + i;
			int p = (i + 2) * PadStride;
			bool rowInside = y >= 0 && y < availH;
			for (int j = -2; j < w + 2; j++)
			{
				int x = x0 + j;
				pad[p + j + 2] = rowInside && x >= 0 && x < availW ? s[(y * stride) + x] : Unavailable;
			}
		}

		// The offsets in the padded block of the taps: Cdef_Directions[dir][k] for the primary taps, and for dir + 2
		// and dir - 2 for the secondary taps.
		Span<int> priOff = stackalloc int[2];
		Span<int> secOff = stackalloc int[4];
		sbyte[] dirs = Av1Tables.CdefDirections;
		for (int k = 0; k < 2; k++)
		{
			int d = ((dir * 2) + k) * 2;
			priOff[k] = (dirs[d] * PadStride) + dirs[d + 1];
			d = ((((dir + 2) & 7) * 2) + k) * 2;
			secOff[k * 2] = (dirs[d] * PadStride) + dirs[d + 1];
			d = ((((dir - 2) & 7) * 2) + k) * 2;
			secOff[(k * 2) + 1] = (dirs[d] * PadStride) + dirs[d + 1];
		}

		int strIdx = (priStr >> coeffShift) & 1;
		int priTap0 = Av1Tables.CdefPriTaps[strIdx * 2], priTap1 = Av1Tables.CdefPriTaps[(strIdx * 2) + 1];
		int secTap0 = Av1Tables.CdefSecTaps[strIdx * 2], secTap1 = Av1Tables.CdefSecTaps[(strIdx * 2) + 1];
		int priShift = priStr != 0 ? Math.Max(0, damping - FloorLog2(priStr)) : 0;
		int secShift = secStr != 0 ? Math.Max(0, damping - FloorLog2(secStr)) : 0;
		ushort[] o = dst.Data;
		for (int i = 0; i < h; i++)
		{
			int outRow = ((y0 + i) * dst.Stride) + x0;
			for (int j = 0; j < w; j++)
			{
				int center = ((i + 2) * PadStride) + j + 2;
				int x = pad[center];
				int sum = 0, max = x, min = x;
				for (int k = 0; k < 2; k++)
				{
					int priTap = k == 0 ? priTap0 : priTap1;
					int secTap = k == 0 ? secTap0 : secTap1;
					for (int sign = -1; sign <= 1; sign += 2)
					{
						int p = pad[center + (sign * priOff[k])];
						if (p != Unavailable)
						{
							sum += priTap * Constrain(p - x, priStr, priShift);
							max = Math.Max(p, max);
							min = Math.Min(p, min);
						}

						for (int t = 0; t < 2; t++)
						{
							int q = pad[center + (sign * secOff[(k * 2) + t])];
							if (q != Unavailable)
							{
								sum += secTap * Constrain(q - x, secStr, secShift);
								max = Math.Max(q, max);
								min = Math.Min(q, min);
							}
						}
					}
				}

				o[outRow + j] = (ushort)MathCompat.Clamp(x + ((8 + sum - (sum < 0 ? 1 : 0)) >> 4), min, max);
			}
		}
	}

	/// <summary>constrain (7.15.3), with dampingAdj precomputed.</summary>
	/// <param name="diff">The difference.</param>
	/// <param name="threshold">The threshold (strength).</param>
	/// <param name="dampingAdj">Max(0, damping - FloorLog2(threshold)).</param>
	/// <returns>The constrained difference.</returns>
	private static int Constrain(int diff, int threshold, int dampingAdj)
	{
		if (threshold == 0)
		{
			return 0;
		}

		int abs = Math.Abs(diff);
		int v = MathCompat.Clamp(threshold - (abs >> dampingAdj), 0, abs);
		return diff < 0 ? -v : v;
	}

	/// <summary>FloorLog2 (4.7) of a positive value.</summary>
	/// <param name="x">The value.</param>
	/// <returns>The floor of the base 2 logarithm.</returns>
	internal static int FloorLog2(int x)
	{
		int s = 0;
		while (x > 1)
		{
			x >>= 1;
			s++;
		}

		return s;
	}
}
