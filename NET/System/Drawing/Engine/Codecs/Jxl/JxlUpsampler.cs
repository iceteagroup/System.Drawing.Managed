// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.Drawing.Engine.Pixels;
using System.Numerics;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>
/// Enlarges planes by 2, 4 or 8 with kernels of 5 x 5 samples (ISO/IEC 18181-1, annex K), and chroma planes by 2 in one
/// direction.
/// </summary>
internal static unsafe class JxlUpsampler
{
	private const int KernelSize = 5;
	private const int KernelArea = KernelSize * KernelSize;

	private static readonly float[][] DefaultWeights =
	{
		new[]
		{
			-0.01716200f, -0.03452303f, -0.04022174f, -0.02921014f, -0.00624645f, 0.14111091f, 0.28896755f, 0.00278718f,
			-0.01610267f, 0.56661550f, 0.03777607f, -0.01986694f, -0.03144731f, -0.01185068f, -0.00213539f,
		},
		new[]
		{
			-0.02419067f, -0.03491987f, -0.03693351f, -0.03094285f, -0.00529785f, -0.01663432f, -0.03556863f, -0.03888905f,
			-0.03516850f, -0.00989469f, 0.23651958f, 0.33392945f, -0.01073543f, -0.01313181f, -0.03556694f, 0.13048175f,
			0.40103025f, 0.03951150f, -0.02077584f, 0.46914198f, -0.00209270f, -0.01484589f, -0.04064806f, 0.18942530f,
			0.56279892f, 0.06674400f, -0.02335494f, -0.03551682f, -0.00754830f, -0.02267919f, -0.02363578f, 0.00315804f,
			-0.03399098f, -0.01359519f, -0.00091653f, -0.00335467f, -0.01163294f, -0.01610294f, -0.00974088f, -0.00191622f,
			-0.01095446f, -0.03198464f, -0.04455121f, -0.02799790f, -0.00645912f, 0.06390599f, 0.22963888f, 0.00630981f,
			-0.01897349f, 0.67537268f, 0.08483369f, -0.02534994f, -0.02205197f, -0.01667999f, -0.00384443f,
		},
		new[]
		{
			-0.02928613f, -0.03706353f, -0.03783812f, -0.03324558f, -0.00447632f, -0.02519406f, -0.03752601f, -0.03901508f,
			-0.03663285f, -0.00646649f, -0.02066407f, -0.03838633f, -0.04002101f, -0.03900035f, -0.00901973f, -0.01626393f,
			-0.03954148f, -0.04046620f, -0.03979621f, -0.01224485f, 0.29895328f, 0.35757708f, -0.02447552f, -0.01081748f,
			-0.04314594f, 0.23903219f, 0.41119301f, -0.00573046f, -0.01450239f, -0.04246845f, 0.17567618f, 0.45220643f,
			0.02287757f, -0.01936783f, -0.03583255f, 0.11572472f, 0.47416733f, 0.06284440f, -0.02685066f, 0.42720050f,
			-0.02248939f, -0.01155273f, -0.04562755f, 0.28689496f, 0.49093869f, -0.00007891f, -0.01545926f, -0.04562659f,
			0.21238920f, 0.53980934f, 0.03369474f, -0.02070211f, -0.03866988f, 0.14229550f, 0.56593398f, 0.08045181f,
			-0.02888298f, -0.03680918f, -0.00542229f, -0.02920477f, -0.02788574f, -0.02118180f, -0.03942402f, -0.00775547f,
			-0.02433614f, -0.03193943f, -0.02030828f, -0.04044014f, -0.01074016f, -0.01930822f, -0.03620399f, -0.01974125f,
			-0.03919545f, -0.01456093f, -0.00045072f, -0.00360110f, -0.01020207f, -0.01231907f, -0.00638988f, -0.00071592f,
			-0.00279122f, -0.00957115f, -0.01288327f, -0.00730937f, -0.00107783f, -0.00210156f, -0.00890705f, -0.01317668f,
			-0.00813895f, -0.00153491f, -0.02128481f, -0.04173044f, -0.04831487f, -0.03293190f, -0.00525260f, -0.01720322f,
			-0.04052736f, -0.05045706f, -0.03607317f, -0.00738030f, -0.01341764f, -0.03965629f, -0.05151616f, -0.03814886f,
			-0.01005819f, 0.18968273f, 0.33063684f, -0.01300105f, -0.01372950f, -0.04017465f, 0.13727832f, 0.36402234f,
			0.01027890f, -0.01832107f, -0.03365072f, 0.08734506f, 0.38194295f, 0.04338228f, -0.02525993f, 0.56408126f,
			0.00458352f, -0.01648227f, -0.04887868f, 0.24585519f, 0.62026135f, 0.04314807f, -0.02213737f, -0.04158014f,
			0.16637289f, 0.65027023f, 0.09621636f, -0.03101388f, -0.04082742f, -0.00904519f, -0.02790922f, -0.02117818f,
			0.00798662f, -0.03995711f, -0.01243427f, -0.02231705f, -0.02946266f, 0.00992055f, -0.03600283f, -0.01684920f,
			-0.00111684f, -0.00411204f, -0.01297130f, -0.01723725f, -0.01022545f, -0.00165306f, -0.00313110f, -0.01218016f,
			-0.01763266f, -0.01125620f, -0.00231663f, -0.01374149f, -0.03797620f, -0.05142937f, -0.03117307f, -0.00581914f,
			-0.01064003f, -0.03608089f, -0.05272168f, -0.03375670f, -0.00795586f, 0.09628104f, 0.27129991f, -0.00353779f,
			-0.01734151f, -0.03153981f, 0.05686230f, 0.28500998f, 0.02230594f, -0.02374955f, 0.68214326f, 0.05018048f,
			-0.02320852f, -0.04383616f, 0.18459474f, 0.71517975f, 0.10805613f, -0.03263677f, -0.03637639f, -0.01394373f,
			-0.02511203f, -0.01728636f, 0.05407331f, -0.02867568f, -0.01893131f, -0.00240854f, -0.00446511f, -0.01636187f,
			-0.02377053f, -0.01522848f, -0.00333334f, -0.00819975f, -0.02964169f, -0.04499287f, -0.02745350f, -0.00612408f,
			0.02727416f, 0.19446600f, 0.00159832f, -0.02232473f, 0.74982506f, 0.11452620f, -0.03348048f, -0.01605681f,
			-0.02070339f, -0.00458223f,
		},
	};

	/// <summary>Returns the number of weights the kernels of a scale are made of.</summary>
	/// <param name="index">0 for the scale 2, 1 for 4, 2 for 8.</param>
	/// <returns>The number of weights.</returns>
	public static int WeightCount(int index) => DefaultWeights[index].Length;

	/// <summary>Enlarges a plane.</summary>
	/// <param name="source">The plane.</param>
	/// <param name="scale">The scale: 2, 4 or 8.</param>
	/// <param name="width">The width of the result: at most the scaled width.</param>
	/// <param name="height">The height of the result: at most the scaled height.</param>
	/// <param name="customWeights">The weights of the image per scale; null for the default ones.</param>
	/// <returns>The enlarged plane.</returns>
	public static JxlPlane Upsample(JxlPlane source, int scale, int width, int height, float[]?[] customWeights)
	{
		int index = scale == 2 ? 0 : scale == 4 ? 1 : 2;
		float[] kernels = CreateKernels(customWeights[index] ?? DefaultWeights[index], scale);
		JxlPlane target = new(width, height, source.Width * scale, height);
		source.ExtendRows(KernelSize / 2);
		ParallelRows.For(
			0,
			source.Height,
			(long)source.Width * scale * scale * 8,
			() => new float[(source.Width + (2 * Vector<float>.Count) + KernelSize) * 5],
			(y, scratch) => UpsampleRow(source, target, y, scale, kernels, scratch));
		return target;
	}

	/// <summary>Doubles the width of a chroma plane.</summary>
	/// <param name="source">The plane.</param>
	/// <param name="width">The width of the result: at most the doubled width.</param>
	/// <returns>The wider plane.</returns>
	public static JxlPlane DoubleWidth(JxlPlane source, int width)
	{
		JxlPlane target = new(width, source.Height, source.Width * 2, source.Height);
		source.ExtendRows(1);
		ParallelRows.For(0, source.Height, width, y =>
		{
			fixed (float* sourceSamples = source.Samples, targetSamples = target.Samples)
			{
				float* from = sourceSamples + source.Start(y);
				float* to = targetSamples + target.Start(y);
				for (int x = 0; x < source.Width; x++)
				{
					float near = from[x] * 0.75f;
					to[2 * x] = near + (0.25f * from[x - 1]);
					to[(2 * x) + 1] = near + (0.25f * from[x + 1]);
				}
			}
		});
		return target;
	}

	/// <summary>Doubles the height of a chroma plane.</summary>
	/// <param name="source">The plane.</param>
	/// <param name="height">The height of the result: at most the doubled height.</param>
	/// <returns>The higher plane.</returns>
	public static JxlPlane DoubleHeight(JxlPlane source, int height)
	{
		JxlPlane target = new(source.Width, height);
		ParallelRows.For(0, height, source.Width, y =>
		{
			fixed (float* sourceSamples = source.Samples, targetSamples = target.Samples)
			{
				float* near = sourceSamples + source.Start(y >> 1);
				float* far = sourceSamples + source.MirroredStart((y >> 1) + ((y & 1) == 0 ? -1 : 1));
				float* to = targetSamples + target.Start(y);
				for (int x = 0; x < source.Width; x += Vector<float>.Count)
				{
					JxlPlane.Store(to + x, (JxlPlane.Load(near + x) * 0.75f) + (JxlPlane.Load(far + x) * 0.25f));
				}
			}
		});
		return target;
	}

	/// <summary>Creates the kernel of each position inside an enlarged sample from the weights: they are mirrored and symmetric.</summary>
	private static float[] CreateKernels(float[] weights, int scale)
	{
		int half = scale / 2;
		int size = half * KernelSize;
		float[] kernels = new float[scale * scale * KernelArea];
		for (int i = 0; i < kernels.Length; i++)
		{
			int row = Position(i / KernelArea / scale, (i % KernelArea) / KernelSize);
			int column = Position((i / KernelArea) % scale, i % KernelSize);
			int min = Math.Min(row, column);
			kernels[i] = weights[(size * min) - (min * (min - 1) / 2) + Math.Max(row, column) - min];
		}

		return kernels;

		int Position(int offset, int tap) => offset < half ? (offset * KernelSize) + tap : ((scale - 1 - offset) * KernelSize) + KernelSize - 1 - tap;
	}

	private static void UpsampleRow(JxlPlane source, JxlPlane target, int y, int scale, float[] kernelWeights, float[] scratch)
	{
		int width = source.Width;
		int lanes = Vector<float>.Count;
		int stride = width + (2 * lanes) + KernelSize;
		fixed (float* sourceSamples = source.Samples, targetSamples = target.Samples, kernels = kernelWeights, minimum = scratch)
		{
			float* maximum = minimum + stride;
			float* sums = maximum + stride;
			float** rows = stackalloc float*[KernelSize];
			for (int i = 0; i < KernelSize; i++)
			{
				rows[i] = sourceSamples + source.MirroredStart(y - (KernelSize / 2) + i) - (KernelSize / 2);
			}

			// The extremes of each column first, then those of five columns.
			float* lowest = sums + stride;
			float* highest = lowest + stride;
			for (int x = 0; x < width + KernelSize - 1; x += lanes)
			{
				Vector<float> min = JxlPlane.Load(rows[0] + x);
				Vector<float> max = min;
				for (int i = 1; i < KernelSize; i++)
				{
					Vector<float> value = JxlPlane.Load(rows[i] + x);
					min = Vector.Min(min, value);
					max = Vector.Max(max, value);
				}

				JxlPlane.Store(lowest + x, min);
				JxlPlane.Store(highest + x, max);
			}

			for (int x = 0; x < width; x += lanes)
			{
				Vector<float> min = JxlPlane.Load(lowest + x);
				Vector<float> max = JxlPlane.Load(highest + x);
				for (int i = 1; i < KernelSize; i++)
				{
					min = Vector.Min(min, JxlPlane.Load(lowest + x + i));
					max = Vector.Max(max, JxlPlane.Load(highest + x + i));
				}

				JxlPlane.Store(minimum + x, min);
				JxlPlane.Store(maximum + x, max);
			}

			for (int row = 0; row < scale && (y * scale) + row < target.Height; row++)
			{
				float* to = targetSamples + target.Start((y * scale) + row);
				for (int column = 0; column < scale; column++)
				{
					float* kernel = kernels + (((row * scale) + column) * KernelArea);
					for (int x = 0; x < width; x += lanes)
					{
						Vector<float> sum = Vector<float>.Zero;
						for (int i = 0; i < KernelSize; i++)
						{
							float* from = rows[i] + x;
							float* weights = kernel + (i * KernelSize);
							sum += JxlPlane.Load(from) * weights[0];
							sum += JxlPlane.Load(from + 1) * weights[1];
							sum += JxlPlane.Load(from + 2) * weights[2];
							sum += JxlPlane.Load(from + 3) * weights[3];
							sum += JxlPlane.Load(from + 4) * weights[4];
						}

						JxlPlane.Store(sums + x, Vector.Min(Vector.Max(sum, JxlPlane.Load(minimum + x)), JxlPlane.Load(maximum + x)));
					}

					for (int x = 0; x < width; x++)
					{
						to[(x * scale) + column] = sums[x];
					}
				}
			}
		}
	}
}
