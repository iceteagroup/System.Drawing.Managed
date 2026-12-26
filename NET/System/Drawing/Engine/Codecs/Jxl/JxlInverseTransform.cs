// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>
/// Turns the coefficients of a VarDCT block into samples (ISO/IEC 18181-1, annex I.2). Coefficients are stored with the long
/// side of the block along the rows.
/// </summary>
internal sealed unsafe class JxlInverseTransform
{
	/// <summary>The number of floats that must follow coefficients in memory, as whole vectors are read.</summary>
	public const int Slack = 16;

	private const int SmallPitch = 16;
	private const float Sqrt2 = 1.41421356237f;

	/// <summary>1 / (2 cos((i + 0.5) pi / N)) for each size N as a power of two.</summary>
	private static readonly float[][] Multipliers = CreateMultipliers();

	/// <summary>The forward transforms of the low frequencies, scaled to the frequencies of blocks 8 times as large.</summary>
	private static readonly float[][] ForwardMatrices = CreateForwardMatrices();

	private static readonly float[] AfvBasis =
	{
		0.25f, 0.25f, 0.25f, 0.25f, 0.25f, 0.25f, 0.25f, 0.25f,
		0.25f, 0.25f, 0.25f, 0.25f, 0.25f, 0.25f, 0.25f, 0.25f,
		0.876902929799142f, 0.2206518106944235f, -0.10140050393753763f, -0.1014005039375375f, 0.2206518106944236f, -0.10140050393753777f, -0.10140050393753772f, -0.10140050393753763f,
		-0.10140050393753758f, -0.10140050393753769f, -0.1014005039375375f, -0.10140050393753768f, -0.10140050393753768f, -0.10140050393753759f, -0.10140050393753763f, -0.10140050393753741f,
		0f, 0f, 0.40670075830260755f, 0.44444816619734445f, 0f, 0f, 0.19574399372042936f, 0.2929100136981264f,
		-0.40670075830260716f, -0.19574399372042872f, 0f, 0.11379074460448091f, -0.44444816619734384f, -0.29291001369812636f, -0.1137907446044814f, 0f,
		0f, 0f, -0.21255748058288748f, 0.3085497062849767f, 0f, 0.4706702258572536f, -0.1621205195722993f, 0f,
		-0.21255748058287047f, -0.16212051957228327f, -0.47067022585725277f, -0.1464291867126764f, 0.3085497062849487f, 0f, -0.14642918671266536f, 0.4251149611657548f,
		0f, -0.7071067811865474f, 0f, 0f, 0.7071067811865476f, 0f, 0f, 0f,
		0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f,
		-0.4105377591765233f, 0.6235485373547691f, -0.06435071657946274f, -0.06435071657946266f, 0.6235485373547694f, -0.06435071657946284f, -0.0643507165794628f, -0.06435071657946274f,
		-0.06435071657946272f, -0.06435071657946279f, -0.06435071657946266f, -0.06435071657946277f, -0.06435071657946277f, -0.06435071657946273f, -0.06435071657946274f, -0.0643507165794626f,
		0f, 0f, -0.4517556589999482f, 0.15854503551840063f, 0f, -0.04038515160822202f, 0.0074182263792423875f, 0.39351034269210167f,
		-0.45175565899994635f, 0.007418226379244351f, 0.1107416575309343f, 0.08298163094882051f, 0.15854503551839705f, 0.3935103426921022f, 0.0829816309488214f, -0.45175565899994796f,
		0f, 0f, -0.304684750724869f, 0.5112616136591823f, 0f, 0f, -0.290480129728998f, -0.06578701549142804f,
		0.304684750724884f, 0.2904801297290076f, 0f, -0.23889773523344604f, -0.5112616136592012f, 0.06578701549142545f, 0.23889773523345467f, 0f,
		0f, 0f, 0.3017929516615495f, 0.25792362796341184f, 0f, 0.16272340142866204f, 0.09520022653475037f, 0f,
		0.3017929516615503f, 0.09520022653475055f, -0.16272340142866173f, -0.35312385449816297f, 0.25792362796341295f, 0f, -0.3531238544981624f, -0.6035859033230976f,
		0f, 0f, 0.40824829046386274f, 0f, 0f, 0f, 0f, -0.4082482904638628f,
		-0.4082482904638635f, 0f, 0f, -0.40824829046386296f, 0f, 0.4082482904638634f, 0.408248290463863f, 0f,
		0f, 0f, 0.1747866975480809f, 0.0812611176717539f, 0f, 0f, -0.3675398009862027f, -0.307882213957909f,
		-0.17478669754808135f, 0.3675398009862011f, 0f, 0.4826689115059883f, -0.08126111767175039f, 0.30788221395790305f, -0.48266891150598584f, 0f,
		0f, 0f, -0.21105601049335784f, 0.18567180916109802f, 0f, 0f, 0.49215859013738733f, -0.38525013709251915f,
		0.21105601049335806f, -0.49215859013738905f, 0f, 0.17419412659916217f, -0.18567180916109904f, 0.3852501370925211f, -0.1741941265991621f, 0f,
		0f, 0f, -0.14266084808807264f, -0.3416446842253372f, 0f, 0.7367497537172237f, 0.24627107722075148f, -0.08574019035519306f,
		-0.14266084808807344f, 0.24627107722075137f, 0.14883399227113567f, -0.04768680350229251f, -0.3416446842253373f, -0.08574019035519267f, -0.047686803502292804f, -0.14266084808807242f,
		0f, 0f, -0.13813540350758585f, 0.3302282550303788f, 0f, 0.08755115000587084f, -0.07946706605909573f, -0.4613374887461511f,
		-0.13813540350758294f, -0.07946706605910261f, 0.49724647109535086f, 0.12538059448563663f, 0.3302282550303805f, -0.4613374887461554f, 0.12538059448564315f, -0.13813540350758452f,
		0f, 0f, -0.17437602599651067f, 0.0702790691196284f, 0f, -0.2921026642334881f, 0.3623817333531167f, 0f,
		-0.1743760259965108f, 0.36238173335311646f, 0.29210266423348785f, -0.4326608024727445f, 0.07027906911962818f, 0f, -0.4326608024727457f, 0.34875205199302267f,
		0f, 0f, 0.11354987314994337f, -0.07417504595810355f, 0f, 0.19402893032594343f, -0.435190496523228f, 0.21918684838857466f,
		0.11354987314994257f, -0.4351904965232251f, 0.5550443808910661f, -0.25468277124066463f, -0.07417504595810233f, 0.2191868483885728f, -0.25468277124066413f, 0.1135498731499429f,
	};

	private readonly float[] columns = new float[2 * 256 * Vector<float>.Count];
	private float[] first = Array.Empty<float>();
	private float[] second = Array.Empty<float>();

	/// <summary>Computes the lowest frequencies of a block from the low frequency image.</summary>
	/// <param name="block">The kind of block.</param>
	/// <param name="source">The first sample of the block in the low frequency image.</param>
	/// <param name="stride">The stride of the low frequency image.</param>
	/// <param name="coefficients">The coefficients to change.</param>
	public static void SetLowFrequencies(in JxlBlockKind block, float* source, int stride, float* coefficients)
	{
		int rows = block.Rows;
		int columns = block.Columns;
		if (rows * columns == 1)
		{
			coefficients[0] = source[0];
			return;
		}

		float* temporary = stackalloc float[32 * 32];
		fixed (float* horizontal = ForwardMatrices[JxlEntropyCode.FloorLog2((uint)columns)], vertical = ForwardMatrices[JxlEntropyCode.FloorLog2((uint)rows)])
		{
			for (int y = 0; y < rows; y++)
			{
				for (int u = 0; u < columns; u++)
				{
					float sum = 0;
					for (int x = 0; x < columns; x++)
					{
						sum += source[((long)y * stride) + x] * horizontal[(u * columns) + x];
					}

					temporary[(y * columns) + u] = sum;
				}
			}

			int pitch = Math.Max(rows, columns) * 8;
			for (int v = 0; v < rows; v++)
			{
				for (int u = 0; u < columns; u++)
				{
					float sum = 0;
					for (int y = 0; y < rows; y++)
					{
						sum += temporary[(y * columns) + u] * vertical[(v * rows) + y];
					}

					coefficients[rows < columns ? (v * pitch) + u : (u * pitch) + v] = sum;
				}
			}
		}
	}

	/// <summary>Turns coefficients into samples.</summary>
	/// <param name="block">The kind of block.</param>
	/// <param name="coefficients">The coefficients.</param>
	/// <param name="target">The first sample of the block.</param>
	/// <param name="stride">The stride of the samples.</param>
	public void Apply(in JxlBlockKind block, float* coefficients, float* target, int stride)
	{
		switch (block.Transform)
		{
			case JxlTransformType.Dct:
				this.InverseDct(block.Rows * 8, block.Columns * 8, coefficients, Math.Max(block.Rows, block.Columns) * 8, target, stride);
				break;
			case JxlTransformType.Identity:
				InverseIdentity(coefficients, target, stride);
				break;
			case JxlTransformType.Dct2:
				InverseDct2(coefficients, target, stride);
				break;
			case JxlTransformType.Dct4X4:
				this.InverseDct4X4(coefficients, target, stride);
				break;
			case JxlTransformType.Dct4X8:
				this.InverseDct4X8(coefficients, target, stride, isUpright: false);
				break;
			case JxlTransformType.Dct8X4:
				this.InverseDct4X8(coefficients, target, stride, isUpright: true);
				break;
			default:
				this.InverseAfv(coefficients, target, stride, (int)(block.Transform - JxlTransformType.Afv0));
				break;
		}
	}

	private static float[][] CreateMultipliers()
	{
		float[][] result = new float[9][];
		for (int log = 0; log < result.Length; log++)
		{
			int size = 1 << log;
			result[log] = new float[size / 2];
			for (int i = 0; i < size / 2; i++)
			{
				result[log][i] = (float)(1 / (2 * Math.Cos((i + 0.5) * Math.PI / size)));
			}
		}

		return result;
	}

	private static float[][] CreateForwardMatrices()
	{
		float[][] result = new float[6][];
		for (int log = 0; log < result.Length; log++)
		{
			int size = 1 << log;
			result[log] = new float[size * size];
			for (int u = 0; u < size; u++)
			{
				double angle = u * Math.PI / (16 * size);
				double scale = (u == 0 ? 1 : Math.Sqrt(2)) / (size * Math.Cos(angle) * Math.Cos(2 * angle) * Math.Cos(4 * angle));
				for (int x = 0; x < size; x++)
				{
					result[log][(u * size) + x] = (float)(scale * Math.Cos((x + 0.5) * u * Math.PI / size));
				}
			}
		}

		return result;
	}

	private static void Transpose(float* source, int sourceStride, float* target, int targetStride, int rows, int columns)
	{
		for (int y = 0; y < rows; y += 4)
		{
			for (int x = 0; x < columns; x += 4)
			{
				float* from = source + (y * sourceStride) + x;
				float* to = target + (x * targetStride) + y;
				for (int i = 0; i < 4; i++)
				{
					to[0] = from[0];
					to[targetStride] = from[1];
					to[2 * targetStride] = from[2];
					to[3 * targetStride] = from[3];
					from += sourceStride;
					to++;
				}
			}
		}
	}

	/// <summary>Transforms columns of any number.</summary>
	private static void InverseColumns(int size, int count, float* source, int sourceStride, float* target, int targetStride, float* temporary)
	{
		for (int x = 0; x < count; x += Vector<float>.Count)
		{
			Inverse(size, source + x, sourceStride, target + x, targetStride, temporary);
		}
	}

	/// <summary>Transforms a vector of columns.</summary>
	private static void Inverse(int size, float* source, int sourceStride, float* target, int targetStride, float* temporary)
	{
		if (size == 8)
		{
			Inverse8(source, sourceStride, target, targetStride);
			return;
		}

		if (size == 4)
		{
			Inverse4(source, sourceStride, target, targetStride);
			return;
		}

		int pitch = Vector<float>.Count;
		int half = size / 2;
		float* even = temporary;
		float* odd = temporary + (half * pitch);
		float* rest = temporary + (size * pitch);
		Vector<float> previous = JxlPlane.Load(source + sourceStride);
		JxlPlane.Store(even, JxlPlane.Load(source));
		JxlPlane.Store(odd, previous * Sqrt2);
		for (int i = 1; i < half; i++)
		{
			JxlPlane.Store(even + (i * pitch), JxlPlane.Load(source + (2 * i * sourceStride)));
			Vector<float> value = JxlPlane.Load(source + (((2 * i) + 1) * sourceStride));
			JxlPlane.Store(odd + (i * pitch), value + previous);
			previous = value;
		}

		Inverse(half, even, pitch, even, pitch, rest);
		Inverse(half, odd, pitch, odd, pitch, rest);
		fixed (float* multipliers = Multipliers[JxlEntropyCode.FloorLog2((uint)size)])
		{
			for (int i = 0; i < half; i++)
			{
				Vector<float> a = JxlPlane.Load(even + (i * pitch));
				Vector<float> b = JxlPlane.Load(odd + (i * pitch)) * multipliers[i];
				JxlPlane.Store(target + (i * targetStride), a + b);
				JxlPlane.Store(target + ((size - 1 - i) * targetStride), a - b);
			}
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void Inverse4(ref Vector<float> a, ref Vector<float> b, ref Vector<float> c, ref Vector<float> d)
	{
		Vector<float> even0 = a + c;
		Vector<float> even1 = a - c;
		Vector<float> first = b * Sqrt2;
		Vector<float> second = b + d;
		Vector<float> odd0 = (first + second) * 0.541196100146197f;
		Vector<float> odd1 = (first - second) * 1.3065629648763764f;
		a = even0 + odd0;
		b = even1 + odd1;
		c = even1 - odd1;
		d = even0 - odd0;
	}

	private static void Inverse4(float* source, int sourceStride, float* target, int targetStride)
	{
		Vector<float> a = JxlPlane.Load(source);
		Vector<float> b = JxlPlane.Load(source + sourceStride);
		Vector<float> c = JxlPlane.Load(source + (2 * sourceStride));
		Vector<float> d = JxlPlane.Load(source + (3 * sourceStride));
		Inverse4(ref a, ref b, ref c, ref d);
		JxlPlane.Store(target, a);
		JxlPlane.Store(target + targetStride, b);
		JxlPlane.Store(target + (2 * targetStride), c);
		JxlPlane.Store(target + (3 * targetStride), d);
	}

	private static void Inverse8(float* source, int sourceStride, float* target, int targetStride)
	{
		Vector<float> a = JxlPlane.Load(source);
		Vector<float> b = JxlPlane.Load(source + (2 * sourceStride));
		Vector<float> c = JxlPlane.Load(source + (4 * sourceStride));
		Vector<float> d = JxlPlane.Load(source + (6 * sourceStride));
		Inverse4(ref a, ref b, ref c, ref d);
		Vector<float> h = JxlPlane.Load(source + sourceStride);
		Vector<float> f = JxlPlane.Load(source + (3 * sourceStride));
		Vector<float> g = JxlPlane.Load(source + (5 * sourceStride));
		Vector<float> e = h * Sqrt2;
		h = JxlPlane.Load(source + (7 * sourceStride)) + g;
		g += f;
		f += JxlPlane.Load(source + sourceStride);
		Inverse4(ref e, ref f, ref g, ref h);
		e *= 0.5097955791041592f;
		f *= 0.6013448869350453f;
		g *= 0.8999762231364156f;
		h *= 2.5629154477415055f;
		JxlPlane.Store(target, a + e);
		JxlPlane.Store(target + targetStride, b + f);
		JxlPlane.Store(target + (2 * targetStride), c + g);
		JxlPlane.Store(target + (3 * targetStride), d + h);
		JxlPlane.Store(target + (4 * targetStride), d - h);
		JxlPlane.Store(target + (5 * targetStride), c - g);
		JxlPlane.Store(target + (6 * targetStride), b - f);
		JxlPlane.Store(target + (7 * targetStride), a - e);
	}

	private static void Copy(float* source, int sourceStride, float* target, int targetStride, int rows, int columns)
	{
		for (int y = 0; y < rows; y++)
		{
			for (int x = 0; x < columns; x++)
			{
				target[x] = source[x];
			}

			source += sourceStride;
			target += targetStride;
		}
	}

	private static void InverseIdentity(float* coefficients, float* target, int stride)
	{
		float* averages = stackalloc float[4];
		GetAverages(coefficients, averages);
		for (int i = 0; i < 4; i++)
		{
			float* from = coefficients + ((i >> 1) * 8) + (i & 1);
			float* to = target + ((i >> 1) * 4 * stride) + ((i & 1) * 4);
			float sum = 0;
			for (int j = 1; j < 16; j++)
			{
				sum += from[((j >> 2) * 16) + ((j & 3) * 2)];
			}

			float center = averages[i] - (sum * (1f / 16));
			for (int j = 0; j < 16; j++)
			{
				to[((j >> 2) * stride) + (j & 3)] = from[((j >> 2) * 16) + ((j & 3) * 2)] + center;
			}

			to[0] = from[18] + center;
			to[stride + 1] = center;
		}
	}

	private static void InverseDct2(float* coefficients, float* target, int stride)
	{
		float* temporary = stackalloc float[64];
		for (int half = 1; half <= 4; half *= 2)
		{
			for (int y = 0; y < half; y++)
			{
				for (int x = 0; x < half; x++)
				{
					float a = coefficients[(y * 8) + x];
					float b = coefficients[(y * 8) + half + x];
					float c = coefficients[((y + half) * 8) + x];
					float d = coefficients[((y + half) * 8) + half + x];
					float* to = temporary + (y * 16) + (x * 2);
					to[0] = a + b + c + d;
					to[1] = a + b - c - d;
					to[8] = a - b + c - d;
					to[9] = a - b - c + d;
				}
			}

			Copy(temporary, 8, coefficients, 8, half * 2, half * 2);
		}

		Copy(coefficients, 8, target, stride, 8, 8);
	}

	/// <summary>Turns the first four coefficients into the averages of the quarters of an 8x8 block.</summary>
	private static void GetAverages(float* coefficients, float* averages)
	{
		float a = coefficients[0];
		float b = coefficients[1];
		float c = coefficients[8];
		float d = coefficients[9];
		averages[0] = a + b + c + d;
		averages[1] = a + b - c - d;
		averages[2] = a - b + c - d;
		averages[3] = a - b - c + d;
	}

	/// <summary>Turns coefficients of a cosine transform into samples.</summary>
	private void InverseDct(int rows, int columns, float* coefficients, int pitch, float* target, int stride)
	{
		int width = Vector<float>.Count;
		int size = Math.Max(rows, width) * Math.Max(columns, width);
		if (this.first.Length < size)
		{
			this.first = new float[size];
			this.second = new float[size];
		}

		fixed (float* first = this.first, second = this.second, temporary = this.columns)
		{
			// The blocks are laid out as rows of the horizontal frequencies first, as those are transformed as columns.
			int rowPitch = Math.Max(rows, width);
			int columnPitch = Math.Max(columns, width);
			if (rows < columns)
			{
				Transpose(coefficients, pitch, first, rowPitch, rows, columns);
				InverseColumns(columns, rows, first, rowPitch, first, rowPitch, temporary);
			}
			else
			{
				InverseColumns(columns, rows, coefficients, pitch, first, rowPitch, temporary);
			}

			Transpose(first, rowPitch, second, columnPitch, columns, rows);
			if (columns >= width)
			{
				InverseColumns(rows, columns, second, columnPitch, target, stride, temporary);
			}
			else
			{
				InverseColumns(rows, columns, second, columnPitch, second, columnPitch, temporary);
				Copy(second, columnPitch, target, stride, rows, columns);
			}
		}
	}

	private void InverseDct4X4(float* coefficients, float* target, int stride)
	{
		float* averages = stackalloc float[4];
		float* block = stackalloc float[(4 * SmallPitch) + Slack];
		GetAverages(coefficients, averages);
		for (int i = 0; i < 4; i++)
		{
			float* from = coefficients + ((i >> 1) * 8) + (i & 1);
			for (int j = 1; j < 16; j++)
			{
				block[((j >> 2) * SmallPitch) + (j & 3)] = from[((j >> 2) * 16) + ((j & 3) * 2)];
			}

			block[0] = averages[i];
			this.InverseDct(4, 4, block, SmallPitch, target + ((i >> 1) * 4 * stride) + ((i & 1) * 4), stride);
		}
	}

	private void InverseDct4X8(float* coefficients, float* target, int stride, bool isUpright)
	{
		float* block = stackalloc float[(4 * SmallPitch) + Slack];
		for (int i = 0; i < 2; i++)
		{
			Copy(coefficients + (i * 8), 16, block, SmallPitch, 4, 8);
			block[0] = i == 0 ? coefficients[0] + coefficients[8] : coefficients[0] - coefficients[8];
			if (isUpright)
			{
				this.InverseDct(8, 4, block, SmallPitch, target + (i * 4), stride);
			}
			else
			{
				this.InverseDct(4, 8, block, SmallPitch, target + (i * 4 * stride), stride);
			}
		}
	}

	private void InverseAfv(float* coefficients, float* target, int stride, int kind)
	{
		int right = kind & 1;
		int bottom = kind >> 1;
		float* block = stackalloc float[(4 * SmallPitch) + Slack];
		float* corner = stackalloc float[16];
		corner[0] = (coefficients[0] + coefficients[8] + coefficients[1]) * 4;
		for (int i = 1; i < 16; i++)
		{
			corner[i] = coefficients[((i >> 2) * 16) + ((i & 3) * 2)];
		}

		// The corner uses a transform of its own that leaves out three samples.
		float* samples = target + (bottom * 4 * stride) + (right * 4);
		fixed (float* basis = AfvBasis)
		{
			for (int i = 0; i < 16; i++)
			{
				float sum = 0;
				for (int j = 0; j < 16; j++)
				{
					sum += corner[j] * basis[(j * 16) + i];
				}

				int x = right != 0 ? 3 - (i & 3) : i & 3;
				int y = bottom != 0 ? 3 - (i >> 2) : i >> 2;
				samples[(y * stride) + x] = sum;
			}
		}

		for (int i = 1; i < 16; i++)
		{
			block[((i >> 2) * SmallPitch) + (i & 3)] = coefficients[((i >> 2) * 16) + ((i & 3) * 2) + 1];
		}

		block[0] = coefficients[0] + coefficients[8] - coefficients[1];
		this.InverseDct(4, 4, block, SmallPitch, target + (bottom * 4 * stride) + (right != 0 ? 0 : 4), stride);
		Copy(coefficients + 8, 16, block, SmallPitch, 4, 8);
		block[0] = coefficients[0] - coefficients[8];
		this.InverseDct(4, 8, block, SmallPitch, target + (bottom != 0 ? 0 : 4 * stride), stride);
	}
}
