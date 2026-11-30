// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>
/// The intra prediction processes of the AV1 specification: 7.11.2 (intra prediction, with the paeth, recursive
/// (filter intra), directional, DC and smooth predictors and the intra edge filter and upsampling), 7.11.4 (palette
/// prediction) and 7.11.5 (chroma from luma).
/// </summary>
/// <remarks>
/// The edge clamps are the specification's (maxX and maxY from MiCols and MiRows, MaxLumaW and MaxLumaH). The plane
/// buffers are padded (<see cref="Av1Frame.Padding"/>) so that whole transform blocks and the chroma from luma reads
/// fit; as a safety net only (it never applies to valid streams), writes outside a plane buffer are dropped and luma
/// reads are kept inside it.
/// </remarks>
internal static class Av1IntraPrediction
{
	/// <summary>The offset of index 0 in the edge arrays (the specification indexes them from -2).</summary>
	private const int EdgeOffset = 16;

	/// <summary>The length of the edge arrays: indices -16 to 2 * (64 + 64) + 15.</summary>
	private const int EdgeLength = EdgeOffset + 256 + 16;

	/// <summary>AboveRow[ i ] at aboveRowBuffer[ EdgeOffset + i ].</summary>
	[ThreadStatic]
	private static int[]? aboveRowBuffer;

	/// <summary>LeftCol[ i ] at leftColBuffer[ EdgeOffset + i ].</summary>
	[ThreadStatic]
	private static int[]? leftColBuffer;

	/// <summary>The scratch edge array of the intra edge filter process (7.11.2.12).</summary>
	[ThreadStatic]
	private static int[]? edgeBuffer;

	/// <summary>pred[ i ][ j ] at predBuffer[ i * 64 + j ].</summary>
	[ThreadStatic]
	private static int[]? predBuffer;

	/// <summary>L[ i ][ j ] of 7.11.5 at lumaBuffer[ i * 64 + j ].</summary>
	[ThreadStatic]
	private static int[]? lumaBuffer;

	/// <summary>
	/// The intra prediction process (7.11.2.1), predict_intra( plane, x, y, haveLeft, haveAbove, haveAboveRt,
	/// haveBelowLft, mode, log2W, log2H ): writes the prediction into <c>frame.CurrFrame[plane]</c> at (x, y).
	/// </summary>
	/// <param name="frame">The frame (CurrFrame, BitDepth, subsampling, MiRows, MiCols, YModes, UVModes).</param>
	/// <param name="block">The block (MiRow, MiCol, availability, angle deltas, use_filter_intra, filter_intra_mode).</param>
	/// <param name="plane">The plane.</param>
	/// <param name="x">The column of the top left sample of the transform block, in samples of the plane.</param>
	/// <param name="y">The row of the top left sample of the transform block, in samples of the plane.</param>
	/// <param name="haveLeft">Whether the samples to the left are valid.</param>
	/// <param name="haveAbove">Whether the samples above are valid.</param>
	/// <param name="haveAboveRt">Whether the samples above and to the right are valid.</param>
	/// <param name="haveBelowLft">Whether the samples to the left and below are valid.</param>
	/// <param name="mode">The intra prediction mode (DC_PRED to PAETH_PRED; UV_CFL_PRED is predicted as DC_PRED by the caller).</param>
	/// <param name="log2W">The base 2 logarithm of the width.</param>
	/// <param name="log2H">The base 2 logarithm of the height.</param>
	public static void PredictIntra(Av1Frame frame, Av1Block block, int plane, int x, int y, bool haveLeft, bool haveAbove, bool haveAboveRt, bool haveBelowLft, int mode, int log2W, int log2H)
	{
		int[] aboveRow = aboveRowBuffer ??= new int[EdgeLength];
		int[] leftCol = leftColBuffer ??= new int[EdgeLength];
		int[] pred = predBuffer ??= new int[64 * 64];
		Av1Plane cur = frame.CurrFrame[plane];
		ushort[] data = cur.Data;
		int stride = cur.Stride;
		int bitDepth = frame.BitDepth;
		int w = 1 << log2W;
		int h = 1 << log2H;
		int maxX = (frame.MiCols * Av1Const.MI_SIZE) - 1;
		int maxY = (frame.MiRows * Av1Const.MI_SIZE) - 1;
		if (plane > 0)
		{
			maxX = ((frame.MiCols * Av1Const.MI_SIZE) >> frame.SubX) - 1;
			maxY = ((frame.MiRows * Av1Const.MI_SIZE) >> frame.SubY) - 1;
		}

		const int o = EdgeOffset;
		int n = w + h;

		// AboveRow[ i ] for i = 0..w + h - 1.
		if (!haveAbove && haveLeft)
		{
			aboveRow.AsSpan(o, n).Fill(data[(y * stride) + x - 1]);
		}
		else if (!haveAbove && !haveLeft)
		{
			aboveRow.AsSpan(o, n).Fill((1 << (bitDepth - 1)) - 1);
		}
		else
		{
			int aboveLimit = Math.Min(maxX, x + (haveAboveRt ? 2 * w : w) - 1);
			int row = (y - 1) * stride;
			for (int i = 0; i < n; i++)
			{
				aboveRow[o + i] = data[row + Math.Min(aboveLimit, x + i)];
			}
		}

		// LeftCol[ i ] for i = 0..w + h - 1.
		if (!haveLeft && haveAbove)
		{
			leftCol.AsSpan(o, n).Fill(data[((y - 1) * stride) + x]);
		}
		else if (!haveLeft && !haveAbove)
		{
			leftCol.AsSpan(o, n).Fill((1 << (bitDepth - 1)) + 1);
		}
		else
		{
			int leftLimit = Math.Min(maxY, y + (haveBelowLft ? 2 * h : h) - 1);
			for (int i = 0; i < n; i++)
			{
				leftCol[o + i] = data[(Math.Min(leftLimit, y + i) * stride) + x - 1];
			}
		}

		// AboveRow[ -1 ] and LeftCol[ -1 ].
		int corner;
		if (haveAbove && haveLeft)
		{
			corner = data[((y - 1) * stride) + x - 1];
		}
		else if (haveAbove)
		{
			corner = data[((y - 1) * stride) + x];
		}
		else if (haveLeft)
		{
			corner = data[(y * stride) + x - 1];
		}
		else
		{
			corner = 1 << (bitDepth - 1);
		}

		aboveRow[o - 1] = corner;
		leftCol[o - 1] = corner;

		if (plane == 0 && block.UseFilterIntra)
		{
			RecursiveIntraPrediction(aboveRow, leftCol, pred, block.FilterIntraMode, w, h, bitDepth);
		}
		else if (IsDirectionalMode(mode))
		{
			DirectionalIntraPrediction(frame, block, aboveRow, leftCol, pred, plane, x, y, haveLeft, haveAbove, mode, w, h, maxX, maxY);
		}
		else if (mode == Av1Const.SMOOTH_PRED || mode == Av1Const.SMOOTH_V_PRED || mode == Av1Const.SMOOTH_H_PRED)
		{
			SmoothIntraPrediction(aboveRow, leftCol, pred, mode, log2W, log2H, w, h);
		}
		else if (mode == Av1Const.DC_PRED)
		{
			DcIntraPrediction(aboveRow, leftCol, pred, haveLeft, haveAbove, log2W, log2H, w, h, bitDepth);
		}
		else
		{
			BasicIntraPrediction(aboveRow, leftCol, pred, w, h);
		}

		// CurrFrame[ plane ][ y + i ][ x + j ] = pred[ i ][ j ] (within the plane buffer).
		int cw = Math.Min(w, cur.Width - x);
		int ch = Math.Min(h, cur.Height - y);
		for (int i = 0; i < ch; i++)
		{
			int dst = ((y + i) * stride) + x;
			int src = i * 64;
			for (int j = 0; j < cw; j++)
			{
				data[dst + j] = (ushort)pred[src + j];
			}
		}
	}

	/// <summary>
	/// The palette prediction process (7.11.4), predict_palette( plane, startX, startY, x, y, txSz ).
	/// </summary>
	/// <param name="frame">The frame.</param>
	/// <param name="block">The block (palette_colors_y/u/v, ColorMapY, ColorMapUV).</param>
	/// <param name="plane">The plane.</param>
	/// <param name="startX">The column of the top left sample of the transform block, in samples of the plane.</param>
	/// <param name="startY">The row of the top left sample of the transform block, in samples of the plane.</param>
	/// <param name="x">The column of the transform block in the block, in units of 4 samples.</param>
	/// <param name="y">The row of the transform block in the block, in units of 4 samples.</param>
	/// <param name="txSz">The transform size.</param>
	public static void PredictPalette(Av1Frame frame, Av1Block block, int plane, int startX, int startY, int x, int y, int txSz)
	{
		int w = Av1Tables.TxWidth[txSz];
		int h = Av1Tables.TxHeight[txSz];
		ushort[] palette = plane == 0 ? block.PaletteColorsY : plane == 1 ? block.PaletteColorsU : block.PaletteColorsV;
		byte[] map = plane == 0 ? block.ColorMapY : block.ColorMapUV;
		Av1Plane cur = frame.CurrFrame[plane];
		ushort[] data = cur.Data;
		int cw = Math.Min(w, cur.Width - startX);
		int ch = Math.Min(h, cur.Height - startY);
		for (int i = 0; i < ch; i++)
		{
			int dst = ((startY + i) * cur.Stride) + startX;
			int src = (((y * 4) + i) * Av1Block.ColorMapStride) + (x * 4);
			for (int j = 0; j < cw; j++)
			{
				data[dst + j] = palette[map[src + j]];
			}
		}
	}

	/// <summary>
	/// The predict chroma from luma process (7.11.5), predict_chroma_from_luma( plane, startX, startY, txSz ): adds the
	/// scaled luma AC to the DC prediction already in <c>frame.CurrFrame[plane]</c>. Uses block.MaxLumaW and
	/// block.MaxLumaH.
	/// </summary>
	/// <param name="frame">The frame.</param>
	/// <param name="block">The block (CflAlphaU, CflAlphaV, MaxLumaW, MaxLumaH).</param>
	/// <param name="plane">The chroma plane (1 or 2).</param>
	/// <param name="startX">The column of the top left sample of the transform block, in samples of the plane.</param>
	/// <param name="startY">The row of the top left sample of the transform block, in samples of the plane.</param>
	/// <param name="txSz">The transform size.</param>
	public static void PredictChromaFromLuma(Av1Frame frame, Av1Block block, int plane, int startX, int startY, int txSz)
	{
		int[] l = lumaBuffer ??= new int[64 * 64];
		int w = Av1Tables.TxWidth[txSz];
		int h = Av1Tables.TxHeight[txSz];
		int subX = frame.SubX;
		int subY = frame.SubY;
		int alpha = plane == 1 ? block.CflAlphaU : block.CflAlphaV;
		int bitDepth = frame.BitDepth;
		Av1Plane luma = frame.CurrFrame[0];
		ushort[] lumaData = luma.Data;
		int lumaStride = luma.Stride;

		// Safety net beyond the specification's clamps: keeps reads inside the (padded) buffer; never applies to valid streams.
		int lumaMaxX = luma.Width - 1 - subX;
		int lumaMaxY = luma.Height - 1 - subY;

		int lumaAvg = 0;
		for (int i = 0; i < h; i++)
		{
			int lumaY = (startY + i) << subY;
			lumaY = Math.Min(lumaY, block.MaxLumaH - (1 << subY));
			lumaY = Math.Min(lumaY, lumaMaxY);
			for (int j = 0; j < w; j++)
			{
				int lumaX = (startX + j) << subX;
				lumaX = Math.Min(lumaX, block.MaxLumaW - (1 << subX));
				lumaX = Math.Min(lumaX, lumaMaxX);
				int t = 0;
				for (int dy = 0; dy <= subY; dy++)
				{
					int row = (lumaY + dy) * lumaStride;
					for (int dx = 0; dx <= subX; dx++)
					{
						t += lumaData[row + lumaX + dx];
					}
				}

				int v = t << (3 - subX - subY);
				l[(i * 64) + j] = v;
				lumaAvg += v;
			}
		}

		lumaAvg = Round2(lumaAvg, Av1Tables.TxWidthLog2[txSz] + Av1Tables.TxHeightLog2[txSz]);

		Av1Plane cur = frame.CurrFrame[plane];
		ushort[] data = cur.Data;
		int cw = Math.Min(w, cur.Width - startX);
		int ch = Math.Min(h, cur.Height - startY);
		for (int i = 0; i < ch; i++)
		{
			int dst = ((startY + i) * cur.Stride) + startX;
			for (int j = 0; j < cw; j++)
			{
				int dc = data[dst + j];
				int scaledLuma = Round2Signed(alpha * (l[(i * 64) + j] - lumaAvg), 6);
				data[dst + j] = (ushort)Clip1(dc + scaledLuma, bitDepth);
			}
		}
	}

	/// <summary>Returns whether a mode is directional (is_directional_mode, 5.11.44: V_PRED to D67_PRED).</summary>
	/// <param name="mode">The mode.</param>
	/// <returns><see langword="true"/> for a directional mode.</returns>
	private static bool IsDirectionalMode(int mode) => mode >= Av1Const.V_PRED && mode <= Av1Const.D67_PRED;

	/// <summary>The basic intra prediction process (7.11.2.2): paeth.</summary>
	/// <param name="aboveRow">AboveRow (offset by EdgeOffset).</param>
	/// <param name="leftCol">LeftCol (offset by EdgeOffset).</param>
	/// <param name="pred">The output.</param>
	/// <param name="w">The width.</param>
	/// <param name="h">The height.</param>
	private static void BasicIntraPrediction(int[] aboveRow, int[] leftCol, int[] pred, int w, int h)
	{
		const int o = EdgeOffset;
		int topLeft = aboveRow[o - 1];
		for (int i = 0; i < h; i++)
		{
			int left = leftCol[o + i];
			for (int j = 0; j < w; j++)
			{
				int top = aboveRow[o + j];
				int b = top + left - topLeft;
				int pLeft = Math.Abs(b - left);
				int pTop = Math.Abs(b - top);
				int pTopLeft = Math.Abs(b - topLeft);
				pred[(i * 64) + j] = pLeft <= pTop && pLeft <= pTopLeft ? left : pTop <= pTopLeft ? top : topLeft;
			}
		}
	}

	/// <summary>The recursive intra prediction process (7.11.2.3): filter intra.</summary>
	/// <param name="aboveRow">AboveRow (offset by EdgeOffset).</param>
	/// <param name="leftCol">LeftCol (offset by EdgeOffset).</param>
	/// <param name="pred">The output.</param>
	/// <param name="filterIntraMode">filter_intra_mode.</param>
	/// <param name="w">The width.</param>
	/// <param name="h">The height.</param>
	/// <param name="bitDepth">BitDepth.</param>
	private static void RecursiveIntraPrediction(int[] aboveRow, int[] leftCol, int[] pred, int filterIntraMode, int w, int h, int bitDepth)
	{
		const int o = EdgeOffset;
		sbyte[] taps = Av1Tables.IntraFilterTaps;
		Span<int> p = stackalloc int[7];
		int w4 = w >> 2;
		int h2 = h >> 1;
		for (int i2 = 0; i2 < h2; i2++)
		{
			for (int j4 = 0; j4 < w4; j4++)
			{
				for (int i = 0; i < 7; i++)
				{
					if (i < 5)
					{
						if (i2 == 0)
						{
							p[i] = aboveRow[o + (j4 << 2) + i - 1];
						}
						else if (j4 == 0 && i == 0)
						{
							p[i] = leftCol[o + (i2 << 1) - 1];
						}
						else
						{
							p[i] = pred[((((i2 << 1) - 1) * 64) + (j4 << 2)) + i - 1];
						}
					}
					else if (j4 == 0)
					{
						p[i] = leftCol[o + (i2 << 1) + i - 5];
					}
					else
					{
						p[i] = pred[((((i2 << 1) + i - 5) * 64) + (j4 << 2)) - 1];
					}
				}

				for (int i1 = 0; i1 < 2; i1++)
				{
					for (int j1 = 0; j1 < 4; j1++)
					{
						int t = ((filterIntraMode * 8) + (i1 << 2) + j1) * 7;
						int pr = 0;
						for (int i = 0; i < 7; i++)
						{
							pr += taps[t + i] * p[i];
						}

						pred[((((i2 << 1) + i1) * 64) + (j4 << 2)) + j1] = Clip1(Round2Signed(pr, Av1Const.INTRA_FILTER_SCALE_BITS), bitDepth);
					}
				}
			}
		}
	}

	/// <summary>The directional intra prediction process (7.11.2.4).</summary>
	/// <param name="frame">The frame.</param>
	/// <param name="block">The block.</param>
	/// <param name="aboveRow">AboveRow (offset by EdgeOffset), filtered and upsampled in place.</param>
	/// <param name="leftCol">LeftCol (offset by EdgeOffset), filtered and upsampled in place.</param>
	/// <param name="pred">The output.</param>
	/// <param name="plane">The plane.</param>
	/// <param name="x">The column of the transform block.</param>
	/// <param name="y">The row of the transform block.</param>
	/// <param name="haveLeft">Whether the samples to the left are valid.</param>
	/// <param name="haveAbove">Whether the samples above are valid.</param>
	/// <param name="mode">The mode.</param>
	/// <param name="w">The width.</param>
	/// <param name="h">The height.</param>
	/// <param name="maxX">The largest valid column of the plane.</param>
	/// <param name="maxY">The largest valid row of the plane.</param>
	private static void DirectionalIntraPrediction(Av1Frame frame, Av1Block block, int[] aboveRow, int[] leftCol, int[] pred, int plane, int x, int y, bool haveLeft, bool haveAbove, int mode, int w, int h, int maxX, int maxY)
	{
		const int o = EdgeOffset;
		int bitDepth = frame.BitDepth;

		// 1., 2.
		int angleDelta = plane == 0 ? block.AngleDeltaY : block.AngleDeltaUV;
		int pAngle = Av1Tables.ModeToAngle[mode] + (angleDelta * Av1Const.ANGLE_STEP);

		// 3.
		int upsampleAbove = 0;
		int upsampleLeft = 0;

		// 4.
		if (frame.Sequence.EnableIntraEdgeFilter)
		{
			int filterType = 0;
			if (pAngle != 90 && pAngle != 180)
			{
				if (pAngle > 90 && pAngle < 180 && (w + h) >= 24)
				{
					// 7.11.2.7 filter corner.
					int s = (leftCol[o] * 5) + (aboveRow[o - 1] * 6) + (aboveRow[o] * 5);
					int c = Round2(s, 4);
					leftCol[o - 1] = c;
					aboveRow[o - 1] = c;
				}

				filterType = GetFilterType(frame, block, plane) ? 1 : 0;
				if (haveAbove)
				{
					int strength = IntraEdgeFilterStrength(w, h, filterType, pAngle - 90);
					int numPx = Math.Min(w, maxX - x + 1) + (pAngle < 90 ? h : 0) + 1;
					IntraEdgeFilter(aboveRow, numPx, strength);
				}

				if (haveLeft)
				{
					int strength = IntraEdgeFilterStrength(w, h, filterType, pAngle - 180);
					int numPx = Math.Min(h, maxY - y + 1) + (pAngle > 180 ? w : 0) + 1;
					IntraEdgeFilter(leftCol, numPx, strength);
				}
			}

			// The specification evaluates the upsample selection with the filterType of the step above; for pAngle 90 and
			// 180 the selection returns 0 whatever filterType is (d >= 40 or d <= 0).
			upsampleAbove = IntraEdgeUpsampleSelection(w, h, filterType, pAngle - 90) ? 1 : 0;
			if (upsampleAbove != 0)
			{
				IntraEdgeUpsample(aboveRow, w + (pAngle < 90 ? h : 0), bitDepth);
			}

			upsampleLeft = IntraEdgeUpsampleSelection(w, h, filterType, pAngle - 180) ? 1 : 0;
			if (upsampleLeft != 0)
			{
				IntraEdgeUpsample(leftCol, h + (pAngle > 180 ? w : 0), bitDepth);
			}
		}

		// 5., 6.
		int dx = 0;
		int dy = 0;
		if (pAngle < 90)
		{
			dx = Av1Tables.DrIntraDerivative[pAngle];
		}
		else if (pAngle > 90 && pAngle < 180)
		{
			dx = Av1Tables.DrIntraDerivative[180 - pAngle];
		}

		if (pAngle > 90 && pAngle < 180)
		{
			dy = Av1Tables.DrIntraDerivative[pAngle - 90];
		}
		else if (pAngle > 180)
		{
			dy = Av1Tables.DrIntraDerivative[270 - pAngle];
		}

		if (pAngle < 90)
		{
			// 7.
			int maxBaseX = (w + h - 1) << upsampleAbove;
			for (int i = 0; i < h; i++)
			{
				int idx = (i + 1) * dx;
				int shift = ((idx << upsampleAbove) >> 1) & 0x1F;
				for (int j = 0; j < w; j++)
				{
					int b = (idx >> (6 - upsampleAbove)) + (j << upsampleAbove);
					pred[(i * 64) + j] = b < maxBaseX
						? Round2((aboveRow[o + b] * (32 - shift)) + (aboveRow[o + b + 1] * shift), 5)
						: aboveRow[o + maxBaseX];
				}
			}
		}
		else if (pAngle > 90 && pAngle < 180)
		{
			// 8.
			for (int i = 0; i < h; i++)
			{
				for (int j = 0; j < w; j++)
				{
					int idx = (j << 6) - ((i + 1) * dx);
					int b = idx >> (6 - upsampleAbove);
					if (b >= -(1 << upsampleAbove))
					{
						int shift = ((idx << upsampleAbove) >> 1) & 0x1F;
						pred[(i * 64) + j] = Round2((aboveRow[o + b] * (32 - shift)) + (aboveRow[o + b + 1] * shift), 5);
					}
					else
					{
						idx = (i << 6) - ((j + 1) * dy);
						b = idx >> (6 - upsampleLeft);
						int shift = ((idx << upsampleLeft) >> 1) & 0x1F;
						pred[(i * 64) + j] = Round2((leftCol[o + b] * (32 - shift)) + (leftCol[o + b + 1] * shift), 5);
					}
				}
			}
		}
		else if (pAngle > 180)
		{
			// 9.
			for (int j = 0; j < w; j++)
			{
				int idx = (j + 1) * dy;
				int shift = ((idx << upsampleLeft) >> 1) & 0x1F;
				for (int i = 0; i < h; i++)
				{
					int b = (idx >> (6 - upsampleLeft)) + (i << upsampleLeft);
					pred[(i * 64) + j] = Round2((leftCol[o + b] * (32 - shift)) + (leftCol[o + b + 1] * shift), 5);
				}
			}
		}
		else if (pAngle == 90)
		{
			// 10.
			for (int i = 0; i < h; i++)
			{
				Array.Copy(aboveRow, o, pred, i * 64, w);
			}
		}
		else
		{
			// 11.
			for (int i = 0; i < h; i++)
			{
				pred.AsSpan(i * 64, w).Fill(leftCol[o + i]);
			}
		}
	}

	/// <summary>The DC intra prediction process (7.11.2.5).</summary>
	/// <param name="aboveRow">AboveRow (offset by EdgeOffset).</param>
	/// <param name="leftCol">LeftCol (offset by EdgeOffset).</param>
	/// <param name="pred">The output.</param>
	/// <param name="haveLeft">Whether the samples to the left are valid.</param>
	/// <param name="haveAbove">Whether the samples above are valid.</param>
	/// <param name="log2W">The base 2 logarithm of the width.</param>
	/// <param name="log2H">The base 2 logarithm of the height.</param>
	/// <param name="w">The width.</param>
	/// <param name="h">The height.</param>
	/// <param name="bitDepth">BitDepth.</param>
	private static void DcIntraPrediction(int[] aboveRow, int[] leftCol, int[] pred, bool haveLeft, bool haveAbove, int log2W, int log2H, int w, int h, int bitDepth)
	{
		const int o = EdgeOffset;
		int avg;
		if (haveLeft && haveAbove)
		{
			int sum = 0;
			for (int k = 0; k < h; k++)
			{
				sum += leftCol[o + k];
			}

			for (int k = 0; k < w; k++)
			{
				sum += aboveRow[o + k];
			}

			sum += (w + h) >> 1;
			avg = sum / (w + h);
		}
		else if (haveLeft)
		{
			int sum = 0;
			for (int k = 0; k < h; k++)
			{
				sum += leftCol[o + k];
			}

			avg = Clip1((sum + (h >> 1)) >> log2H, bitDepth);
		}
		else if (haveAbove)
		{
			int sum = 0;
			for (int k = 0; k < w; k++)
			{
				sum += aboveRow[o + k];
			}

			avg = Clip1((sum + (w >> 1)) >> log2W, bitDepth);
		}
		else
		{
			avg = 1 << (bitDepth - 1);
		}

		for (int i = 0; i < h; i++)
		{
			pred.AsSpan(i * 64, w).Fill(avg);
		}
	}

	/// <summary>The smooth intra prediction process (7.11.2.6): SMOOTH_PRED, SMOOTH_V_PRED and SMOOTH_H_PRED.</summary>
	/// <param name="aboveRow">AboveRow (offset by EdgeOffset).</param>
	/// <param name="leftCol">LeftCol (offset by EdgeOffset).</param>
	/// <param name="pred">The output.</param>
	/// <param name="mode">The mode.</param>
	/// <param name="log2W">The base 2 logarithm of the width.</param>
	/// <param name="log2H">The base 2 logarithm of the height.</param>
	/// <param name="w">The width.</param>
	/// <param name="h">The height.</param>
	private static void SmoothIntraPrediction(int[] aboveRow, int[] leftCol, int[] pred, int mode, int log2W, int log2H, int w, int h)
	{
		const int o = EdgeOffset;
		byte[] smWeightsX = SmWeights(log2W);
		byte[] smWeightsY = SmWeights(log2H);
		int bottomLeft = leftCol[o + h - 1];
		int topRight = aboveRow[o + w - 1];
		for (int i = 0; i < h; i++)
		{
			for (int j = 0; j < w; j++)
			{
				int v;
				if (mode == Av1Const.SMOOTH_PRED)
				{
					int smoothPred = (smWeightsY[i] * aboveRow[o + j]) + ((256 - smWeightsY[i]) * bottomLeft) +
						(smWeightsX[j] * leftCol[o + i]) + ((256 - smWeightsX[j]) * topRight);
					v = Round2(smoothPred, 9);
				}
				else if (mode == Av1Const.SMOOTH_V_PRED)
				{
					int smoothPred = (smWeightsY[i] * aboveRow[o + j]) + ((256 - smWeightsY[i]) * bottomLeft);
					v = Round2(smoothPred, 8);
				}
				else
				{
					int smoothPred = (smWeightsX[j] * leftCol[o + i]) + ((256 - smWeightsX[j]) * topRight);
					v = Round2(smoothPred, 8);
				}

				pred[(i * 64) + j] = v;
			}
		}
	}

	/// <summary>Returns the smooth weights of a size (the tables of 7.11.2.6).</summary>
	/// <param name="log2Size">The base 2 logarithm of the size (2 to 6).</param>
	/// <returns>Sm_Weights_Tx_NxN.</returns>
	private static byte[] SmWeights(int log2Size) => log2Size switch
	{
		2 => Av1Tables.SmWeightsTx4x4,
		3 => Av1Tables.SmWeightsTx8x8,
		4 => Av1Tables.SmWeightsTx16x16,
		5 => Av1Tables.SmWeightsTx32x32,
		_ => Av1Tables.SmWeightsTx64x64,
	};

	/// <summary>The intra filter type process (7.11.2.8), get_filter_type( plane ).</summary>
	/// <param name="frame">The frame.</param>
	/// <param name="block">The block.</param>
	/// <param name="plane">The plane.</param>
	/// <returns><see langword="true"/> when the block above or to the left uses a smooth mode.</returns>
	private static bool GetFilterType(Av1Frame frame, Av1Block block, int plane)
	{
		bool aboveSmooth = false;
		bool leftSmooth = false;
		if (plane == 0 ? block.AvailU : block.AvailUChroma)
		{
			int r = block.MiRow - 1;
			int c = block.MiCol;
			if (plane > 0)
			{
				if (frame.SubX != 0 && (block.MiCol & 1) == 0)
				{
					c++;
				}

				if (frame.SubY != 0 && (block.MiRow & 1) != 0)
				{
					r--;
				}
			}

			aboveSmooth = IsSmooth(frame, r, c, plane);
		}

		if (plane == 0 ? block.AvailL : block.AvailLChroma)
		{
			int r = block.MiRow;
			int c = block.MiCol - 1;
			if (plane > 0)
			{
				if (frame.SubX != 0 && (block.MiCol & 1) != 0)
				{
					c--;
				}

				if (frame.SubY != 0 && (block.MiRow & 1) == 0)
				{
					r++;
				}
			}

			leftSmooth = IsSmooth(frame, r, c, plane);
		}

		return aboveSmooth || leftSmooth;
	}

	/// <summary>
	/// is_smooth( row, col, plane ) of 7.11.2.8. Every block of an intra frame is intra (RefFrames[ row ][ col ][ 0 ] is
	/// INTRA_FRAME), so the chroma mode is always read.
	/// </summary>
	/// <param name="frame">The frame.</param>
	/// <param name="row">The mi row.</param>
	/// <param name="col">The mi column.</param>
	/// <param name="plane">The plane.</param>
	/// <returns><see langword="true"/> for SMOOTH_PRED, SMOOTH_V_PRED and SMOOTH_H_PRED.</returns>
	private static bool IsSmooth(Av1Frame frame, int row, int col, int plane)
	{
		int mode = plane == 0 ? frame.YModes[frame.Mi(row, col)] : frame.UVModes[frame.Mi(row, col)];
		return mode == Av1Const.SMOOTH_PRED || mode == Av1Const.SMOOTH_V_PRED || mode == Av1Const.SMOOTH_H_PRED;
	}

	/// <summary>The intra edge filter strength selection process (7.11.2.9).</summary>
	/// <param name="w">The width.</param>
	/// <param name="h">The height.</param>
	/// <param name="filterType">The filter type (0 or 1).</param>
	/// <param name="delta">The angle difference in degrees.</param>
	/// <returns>The strength, 0 to 3.</returns>
	private static int IntraEdgeFilterStrength(int w, int h, int filterType, int delta)
	{
		int d = Math.Abs(delta);
		int blkWh = w + h;
		int strength = 0;
		if (filterType == 0)
		{
			if (blkWh <= 8)
			{
				if (d >= 56)
				{
					strength = 1;
				}
			}
			else if (blkWh <= 12)
			{
				if (d >= 40)
				{
					strength = 1;
				}
			}
			else if (blkWh <= 16)
			{
				if (d >= 40)
				{
					strength = 1;
				}
			}
			else if (blkWh <= 24)
			{
				if (d >= 8)
				{
					strength = 1;
				}

				if (d >= 16)
				{
					strength = 2;
				}

				if (d >= 32)
				{
					strength = 3;
				}
			}
			else if (blkWh <= 32)
			{
				strength = 1;
				if (d >= 4)
				{
					strength = 2;
				}

				if (d >= 32)
				{
					strength = 3;
				}
			}
			else
			{
				strength = 3;
			}
		}
		else
		{
			if (blkWh <= 8)
			{
				if (d >= 40)
				{
					strength = 1;
				}

				if (d >= 64)
				{
					strength = 2;
				}
			}
			else if (blkWh <= 16)
			{
				if (d >= 20)
				{
					strength = 1;
				}

				if (d >= 48)
				{
					strength = 2;
				}
			}
			else if (blkWh <= 24)
			{
				if (d >= 4)
				{
					strength = 3;
				}
			}
			else
			{
				strength = 3;
			}
		}

		return strength;
	}

	/// <summary>The intra edge upsample selection process (7.11.2.10).</summary>
	/// <param name="w">The width.</param>
	/// <param name="h">The height.</param>
	/// <param name="filterType">The filter type (0 or 1).</param>
	/// <param name="delta">The angle difference in degrees.</param>
	/// <returns>useUpsample.</returns>
	private static bool IntraEdgeUpsampleSelection(int w, int h, int filterType, int delta)
	{
		int d = Math.Abs(delta);
		int blkWh = w + h;
		if (d <= 0 || d >= 40)
		{
			return false;
		}

		return filterType == 0 ? blkWh <= 16 : blkWh <= 8;
	}

	/// <summary>The intra edge filter process (7.11.2.12) on AboveRow or LeftCol.</summary>
	/// <param name="buf">AboveRow or LeftCol (offset by EdgeOffset).</param>
	/// <param name="sz">The number of samples (index -1 to sz - 2).</param>
	/// <param name="strength">The strength (0 to 3).</param>
	private static void IntraEdgeFilter(int[] buf, int sz, int strength)
	{
		if (strength == 0)
		{
			return;
		}

		const int o = EdgeOffset;
		int[] edge = edgeBuffer ??= new int[EdgeLength];
		for (int i = 0; i < sz; i++)
		{
			edge[i] = buf[o + i - 1];
		}

		byte[] kernel = Av1Tables.IntraEdgeKernel;
		int k0 = (strength - 1) * Av1Const.INTRA_EDGE_TAPS;
		for (int i = 1; i < sz; i++)
		{
			int s = 0;
			for (int j = 0; j < Av1Const.INTRA_EDGE_TAPS; j++)
			{
				int k = MathCompat.Clamp(i - 2 + j, 0, sz - 1);
				s += kernel[k0 + j] * edge[k];
			}

			buf[o + i - 1] = (s + 8) >> 4;
		}
	}

	/// <summary>The intra edge upsample process (7.11.2.11) on AboveRow or LeftCol.</summary>
	/// <param name="buf">AboveRow or LeftCol (offset by EdgeOffset).</param>
	/// <param name="numPx">The number of samples to upsample.</param>
	/// <param name="bitDepth">BitDepth.</param>
	private static void IntraEdgeUpsample(int[] buf, int numPx, int bitDepth)
	{
		const int o = EdgeOffset;
		Span<int> dup = stackalloc int[numPx + 3];
		dup[0] = buf[o - 1];
		for (int i = -1; i < numPx; i++)
		{
			dup[i + 2] = buf[o + i];
		}

		dup[numPx + 2] = buf[o + numPx - 1];

		buf[o - 2] = dup[0];
		for (int i = 0; i < numPx; i++)
		{
			int s = -dup[i] + (9 * dup[i + 1]) + (9 * dup[i + 2]) - dup[i + 3];
			s = Clip1(Round2(s, 4), bitDepth);
			buf[o + (2 * i) - 1] = s;
			buf[o + (2 * i)] = dup[i + 2];
		}
	}

	/// <summary>Round2( x, n ) (4.7) for n &gt; 0.</summary>
	/// <param name="x">The value.</param>
	/// <param name="n">The shift.</param>
	/// <returns>The rounded value.</returns>
	private static int Round2(int x, int n) => (x + (1 << (n - 1))) >> n;

	/// <summary>Round2Signed( x, n ) (4.7).</summary>
	/// <param name="x">The value.</param>
	/// <param name="n">The shift.</param>
	/// <returns>The rounded value.</returns>
	private static int Round2Signed(int x, int n) => x >= 0 ? Round2(x, n) : -Round2(-x, n);

	/// <summary>Clip1( x ) (4.7): clamps to 0..(1 &lt;&lt; BitDepth) - 1.</summary>
	/// <param name="x">The value.</param>
	/// <param name="bitDepth">BitDepth.</param>
	/// <returns>The clamped value.</returns>
	private static int Clip1(int x, int bitDepth) => MathCompat.Clamp(x, 0, (1 << bitDepth) - 1);
}
