// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.IO;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>
/// The tables that the coefficients of VarDCT blocks are multiplied by (ISO/IEC 18181-1, annex I.2.4).
/// </summary>
internal sealed class JxlQuantTables
{
	/// <summary>The number of tables.</summary>
	public const int Count = 17;

	private const float Minimum = 1e-8f;

	/// <summary>The number of 8x8 blocks along the short side of the blocks of each table.</summary>
	private static readonly byte[] ShortSides = { 1, 1, 1, 1, 2, 4, 1, 1, 2, 1, 1, 8, 4, 16, 8, 32, 16 };

	/// <summary>The number of 8x8 blocks along the long side of the blocks of each table.</summary>
	private static readonly byte[] LongSides = { 1, 1, 1, 1, 2, 4, 2, 4, 4, 1, 1, 8, 8, 16, 16, 32, 32 };

	private static readonly float[] DefaultIdentity = { 280f, 3160f, 3160f, 60f, 864f, 864f, 18f, 200f, 200f };

	private static readonly float[] DefaultDct2 =
	{
		3840f, 2560f, 1280f, 640f, 480f, 300f,
		960f, 640f, 320f, 180f, 140f, 120f,
		640f, 320f, 128f, 64f, 32f, 16f,
	};

	private static readonly float[] DefaultAfv =
	{
		3072f, 3072f, 256f, 256f, 256f, 414f, 0f, 0f, 0f,
		1024f, 1024f, 50f, 50f, 50f, 58f, 0f, 0f, 0f,
		384f, 384f, 12f, 12f, 12f, 22f, -0.25f, -0.25f, -0.25f,
	};

	/// <summary>The default distance bands of each table, those of X, Y and B one after the other.</summary>
	private static readonly float[][] DefaultBands =
	{
		new[]
		{
			3150f, 0f, -0.4f, -0.4f, -0.4f, -2f,
			560f, 0f, -0.3f, -0.3f, -0.3f, -0.3f,
			512f, -2f, -1f, 0f, -1f, -2f,
		},
		Array.Empty<float>(),
		Array.Empty<float>(),
		new[]
		{
			2200f, 0f, 0f, 0f,
			392f, 0f, 0f, 0f,
			112f, -0.25f, -0.25f, -0.5f,
		},
		new[]
		{
			8996.872571181411f, -1.3000777393353804f, -0.49424529824571223f, -0.43909377445710346f, -0.6350101832695744f, -0.9017726405082761f, -1.6162099239887413f,
			3191.4836629684423f, -0.6742458210419435f, -0.80745813428471f, -0.4492583748484344f, -0.35865440981033403f, -0.313223891118773f, -0.3761502531572548f,
			1157.504081454872f, -2.053142316580441f, -1.4f, -0.5068713003337839f, -0.42708730624733904f, -1.4856834539296244f, -4.92091428844016f,
		},
		new[]
		{
			15718.408309825189f, -1.025f, -0.98f, -0.9012f, -0.4f, -0.48819395464f, -0.421064f, -0.27f,
			7305.7636810695985f, -0.8041958212306402f, -0.7633036457487539f, -0.5566037999011146f, -0.49785304658857626f, -0.43699592683512467f, -0.4018086652624211f, -0.2732168312535804f,
			3803.5317372121503f, -3.060733579805728f, -2.0413270132490346f, -2.023565015972742f, -0.5495389509954993f, -0.4f, -0.4f, -0.3f,
		},
		new[]
		{
			7240.7734393502f, -0.7f, -0.7f, -0.2f, -0.2f, -0.2f, -0.5f,
			1448.15468787004f, -0.5f, -0.5f, -0.5f, -0.2f, -0.2f, -0.2f,
			506.854140754517f, -1.4f, -0.2f, -0.5f, -0.5f, -1.5f, -3.6f,
		},
		new[]
		{
			16283.24947106489f, -1.7812845336559429f, -1.6309059012653515f, -1.038217903431354f, -0.85f, -0.7f, -0.9f, -1.2360638576849587f,
			5089.157508849215f, -0.3200493914527869f, -0.35362849922161443f, -0.3034f, -0.61f, -0.5f, -0.5f, -0.6f,
			3397.7760327530873f, -0.3213273626931534f, -0.34507619223117997f, -0.7034f, -0.9f, -1f, -1f, -1.175460557626521f,
		},
		new[]
		{
			13844.970764423006f, -0.971138f, -0.658f, -0.42026f, -0.22712f, -0.2206f, -0.226f, -0.6f,
			4798.964084220745f, -0.6112530898276706f, -0.8377078655249136f, -0.7901486207949863f, -0.2692727459704829f, -0.3827276946538855f, -0.22924222653091453f, -0.20719098826199578f,
			1807.2369467609647f, -1.2f, -1.2f, -0.7f, -0.7f, -0.7f, -0.4f, -0.5f,
		},
		new[]
		{
			2198.0505560163806f, -0.9626962302074469f, -0.7619425302666678f, -0.6551140670773546f,
			764.3655248643529f, -0.9263020088836694f, -0.9675229603596517f, -0.27845290869168116f,
			527.1075735875422f, -1.4594385811273853f, -1.4500820940978716f, -1.5843722511996203f,
		},
		Array.Empty<float>(),
		new[]
		{
			23966.16652984486f, -1.025f, -0.78f, -0.65012f, -0.19041574084286472f, -0.20819395464f, -0.421064f, -0.3273384553584867f,
			8380.191483900904f, -0.3041958212306401f, -0.3633036457487539f, -0.3566037999011146f, -0.3443074455424403f, -0.3369959268351247f, -0.3018086652624211f, -0.2732168312535804f,
			4493.023780098477f, -1.2f, -1.2f, -0.8f, -0.7f, -0.7f, -0.4f, -0.5f,
		},
		new[]
		{
			15358.898049332398f, -1.025f, -0.78f, -0.65012f, -0.19041574084286472f, -0.20819395464f, -0.421064f, -0.3273384553584867f,
			5597.360516150653f, -0.3041958212306401f, -0.3633036457487539f, -0.3566037999011146f, -0.3443074455424403f, -0.3369959268351247f, -0.3018086652624211f, -0.2732168312535804f,
			2919.9616189600115f, -1.2f, -1.2f, -0.8f, -0.7f, -0.7f, -0.4f, -0.5f,
		},
		new[]
		{
			47932.33305968972f, -1.025f, -0.78f, -0.65012f, -0.19041574084286472f, -0.20819395464f, -0.421064f, -0.3273384553584867f,
			16760.38296780181f, -0.3041958212306401f, -0.3633036457487539f, -0.3566037999011146f, -0.3443074455424403f, -0.3369959268351247f, -0.3018086652624211f, -0.2732168312535804f,
			8986.047560196954f, -1.2f, -1.2f, -0.8f, -0.7f, -0.7f, -0.4f, -0.5f,
		},
		new[]
		{
			30717.796098664796f, -1.025f, -0.78f, -0.65012f, -0.19041574084286472f, -0.20819395464f, -0.421064f, -0.3273384553584867f,
			11194.721032301306f, -0.3041958212306401f, -0.3633036457487539f, -0.3566037999011146f, -0.3443074455424403f, -0.3369959268351247f, -0.3018086652624211f, -0.2732168312535804f,
			5839.923237920023f, -1.2f, -1.2f, -0.8f, -0.7f, -0.7f, -0.4f, -0.5f,
		},
		new[]
		{
			95864.66611937944f, -1.025f, -0.78f, -0.65012f, -0.19041574084286472f, -0.20819395464f, -0.421064f, -0.3273384553584867f,
			33520.76593560362f, -0.3041958212306401f, -0.3633036457487539f, -0.3566037999011146f, -0.3443074455424403f, -0.3369959268351247f, -0.3018086652624211f, -0.2732168312535804f,
			17972.095120393908f, -1.2f, -1.2f, -0.8f, -0.7f, -0.7f, -0.4f, -0.5f,
		},
		new[]
		{
			61435.59219732959f, -1.025f, -0.78f, -0.65012f, -0.19041574084286472f, -0.20819395464f, -0.421064f, -0.3273384553584867f,
			22389.442064602612f, -0.3041958212306401f, -0.3633036457487539f, -0.3566037999011146f, -0.3443074455424403f, -0.3369959268351247f, -0.3018086652624211f, -0.2732168312535804f,
			11679.846475840046f, -1.2f, -1.2f, -0.8f, -0.7f, -0.7f, -0.4f, -0.5f,
		},
	};

	/// <summary>The frequencies of the AFV coefficients; 0 for those that have weights of their own.</summary>
	private static readonly double[] AfvFrequencies =
	{
		0, 0, 0.8517778890324296, 5.37778436506804,
		0, 0, 4.734747904497923, 5.449245381693219,
		1.6598270267479331, 4, 7.275749096817861, 10.423227632456525,
		2.662932286148962, 7.630657783650829, 8.962388608184032, 12.97166202570235,
	};

	private static readonly float[]?[] Defaults = new float[]?[Count];

	private readonly float[]?[] tables = new float[]?[Count];

	private enum Mode
	{
		Default = 0,
		Identity = 1,
		Dct2 = 2,
		Dct4 = 3,
		Dct4X8 = 4,
		Afv = 5,
		Dct = 6,
		Raw = 7,
	}

	/// <summary>Reads the tables of a frame.</summary>
	/// <param name="reader">The reader.</param>
	/// <param name="globalTree">The tree of the frame for modular images.</param>
	/// <param name="firstStream">The modular stream of the first table.</param>
	/// <returns>The tables.</returns>
	public static JxlQuantTables Read(JxlBitReader reader, JxlModularTree? globalTree, int firstStream)
	{
		JxlQuantTables result = new();
		if (reader.ReadBool())
		{
			return result;
		}

		for (int i = 0; i < Count; i++)
		{
			Mode mode = (Mode)reader.ReadBits(3);
			if (mode is not (Mode.Default or Mode.Dct or Mode.Raw) && ShortSides[i] * LongSides[i] != 1)
			{
				throw Invalid();
			}

			result.tables[i] = ReadTable(reader, mode, i, globalTree, firstStream + i);
		}

		return result;
	}

	/// <summary>Returns a table.</summary>
	/// <param name="index">The index of the table.</param>
	/// <returns>The factors of the coefficients of X, Y and B, one after the other.</returns>
	public float[] Get(int index) => this.tables[index] ?? (Defaults[index] ??= CreateDefault(index));

	private static InvalidDataException Invalid() => new("A quantization table of a JPEG XL frame is invalid.");

	private static float[] CreateDefault(int index) => (Mode)index switch
	{
		// The first tables are in another order than the modes.
		(Mode)1 => Invert(CreateIdentity(DefaultIdentity)),
		(Mode)2 => Invert(CreateDct2(DefaultDct2)),
		(Mode)3 => Invert(CreateDct4(DefaultBands[index], new float[] { 1, 1, 1, 1, 1, 1 })),
		(Mode)9 => Invert(CreateDct4X8(DefaultBands[index], new float[] { 1, 1, 1 })),
		(Mode)10 => Invert(CreateAfv(DefaultAfv, DefaultBands[9], DefaultBands[3])),
		_ => Invert(CreateWeights(ShortSides[index] * 8, LongSides[index] * 8, DefaultBands[index])),
	};

	private static float[]? ReadTable(JxlBitReader reader, Mode mode, int index, JxlModularTree? globalTree, int stream)
	{
		switch (mode)
		{
			case Mode.Default:
				return null;
			case Mode.Identity:
				return Invert(CreateIdentity(ReadWeights(reader, 9, 64)));
			case Mode.Dct2:
				return Invert(CreateDct2(ReadWeights(reader, 18, 64)));
			case Mode.Dct4:
				float[] multipliers = ReadWeights(reader, 6, 1);
				return Invert(CreateDct4(ReadBands(reader), multipliers));
			case Mode.Dct4X8:
				multipliers = ReadWeights(reader, 3, 1);
				return Invert(CreateDct4X8(ReadBands(reader), multipliers));
			case Mode.Afv:
				float[] weights = new float[27];
				for (int i = 0; i < weights.Length; i++)
				{
					weights[i] = reader.ReadF16() * (i % 9 < 6 ? 64 : 1);
				}

				float[] bands4X8 = ReadBands(reader);
				return Invert(CreateAfv(weights, bands4X8, ReadBands(reader)));
			case Mode.Dct:
				return Invert(CreateWeights(ShortSides[index] * 8, LongSides[index] * 8, ReadBands(reader)));
			default:
				return ReadRaw(reader, index, globalTree, stream);
		}
	}

	private static float[] ReadWeights(JxlBitReader reader, int count, float scale)
	{
		float[] weights = new float[count];
		for (int i = 0; i < count; i++)
		{
			float weight = reader.ReadF16();
			if (!(Math.Abs(weight) >= Minimum))
			{
				throw Invalid();
			}

			weights[i] = weight * scale;
		}

		return weights;
	}

	private static float[] ReadBands(JxlBitReader reader)
	{
		int count = (int)reader.ReadBits(4) + 1;
		float[] bands = new float[count * 3];
		for (int i = 0; i < bands.Length; i++)
		{
			bands[i] = reader.ReadF16();
			if (i % count == 0)
			{
				if (!(bands[i] >= Minimum))
				{
					throw Invalid();
				}

				bands[i] *= 64;
			}
		}

		return bands;
	}

	private static float[] ReadRaw(JxlBitReader reader, int index, JxlModularTree? globalTree, int stream)
	{
		float denominator = reader.ReadF16();
		if (!(denominator >= Minimum))
		{
			throw Invalid();
		}

		int width = ShortSides[index] * 8;
		int height = LongSides[index] * 8;
		JxlModularImage image = new(8, new JxlChannel(width, height), new JxlChannel(width, height), new JxlChannel(width, height));
		image.Read(reader, stream, globalTree);
		int size = width * height;
		float[] weights = new float[size * 3];
		for (int c = 0; c < 3; c++)
		{
			int[] samples = image.Channels[c].Samples;
			for (int i = 0; i < size; i++)
			{
				if (samples[i] <= 0)
				{
					throw Invalid();
				}

				weights[(c * size) + i] = 1f / (denominator * samples[i]);
			}
		}

		return Invert(weights);
	}

	private static float[] Invert(float[] weights)
	{
		for (int i = 0; i < weights.Length; i++)
		{
			if (!(weights[i] >= Minimum && weights[i] < 1f / Minimum))
			{
				throw Invalid();
			}

			weights[i] = 1f / weights[i];
		}

		return weights;
	}

	private static double[] AccumulateBands(float[] bands, int start, int count)
	{
		double[] result = new double[count];
		result[0] = bands[start];
		for (int i = 0; i < count; i++)
		{
			if (i > 0)
			{
				double step = bands[start + i];
				result[i] = result[i - 1] * (step > 0 ? 1 + step : 1 / (1 - step));
			}

			if (!(result[i] >= Minimum))
			{
				throw Invalid();
			}
		}

		return result;
	}

	private static double Interpolate(double[] bands, double position)
	{
		int index = Math.Min((int)position, bands.Length - 2);
		return bands[index] * Math.Pow(bands[index + 1] / bands[index], position - index);
	}

	/// <summary>Returns the weights of X, Y and B, which depend on the distance of the coefficients to the first one.</summary>
	private static float[] CreateWeights(int rows, int columns, float[] parameters)
	{
		int size = rows * columns;
		int count = parameters.Length / 3;
		float[] weights = new float[size * 3];
		double scale = (count - 1) / (Math.Sqrt(2) + 1e-6);
		for (int c = 0; c < 3; c++)
		{
			double[] bands = AccumulateBands(parameters, c * count, count);
			for (int y = 0; y < rows; y++)
			{
				double dy = y * scale / (rows - 1);
				for (int x = 0; x < columns; x++)
				{
					double dx = x * scale / (columns - 1);
					weights[(c * size) + (y * columns) + x] = (float)(count == 1 ? bands[0] : Interpolate(bands, Math.Sqrt((dx * dx) + (dy * dy))));
				}
			}
		}

		return weights;
	}

	private static float[] CreateIdentity(float[] parameters)
	{
		float[] weights = new float[192];
		for (int c = 0; c < 3; c++)
		{
			int start = c * 64;
			weights.AsSpan(start, 64).Fill(parameters[c * 3]);
			weights[start + 1] = parameters[(c * 3) + 1];
			weights[start + 8] = parameters[(c * 3) + 1];
			weights[start + 9] = parameters[(c * 3) + 2];
		}

		return weights;
	}

	private static float[] CreateDct2(float[] parameters)
	{
		float[] weights = new float[192];
		for (int i = 0; i < weights.Length; i++)
		{
			int x = i & 7;
			int y = (i >> 3) & 7;
			int level = Math.Max(x, y) switch { 0 or 1 => 0, 2 or 3 => 2, _ => 4 };
			int half = 1 << (level / 2);
			weights[i] = parameters[(i / 64 * 6) + level + (x >= half && y >= half ? 1 : 0)];
		}

		return weights;
	}

	private static float[] CreateDct4(float[] bands, float[] multipliers)
	{
		float[] small = CreateWeights(4, 4, bands);
		float[] weights = new float[192];
		for (int c = 0; c < 3; c++)
		{
			int start = c * 64;
			for (int i = 0; i < 64; i++)
			{
				weights[start + i] = small[(c * 16) + (i / 16 * 4) + ((i & 7) / 2)];
			}

			weights[start + 1] /= multipliers[c * 2];
			weights[start + 8] /= multipliers[c * 2];
			weights[start + 9] /= multipliers[(c * 2) + 1];
		}

		return weights;
	}

	private static float[] CreateDct4X8(float[] bands, float[] multipliers)
	{
		float[] small = CreateWeights(4, 8, bands);
		float[] weights = new float[192];
		for (int c = 0; c < 3; c++)
		{
			int start = c * 64;
			for (int i = 0; i < 64; i++)
			{
				weights[start + i] = small[(c * 32) + (i / 16 * 8) + (i & 7)];
			}

			weights[start + 8] /= multipliers[c];
		}

		return weights;
	}

	private static float[] CreateAfv(float[] parameters, float[] bands4X8, float[] bands4X4)
	{
		float[] weights4X8 = CreateWeights(4, 8, bands4X8);
		float[] weights4X4 = CreateWeights(4, 4, bands4X4);
		double low = AfvFrequencies[2];
		double range = AfvFrequencies[15] - low + 1e-6;
		float[] weights = new float[192];
		for (int c = 0; c < 3; c++)
		{
			int start = c * 64;
			double[] bands = AccumulateBands(parameters, (c * 9) + 5, 4);
			for (int y = 0; y < 4; y++)
			{
				for (int x = 0; x < 4; x++)
				{
					int target = start + (y * 16) + (x * 2);
					int index = (y * 4) + x;
					weights[target] = AfvFrequencies[index] == 0 ? 1 : (float)Interpolate(bands, (AfvFrequencies[index] - low) * 3 / range);
					weights[target + 1] = weights4X4[(c * 16) + index];
				}

				weights4X8.AsSpan((c * 32) + (y * 8), 8).CopyTo(weights.AsSpan(start + (y * 16) + 8));
			}

			weights[start + 8] = parameters[c * 9];
			weights[start + 1] = parameters[(c * 9) + 1];
			weights[start + 16] = parameters[(c * 9) + 2];
			weights[start + 2] = parameters[(c * 9) + 3];
			weights[start + 18] = parameters[(c * 9) + 4];
		}

		return weights;
	}
}
