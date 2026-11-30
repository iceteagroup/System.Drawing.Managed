// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>
/// The upscaling process (AV1 specification, 7.16): when use_superres is 1, the frame decoded at FrameWidth is
/// upscaled horizontally to UpscaledWidth with the 8-tap Upscale_Filter.
/// </summary>
internal static class Av1Superres
{
	/// <summary>Runs the upscaling process (7.16) on a frame.</summary>
	/// <param name="frame">The frame (for the sizes and the bit depth).</param>
	/// <param name="input">The planes to upscale (CurrFrame or CdefFrame), MiCols * 4 luma samples wide.</param>
	/// <returns><paramref name="input"/> itself when use_superres is 0; otherwise new planes of
	/// Round2(UpscaledWidth, subX) x Round2(FrameHeight, subY) samples.</returns>
	public static Av1Plane[] Upscale(Av1Frame frame, Av1Plane[] input)
	{
		Av1FrameHeader hdr = frame.Header;
		if (!hdr.UseSuperres)
		{
			return input;
		}

		var output = new Av1Plane[frame.NumPlanes];
		for (int plane = 0; plane < frame.NumPlanes; plane++)
		{
			int subX = plane > 0 ? frame.SubX : 0;
			int subY = plane > 0 ? frame.SubY : 0;
			int downscaledPlaneW = Round2(hdr.FrameWidth, subX);
			int upscaledPlaneW = Round2(hdr.UpscaledWidth, subX);
			int planeH = Round2(hdr.FrameHeight, subY);
			int maxX = ((frame.MiCols >> subX) * Av1Const.MI_SIZE) - 1;
			output[plane] = UpscalePlane(input[plane], downscaledPlaneW, upscaledPlaneW, planeH, maxX, frame.BitDepth);
		}

		return output;
	}

	/// <summary>Upscales the rows of one plane (7.16).</summary>
	/// <param name="src">The plane.</param>
	/// <param name="downscaledPlaneW">downscaledPlaneW.</param>
	/// <param name="upscaledPlaneW">upscaledPlaneW (greater than downscaledPlaneW).</param>
	/// <param name="planeH">The number of rows to upscale.</param>
	/// <param name="maxX">The last column that may be read (miW * MI_SIZE - 1).</param>
	/// <param name="bitDepth">BitDepth.</param>
	/// <returns>The upscaled plane, upscaledPlaneW x planeH samples.</returns>
	internal static Av1Plane UpscalePlane(Av1Plane src, int downscaledPlaneW, int upscaledPlaneW, int planeH, int maxX, int bitDepth)
	{
		const int ScaleBits = Av1Const.SUPERRES_SCALE_BITS;
		const int ScaleMask = Av1Const.SUPERRES_SCALE_MASK;
		const int ExtraBits = Av1Const.SUPERRES_EXTRA_BITS;
		int stepX = ((downscaledPlaneW << ScaleBits) + (upscaledPlaneW / 2)) / upscaledPlaneW;
		int err = (upscaledPlaneW * stepX) - (downscaledPlaneW << ScaleBits);
		int initialSubpelX = ((-((upscaledPlaneW - downscaledPlaneW) << (ScaleBits - 1)) + (upscaledPlaneW / 2)) / upscaledPlaneW)
			+ (1 << (ExtraBits - 1)) - (err / 2);
		initialSubpelX &= ScaleMask;
		int maxValue = (1 << bitDepth) - 1;
		short[] filter = Av1Tables.UpscaleFilter;
		var dst = new Av1Plane(upscaledPlaneW, planeH);
		ushort[] s = src.Data;
		ushort[] d = dst.Data;

		// The source column and filter phase of each output column are the same for every row.
		int[] srcPx = new int[upscaledPlaneW];
		int[] phase = new int[upscaledPlaneW];
		for (int x = 0; x < upscaledPlaneW; x++)
		{
			int srcX = -(1 << ScaleBits) + initialSubpelX + (x * stepX);
			srcPx[x] = srcX >> ScaleBits;
			phase[x] = ((srcX & ScaleMask) >> ExtraBits) * Av1Const.SUPERRES_FILTER_TAPS;
		}

		for (int y = 0; y < planeH; y++)
		{
			int srcRow = y * src.Stride;
			int dstRow = y * dst.Stride;
			for (int x = 0; x < upscaledPlaneW; x++)
			{
				int sum = 0;
				int f = phase[x];
				int px = srcPx[x] - Av1Const.SUPERRES_FILTER_OFFSET;
				for (int k = 0; k < Av1Const.SUPERRES_FILTER_TAPS; k++)
				{
					int sampleX = MathCompat.Clamp(px + k, 0, maxX);
					sum += s[srcRow + sampleX] * filter[f + k];
				}

				d[dstRow + x] = (ushort)MathCompat.Clamp(Round2(sum, Av1Const.FILTER_BITS), 0, maxValue);
			}
		}

		return dst;
	}

	/// <summary>Round2 (4.7) for a signed value.</summary>
	/// <param name="x">The value.</param>
	/// <param name="n">The number of bits.</param>
	/// <returns>The rounded value.</returns>
	private static int Round2(int x, int n) => n == 0 ? x : (x + (1 << (n - 1))) >> n;
}
