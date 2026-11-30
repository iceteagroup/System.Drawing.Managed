// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>
/// The film grain synthesis process (AV1 specification, 7.18.3): generates the luma and chroma grain templates with an
/// auto-regressive filter, builds the piecewise linear scaling lookup tables and adds the scaled noise to the output
/// frame in 32x32 luma blocks at pseudo-random offsets, blending the block edges when overlap_flag is set.
/// </summary>
/// <remarks>
/// The spec describes the noise as full size noiseStripe and noiseImage arrays; this implementation keeps only the current
/// and the previous noise stripe of each plane (the vertical overlap reads the last rows of the previous stripe) and
/// blends each noise image row into the output as it is formed. The result is the same.
/// </remarks>
internal static class Av1FilmGrainSynthesis
{
	/// <summary>The width of the luma grain template.</summary>
	private const int LumaW = 82;

	/// <summary>The height of the luma grain template.</summary>
	private const int LumaH = 73;

	/// <summary>
	/// Applies the film grain (7.18.3) of <c>frame.Header.FilmGrain</c>, when film_grain_params_present and apply_grain
	/// are set, to the output of the post filters.
	/// </summary>
	/// <param name="frame">The frame (bit depth, subsampling, sequence and frame headers).</param>
	/// <param name="planes">
	/// The planes after all the post filters (LrFrame), each exactly the visible size:
	/// ((UpscaledWidth + subX) &gt;&gt; subX) x ((FrameHeight + subY) &gt;&gt; subY).
	/// </param>
	/// <returns>New planes OutY, OutU, OutV with the grain added (the inputs are not modified), or <paramref name="planes"/> when no grain applies.</returns>
	public static Av1Plane[] Apply(Av1Frame frame, Av1Plane[] planes)
	{
		Av1FilmGrain fg = frame.Header.FilmGrain;
		if (!frame.Sequence.FilmGrainParamsPresent || !fg.ApplyGrain)
		{
			return planes;
		}

		// 7.18.2: w = UpscaledWidth, h = FrameHeight, subX = subsampling_x, subY = subsampling_y.
		int w = frame.Header.UpscaledWidth, h = frame.Header.FrameHeight;
		int subX = frame.SubX, subY = frame.SubY;
		int numPlanes = frame.NumPlanes;
		int bitDepth = frame.BitDepth;

		// The planes that receive noise (7.18.3.5): luma when num_y_points > 0, chroma when it has points or
		// chroma_scaling_from_luma.
		var noisy = new bool[3];
		noisy[0] = fg.NumYPoints > 0;
		if (numPlanes > 1)
		{
			noisy[1] = fg.NumCbPoints > 0 || fg.ChromaScalingFromLuma;
			noisy[2] = fg.NumCrPoints > 0 || fg.ChromaScalingFromLuma;
		}

		if (!noisy[0] && !noisy[1] && !noisy[2])
		{
			return planes;
		}

		CheckPlanes(planes, numPlanes, w, h, subX, subY);

		// 7.18.3.1, steps 2 to 4.
		int grainCenter = 128 << (bitDepth - 8);
		int grainMin = -grainCenter;
		int grainMax = (256 << (bitDepth - 8)) - 1 - grainCenter;

		// 7.18.3.3.
		int chromaW = subX != 0 ? 44 : 82;
		int chromaH = subY != 0 ? 38 : 73;
		int[] lumaGrain = GenerateLumaGrain(fg, bitDepth, grainMin, grainMax);
		int[]? cbGrain = null, crGrain = null;
		if (!frame.Sequence.MonoChrome && numPlanes > 1)
		{
			cbGrain = new int[chromaW * chromaH];
			crGrain = new int[chromaW * chromaH];
			GenerateChromaGrain(fg, bitDepth, subX, subY, chromaW, chromaH, lumaGrain, cbGrain, crGrain, grainMin, grainMax);
		}

		// 7.18.3.4.
		var scalingLut = new int[numPlanes][];
		for (int plane = 0; plane < numPlanes; plane++)
		{
			scalingLut[plane] = InitScalingLut(fg, plane);
		}

		// 7.18.3.5.
		return AddNoise(frame, fg, planes, w, h, subX, subY, noisy, lumaGrain, cbGrain, crGrain, chromaW, scalingLut, grainMin, grainMax);
	}

	/// <summary>Checks that the planes cover the visible frame.</summary>
	private static void CheckPlanes(Av1Plane[] planes, int numPlanes, int w, int h, int subX, int subY)
	{
		if (planes.Length < numPlanes)
		{
			throw new ArgumentException("The AV1 film grain needs every plane of the frame.", nameof(planes));
		}

		for (int plane = 0; plane < numPlanes; plane++)
		{
			int sx = plane > 0 ? subX : 0, sy = plane > 0 ? subY : 0;
			if (planes[plane].Width < ((w + sx) >> sx) || planes[plane].Height < ((h + sy) >> sy))
			{
				throw new ArgumentException("An AV1 plane is smaller than the frame.", nameof(planes));
			}
		}
	}

	/// <summary>The random number process (7.18.3.2): advances the 16-bit LFSR and returns its top <paramref name="bits"/> bits.</summary>
	/// <param name="randomRegister">RandomRegister.</param>
	/// <param name="bits">The number of random bits.</param>
	/// <returns>The pseudo-random number.</returns>
	private static int GetRandomNumber(ref int randomRegister, int bits)
	{
		int r = randomRegister;
		int bit = ((r >> 0) ^ (r >> 1) ^ (r >> 3) ^ (r >> 12)) & 1;
		r = (r >> 1) | (bit << 15);
		randomRegister = r;
		return (r >> (16 - bits)) & ((1 << bits) - 1);
	}

	/// <summary>Round2 of the specification (4.7): rounds x / 2^n, with an arithmetic shift for negative x.</summary>
	private static int Round2(int x, int n) => n == 0 ? x : (x + (1 << (n - 1))) >> n;

	/// <summary>The luma part of the generate grain process (7.18.3.3): white noise, then the auto-regressive filter.</summary>
	/// <returns>LumaGrain[y][x] at y * 82 + x.</returns>
	private static int[] GenerateLumaGrain(Av1FilmGrain fg, int bitDepth, int grainMin, int grainMax)
	{
		var grain = new int[LumaW * LumaH];
		int randomRegister = fg.GrainSeed;
		int shift = 12 - bitDepth + fg.GrainScaleShift;
		if (fg.NumYPoints > 0)
		{
			for (int i = 0; i < grain.Length; i++)
			{
				grain[i] = Round2(Av1Tables.GaussianSequence[GetRandomNumber(ref randomRegister, 11)], shift);
			}
		}
		else
		{
			// g = 0 everywhere, and the auto-regressive filter keeps the zeros.
			return grain;
		}

		int lag = fg.ArCoeffLag;
		int arShift = fg.ArCoeffShiftMinus6 + 6;
		int[] coeffs = fg.ArCoeffsYPlus128;
		for (int y = 3; y < LumaH; y++)
		{
			for (int x = 3; x < LumaW - 3; x++)
			{
				int s = 0, pos = 0;
				for (int deltaRow = -lag; deltaRow <= 0; deltaRow++)
				{
					for (int deltaCol = -lag; deltaCol <= lag; deltaCol++)
					{
						if (deltaRow == 0 && deltaCol == 0)
						{
							break;
						}

						s += grain[((y + deltaRow) * LumaW) + x + deltaCol] * (coeffs[pos] - 128);
						pos++;
					}
				}

				int at = (y * LumaW) + x;
				grain[at] = MathCompat.Clamp(grain[at] + Round2(s, arShift), grainMin, grainMax);
			}
		}

		return grain;
	}

	/// <summary>
	/// The chroma part of the generate grain process (7.18.3.3): white noise from the seeds grain_seed ^ 0xb524 (Cb) and
	/// grain_seed ^ 0x49d8 (Cr), then the auto-regressive filter whose last coefficient correlates with the luma grain.
	/// </summary>
	private static void GenerateChromaGrain(Av1FilmGrain fg, int bitDepth, int subX, int subY, int chromaW, int chromaH, int[] lumaGrain, int[] cbGrain, int[] crGrain, int grainMin, int grainMax)
	{
		int shift = 12 - bitDepth + fg.GrainScaleShift;
		int randomRegister = fg.GrainSeed ^ 0xb524;
		if (fg.NumCbPoints > 0 || fg.ChromaScalingFromLuma)
		{
			for (int i = 0; i < chromaW * chromaH; i++)
			{
				cbGrain[i] = Round2(Av1Tables.GaussianSequence[GetRandomNumber(ref randomRegister, 11)], shift);
			}
		}

		randomRegister = fg.GrainSeed ^ 0x49d8;
		if (fg.NumCrPoints > 0 || fg.ChromaScalingFromLuma)
		{
			for (int i = 0; i < chromaW * chromaH; i++)
			{
				crGrain[i] = Round2(Av1Tables.GaussianSequence[GetRandomNumber(ref randomRegister, 11)], shift);
			}
		}

		int lag = fg.ArCoeffLag;
		int arShift = fg.ArCoeffShiftMinus6 + 6;
		int[] coeffsCb = fg.ArCoeffsCbPlus128, coeffsCr = fg.ArCoeffsCrPlus128;
		for (int y = 3; y < chromaH; y++)
		{
			for (int x = 3; x < chromaW - 3; x++)
			{
				int s0 = 0, s1 = 0, pos = 0;
				for (int deltaRow = -lag; deltaRow <= 0; deltaRow++)
				{
					for (int deltaCol = -lag; deltaCol <= lag; deltaCol++)
					{
						int c0 = coeffsCb[pos] - 128;
						int c1 = coeffsCr[pos] - 128;
						if (deltaRow == 0 && deltaCol == 0)
						{
							if (fg.NumYPoints > 0)
							{
								int luma = 0;
								int lumaX = ((x - 3) << subX) + 3;
								int lumaY = ((y - 3) << subY) + 3;
								for (int i = 0; i <= subY; i++)
								{
									for (int j = 0; j <= subX; j++)
									{
										luma += lumaGrain[((lumaY + i) * LumaW) + lumaX + j];
									}
								}

								luma = Round2(luma, subX + subY);
								s0 += luma * c0;
								s1 += luma * c1;
							}

							break;
						}

						int at = ((y + deltaRow) * chromaW) + x + deltaCol;
						s0 += cbGrain[at] * c0;
						s1 += crGrain[at] * c1;
						pos++;
					}
				}

				int here = (y * chromaW) + x;
				cbGrain[here] = MathCompat.Clamp(cbGrain[here] + Round2(s0, arShift), grainMin, grainMax);
				crGrain[here] = MathCompat.Clamp(crGrain[here] + Round2(s1, arShift), grainMin, grainMax);
			}
		}
	}

	/// <summary>The scaling lookup initialization process (7.18.3.4) for one plane.</summary>
	/// <returns>ScalingLut[plane], 256 entries.</returns>
	private static int[] InitScalingLut(Av1FilmGrain fg, int plane)
	{
		int numPoints;
		byte[] xs, ys;
		if (plane == 0 || fg.ChromaScalingFromLuma)
		{
			numPoints = fg.NumYPoints;
			xs = fg.PointYValue;
			ys = fg.PointYScaling;
		}
		else if (plane == 1)
		{
			numPoints = fg.NumCbPoints;
			xs = fg.PointCbValue;
			ys = fg.PointCbScaling;
		}
		else
		{
			numPoints = fg.NumCrPoints;
			xs = fg.PointCrValue;
			ys = fg.PointCrScaling;
		}

		var lut = new int[256];
		if (numPoints == 0)
		{
			return lut;
		}

		for (int x = 0; x < xs[0]; x++)
		{
			lut[x] = ys[0];
		}

		for (int i = 0; i < numPoints - 1; i++)
		{
			int deltaY = ys[i + 1] - ys[i];
			int deltaX = xs[i + 1] - xs[i];
			if (deltaX <= 0)
			{
				// point_*_value must be increasing (6.8.20).
				throw new InvalidDataException("The AV1 film grain scaling points are not increasing.");
			}

			int delta = deltaY * ((65536 + (deltaX >> 1)) / deltaX);
			for (int x = 0; x < deltaX; x++)
			{
				lut[xs[i] + x] = ys[i] + (((x * delta) + 32768) >> 16);
			}
		}

		for (int x = xs[numPoints - 1]; x < 256; x++)
		{
			lut[x] = ys[numPoints - 1];
		}

		return lut;
	}

	/// <summary>scale_lut of the add noise synthesis process (7.18.3.5): interpolates between the entries for bit depths above 8.</summary>
	private static int ScaleLut(int[] lut, int index, int bitDepth)
	{
		int shift = bitDepth - 8;
		int x = index >> shift;
		int rem = index - (x << shift);
		if (bitDepth == 8 || x == 255)
		{
			return lut[x];
		}

		int start = lut[x];
		int end = lut[x + 1];
		return start + Round2((end - start) * rem, shift);
	}

	/// <summary>
	/// The add noise synthesis process (7.18.3.5): builds the noise stripes of 32 luma rows from 32x32 blocks of the grain
	/// templates at random offsets (blending horizontally adjacent blocks when overlap_flag), blends the stripes vertically
	/// into the noise image and adds the scaled noise to the samples.
	/// </summary>
	private static Av1Plane[] AddNoise(Av1Frame frame, Av1FilmGrain fg, Av1Plane[] input, int w, int h, int subX, int subY, bool[] noisy, int[] lumaGrain, int[]? cbGrain, int[]? crGrain, int chromaW, int[][] scalingLut, int grainMin, int grainMax)
	{
		int numPlanes = frame.NumPlanes;
		int bitDepth = frame.BitDepth;
		bool overlap = fg.OverlapFlag;
		var output = new Av1Plane[input.Length];
		for (int plane = 0; plane < input.Length; plane++)
		{
			output[plane] = input[plane].Clone();
		}

		// Clipping range of the blending.
		int minValue, maxLuma, maxChroma;
		if (fg.ClipToRestrictedRange)
		{
			minValue = 16 << (bitDepth - 8);
			maxLuma = 235 << (bitDepth - 8);
			maxChroma = frame.Sequence.MatrixCoefficients == Av1Const.MC_IDENTITY ? maxLuma : 240 << (bitDepth - 8);
		}
		else
		{
			minValue = 0;
			maxLuma = (256 << (bitDepth - 8)) - 1;
			maxChroma = maxLuma;
		}

		int scalingShift = fg.GrainScalingMinus8 + 8;
		int pixelMax = (1 << bitDepth) - 1;

		// Each block covers 16 positions of the (w + 1) / 2 loop; a block writes up to 34 samples from x * 2.
		int blocks = (((w + 1) / 2) + 15) / 16;
		int stripeW = (blocks * 32) + 2;
		var cur = new int[numPlanes][];
		var prev = new int[numPlanes][];
		for (int plane = 0; plane < numPlanes; plane++)
		{
			if (noisy[plane])
			{
				int rows = 34 >> (plane > 0 ? subY : 0);
				cur[plane] = new int[rows * stripeW];
				prev[plane] = new int[rows * stripeW];
			}
		}

		var noiseRow = new int[stripeW];
		Av1Plane inY = input[0];
		int lumaNum = 0;
		for (int y = 0; y < (h + 1) / 2; y += 16)
		{
			// The noise stripe lumaNum.
			int randomRegister = fg.GrainSeed;
			randomRegister ^= (((lumaNum * 37) + 178) & 255) << 8;
			randomRegister ^= ((lumaNum * 173) + 105) & 255;
			for (int x = 0; x < (w + 1) / 2; x += 16)
			{
				int rand = GetRandomNumber(ref randomRegister, 8);
				int offsetX = rand >> 4;
				int offsetY = rand & 15;
				for (int plane = 0; plane < numPlanes; plane++)
				{
					if (!noisy[plane])
					{
						continue;
					}

					int planeSubX = plane > 0 ? subX : 0;
					int planeSubY = plane > 0 ? subY : 0;
					int planeOffsetX = planeSubX != 0 ? 6 + offsetX : 9 + (offsetX * 2);
					int planeOffsetY = planeSubY != 0 ? 6 + offsetY : 9 + (offsetY * 2);
					int[] grain = plane == 0 ? lumaGrain : plane == 1 ? cbGrain! : crGrain!;
					int grainW = plane == 0 ? LumaW : chromaW;
					int[] stripe = cur[plane];
					for (int i = 0; i < 34 >> planeSubY; i++)
					{
						int grainRow = (planeOffsetY + i) * grainW;
						int stripeRow = i * stripeW;
						for (int j = 0; j < 34 >> planeSubX; j++)
						{
							int g = grain[grainRow + planeOffsetX + j];
							if (planeSubX == 0)
							{
								int at = stripeRow + (x * 2) + j;
								if (j < 2 && overlap && x > 0)
								{
									int old = stripe[at];
									g = j == 0 ? (old * 27) + (g * 17) : (old * 17) + (g * 27);
									g = MathCompat.Clamp(Round2(g, 5), grainMin, grainMax);
								}

								stripe[at] = g;
							}
							else
							{
								int at = stripeRow + x + j;
								if (j == 0 && overlap && x > 0)
								{
									int old = stripe[at];
									g = (old * 23) + (g * 22);
									g = MathCompat.Clamp(Round2(g, 5), grainMin, grainMax);
								}

								stripe[at] = g;
							}
						}
					}
				}
			}

			// The rows of the noise image in this stripe, blended with the previous stripe, then added to the samples.
			for (int plane = 0; plane < numPlanes; plane++)
			{
				if (!noisy[plane])
				{
					continue;
				}

				int planeSubX = plane > 0 ? subX : 0;
				int planeSubY = plane > 0 ? subY : 0;
				int planeW = (w + planeSubX) >> planeSubX;
				int planeH = (h + planeSubY) >> planeSubY;
				int stripeRows = 32 >> planeSubY;
				int[] stripe = cur[plane], before = prev[plane];
				for (int i = 0; i < stripeRows; i++)
				{
					int py = (lumaNum * stripeRows) + i;
					if (py >= planeH)
					{
						break;
					}

					bool blend = overlap && lumaNum > 0 && i < (planeSubY == 0 ? 2 : 1);
					for (int px = 0; px < planeW; px++)
					{
						int g = stripe[(i * stripeW) + px];
						if (blend)
						{
							int old = before[((i + stripeRows) * stripeW) + px];
							if (planeSubY == 0)
							{
								g = i == 0 ? (old * 27) + (g * 17) : (old * 17) + (g * 27);
							}
							else
							{
								g = (old * 23) + (g * 22);
							}

							g = MathCompat.Clamp(Round2(g, 5), grainMin, grainMax);
						}

						noiseRow[px] = g;
					}

					if (plane == 0)
					{
						AddLumaRow(input[0], output[0], py, w, noiseRow, scalingLut[0], bitDepth, scalingShift, minValue, maxLuma);
					}
					else
					{
						AddChromaRow(fg, plane, inY, input[plane], output[plane], py, w, planeW, subX, subY, noiseRow, scalingLut[plane], bitDepth, scalingShift, minValue, maxChroma, pixelMax);
					}
				}

				cur[plane] = before;
				prev[plane] = stripe;
			}

			lumaNum++;
		}

		return output;
	}

	/// <summary>Adds the noise of one luma row (the second loop of the blending of 7.18.3.5).</summary>
	private static void AddLumaRow(Av1Plane src, Av1Plane dst, int y, int w, int[] noiseRow, int[] lut, int bitDepth, int scalingShift, int minValue, int maxLuma)
	{
		ushort[] s = src.Data, d = dst.Data;
		int srcRow = y * src.Stride, dstRow = y * dst.Stride;
		for (int x = 0; x < w; x++)
		{
			int orig = s[srcRow + x];
			int noise = Round2(ScaleLut(lut, orig, bitDepth) * noiseRow[x], scalingShift);
			d[dstRow + x] = (ushort)MathCompat.Clamp(orig + noise, minValue, maxLuma);
		}
	}

	/// <summary>
	/// Adds the noise of one chroma row (the first loop of the blending of 7.18.3.5): the scaling is indexed by the
	/// average of the co-located luma samples (before the luma noise), or by its combination with the chroma sample
	/// through cb_mult / cb_luma_mult / cb_offset (cr_* for Cr) unless chroma_scaling_from_luma.
	/// </summary>
	private static void AddChromaRow(Av1FilmGrain fg, int plane, Av1Plane lumaPlane, Av1Plane src, Av1Plane dst, int y, int w, int planeW, int subX, int subY, int[] noiseRow, int[] lut, int bitDepth, int scalingShift, int minValue, int maxChroma, int pixelMax)
	{
		int mult = (plane == 1 ? fg.CbMult : fg.CrMult) - 128;
		int lumaMult = (plane == 1 ? fg.CbLumaMult : fg.CrLumaMult) - 128;
		int offset = (plane == 1 ? fg.CbOffset : fg.CrOffset) - 256;
		bool cfl = fg.ChromaScalingFromLuma;
		ushort[] s = src.Data, d = dst.Data, luma = lumaPlane.Data;
		int srcRow = y * src.Stride, dstRow = y * dst.Stride;
		int lumaRow = (y << subY) * lumaPlane.Stride;
		for (int x = 0; x < planeW; x++)
		{
			int lumaX = x << subX;
			int averageLuma;
			if (subX != 0)
			{
				int lumaNextX = Math.Min(lumaX + 1, w - 1);
				averageLuma = Round2(luma[lumaRow + lumaX] + luma[lumaRow + lumaNextX], 1);
			}
			else
			{
				averageLuma = luma[lumaRow + lumaX];
			}

			int orig = s[srcRow + x];
			int merged;
			if (cfl)
			{
				merged = averageLuma;
			}
			else
			{
				int combined = (averageLuma * lumaMult) + (orig * mult);
				merged = MathCompat.Clamp((combined >> 6) + (offset * (1 << (bitDepth - 8))), 0, pixelMax);
			}

			int noise = Round2(ScaleLut(lut, merged, bitDepth) * noiseRow[x], scalingShift);
			d[dstRow + x] = (ushort)MathCompat.Clamp(orig + noise, minValue, maxChroma);
		}
	}
}
