// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.Drawing.Engine.Pixels;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>
/// Converts the colors of frames that are stored as XYB or YCbCr to the color encoding of the image. XYB images with an
/// ICC profile are converted to sRGB, because XYB doesn't depend on the profile.
/// </summary>
internal sealed unsafe class JxlColorConverter
{
	private const int ReferenceIntensity = 255;

	private static readonly double[] SrgbLuminances = { 0.2126, 0.7152, 0.0722 };

	private readonly float[] matrix = new float[9];
	private readonly float[] biases;
	private readonly float[] biasRoots = new float[3];
	private readonly float intensityTarget;
	private readonly float[] luminances;
	private readonly int transfer;
	private readonly float gamma;

	/// <summary>Creates a converter.</summary>
	/// <param name="image">The image headers.</param>
	public JxlColorConverter(JxlImageHeader image)
	{
		JxlColorEncoding encoding = image.ColorEncoding;
		this.IsSrgb = image.IsXyb && (encoding.HasIccProfile || encoding.ColorSpace == JxlColorSpace.Xyb);
		this.transfer = this.IsSrgb ? JxlColorEncoding.TransferSrgb : encoding.TransferFunction;
		this.gamma = this.transfer == JxlColorEncoding.TransferDci ? 1f / 2.6f : (float)encoding.Gamma;
		this.intensityTarget = image.IntensityTarget;
		this.biases = image.OpsinBiases;
		for (int i = 0; i < 3; i++)
		{
			this.biasRoots[i] = (float)(Math.Sign(this.biases[i]) * Math.Pow(Math.Abs(this.biases[i]), 1.0 / 3));
		}

		double[] luminance = SrgbLuminances;
		double[] inverse = Array.ConvertAll(image.OpsinInverseMatrix, v => (double)v);
		if (encoding.IsGray)
		{
			double[] gray = new double[9];
			for (int i = 0; i < 9; i++)
			{
				gray[i] = SrgbLuminances[i % 3];
			}

			inverse = Multiply(gray, inverse);
		}
		else if (!this.IsSrgb && encoding.ColorSpace == JxlColorSpace.Rgb && !encoding.HasIccProfile
			&& (encoding.Primaries != JxlColorEncoding.Srgb || encoding.WhitePoint != JxlColorEncoding.Srgb))
		{
			double[] toXyz = ToXyz(encoding);
			luminance = new[] { toXyz[3], toXyz[4], toXyz[5] };
			JxlColorEncoding srgb = new();
			double[] fromSrgb = Multiply(AdaptToD50(srgb.White), ToXyz(srgb));
			inverse = Multiply(Multiply(Invert(Multiply(AdaptToD50(encoding.White), toXyz)), fromSrgb), inverse);
		}

		this.luminances = Array.ConvertAll(luminance, v => (float)v);
		for (int i = 0; i < 9; i++)
		{
			this.matrix[i] = (float)(inverse[i] * (ReferenceIntensity / (double)this.intensityTarget));
		}
	}

	/// <summary>Gets a value indicating whether the colors are converted to sRGB, not to the color encoding of the image.</summary>
	public bool IsSrgb { get; }

	/// <summary>Converts the color planes of a frame to the color encoding of the image.</summary>
	/// <param name="planes">The planes; the first three are changed.</param>
	/// <param name="transform">How the colors are stored.</param>
	public void Convert(JxlPlane[] planes, JxlColorTransform transform)
	{
		if (transform == JxlColorTransform.None)
		{
			return;
		}

		ParallelRows.For(0, planes[0].Height, planes[0].Width * 8L, y =>
		{
			fixed (float* red = planes[0].Samples, green = planes[1].Samples, blue = planes[2].Samples)
			{
				float* r = red + planes[0].Start(y);
				float* g = green + planes[1].Start(y);
				float* b = blue + planes[2].Start(y);
				if (transform == JxlColorTransform.YCbCr)
				{
					ConvertYCbCr(r, g, b, planes[0].Width);
				}
				else
				{
					this.ConvertXyb(r, g, b, planes[0].Width);
				}
			}
		});
	}

	private static void ConvertYCbCr(float* cb, float* luma, float* cr, int width)
	{
		for (int x = 0; x < width; x += Vector<float>.Count)
		{
			Vector<float> y = JxlPlane.Load(luma + x) + new Vector<float>(128f / 255);
			Vector<float> blue = JxlPlane.Load(cb + x);
			Vector<float> red = JxlPlane.Load(cr + x);
			JxlPlane.Store(cb + x, y + (red * 1.402f));
			JxlPlane.Store(luma + x, y - (blue * (0.114f * 1.772f / 0.587f)) - (red * (0.299f * 1.402f / 0.587f)));
			JxlPlane.Store(cr + x, y + (blue * 1.772f));
		}
	}

	private static double[] Multiply(double[] a, double[] b)
	{
		double[] result = new double[9];
		for (int i = 0; i < 9; i++)
		{
			for (int k = 0; k < 3; k++)
			{
				result[i] += a[(i / 3 * 3) + k] * b[(k * 3) + (i % 3)];
			}
		}

		return result;
	}

	private static double[] Transform(double[] m, double x, double y, double z) => new[]
	{
		(m[0] * x) + (m[1] * y) + (m[2] * z),
		(m[3] * x) + (m[4] * y) + (m[5] * z),
		(m[6] * x) + (m[7] * y) + (m[8] * z),
	};

	private static double[] Diagonal(double x, double y, double z) => new[] { x, 0, 0, 0, y, 0, 0, 0, z };

	private static double[] Invert(double[] m)
	{
		double[] result =
		{
			(m[4] * m[8]) - (m[5] * m[7]), (m[2] * m[7]) - (m[1] * m[8]), (m[1] * m[5]) - (m[2] * m[4]),
			(m[5] * m[6]) - (m[3] * m[8]), (m[0] * m[8]) - (m[2] * m[6]), (m[2] * m[3]) - (m[0] * m[5]),
			(m[3] * m[7]) - (m[4] * m[6]), (m[1] * m[6]) - (m[0] * m[7]), (m[0] * m[4]) - (m[1] * m[3]),
		};
		double determinant = (m[0] * result[0]) + (m[1] * result[3]) + (m[2] * result[6]);
		if (Math.Abs(determinant) < 1e-10)
		{
			throw new InvalidDataException("The JPEG XL primaries are invalid.");
		}

		return Array.ConvertAll(result, v => v / determinant);
	}

	private static double[] WhiteXyz((double X, double Y) white) => white.X is >= 0 and <= 1 && white.Y is > 0 and <= 1
		? new[] { white.X / white.Y, 1, (1 - white.X - white.Y) / white.Y }
		: throw new InvalidDataException("The JPEG XL white point is invalid.");

	/// <summary>Returns the matrix from linear values of a color encoding to XYZ with its white point.</summary>
	private static double[] ToXyz(JxlColorEncoding encoding)
	{
		double[] primaries = new double[9];
		for (int i = 0; i < 3; i++)
		{
			(double x, double y) = encoding.PrimaryChromaticities[i];
			primaries[i] = x;
			primaries[3 + i] = y;
			primaries[6 + i] = 1 - x - y;
		}

		double[] white = WhiteXyz(encoding.White);
		double[] scale = Transform(Invert(primaries), white[0], white[1], white[2]);
		return Multiply(primaries, Diagonal(scale[0], scale[1], scale[2]));
	}

	/// <summary>Returns the matrix that adapts XYZ from a white point to D50.</summary>
	private static double[] AdaptToD50((double X, double Y) whitePoint)
	{
		double[] bradford = { 0.8951, 0.2664, -0.1614, -0.7502, 1.7135, 0.0367, 0.0389, -0.0685, 1.0296 };
		double[] white = WhiteXyz(whitePoint);
		double[] from = Transform(bradford, white[0], white[1], white[2]);
		double[] to = Transform(bradford, 0.96422, 1, 0.82521);
		return from[0] != 0 && from[1] != 0 && from[2] != 0
			? Multiply(Invert(bradford), Multiply(Diagonal(to[0] / from[0], to[1] / from[1], to[2] / from[2]), bradford))
			: throw new InvalidDataException("The JPEG XL white point is invalid.");
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector<float> Polynomial(Vector<float> x, float c0, float c1, float c2, float c3, float c4) =>
		(((((((x * c4) + new Vector<float>(c3)) * x) + new Vector<float>(c2)) * x) + new Vector<float>(c1)) * x) + new Vector<float>(c0);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector<float> CopySign(Vector<float> magnitude, Vector<float> sign) =>
		Vector.ConditionalSelect(Vector.LessThan(sign, Vector<float>.Zero), -magnitude, magnitude);

	/// <summary>Returns powers of positive numbers, with a relative error of about 3e-5.</summary>
	private static Vector<float> Pow(Vector<float> value, float exponent)
	{
		// The logarithm: the exponent of the number, chosen so that the rest is between 2/3 and 4/3, and a rational function.
		Vector<int> bits = Vector.AsVectorInt32(value);
		Vector<int> power = (bits - new Vector<int>(0x3F2AAAAB)) & new Vector<int>(unchecked((int)0xFF800000));
		Vector<float> x = Vector.AsVectorSingle(bits - power) - Vector<float>.One;
		Vector<float> logarithm = ((((x * 7.4245873327820566e-01f) + new Vector<float>(1.4287160470083755f)) * x) + new Vector<float>(-1.8503833400518310e-06f))
			/ ((((x * 1.7409343003366853e-01f) + new Vector<float>(1.0096718572241148f)) * x) + new Vector<float>(9.9032814277590719e-01f));
		x = (logarithm + (Vector.ConvertToSingle(power) * (1f / (1 << 23)))) * exponent;

		Vector<int> whole = Vector.ConvertToInt32(x);
		// Not whole += GreaterThan(...): Mono's ahead-of-time compiler (the browser) makes invalid LLVM code of a comparison of floats added to integers.
		whole = Vector.ConditionalSelect(Vector.GreaterThan(Vector.ConvertToSingle(whole), x), whole - Vector<int>.One, whole);
		Vector<float> scale = Vector.AsVectorSingle((whole + new Vector<int>(127)) * (1 << 23));
		x -= Vector.ConvertToSingle(whole);
		Vector<float> numerator = ((((x + new Vector<float>(1.01749063e+01f)) * x) + new Vector<float>(4.88687798e+01f)) * x) + new Vector<float>(9.85506591e+01f);
		Vector<float> denominator = ((((x * 2.10242958e-01f) - new Vector<float>(2.22328856e-02f)) * x) - new Vector<float>(1.94414990e+01f)) * x;
		return numerator * scale / (denominator + new Vector<float>(9.85506633e+01f));
	}

	private static void EncodeSrgb(float* row, int width)
	{
		for (int x = 0; x < width; x += Vector<float>.Count)
		{
			Vector<float> linear = JxlPlane.Load(row + x);
			Vector<float> size = Vector.Abs(linear);
			Vector<float> root = Vector.SquareRoot(size);
			Vector<float> curve = Polynomial(root, -5.135152395e-04f, 5.287254571e-03f, 3.903842876e-01f, 1.474205315e+00f, 7.352629620e-01f)
				/ Polynomial(root, 1.004519624e-02f, 3.036675394e-01f, 1.340816930e+00f, 9.258482155e-01f, 2.424867759e-02f);
			Vector<float> encoded = Vector.ConditionalSelect(Vector.GreaterThan(size, new Vector<float>(0.0031308f)), curve, size * 12.92f);
			JxlPlane.Store(row + x, CopySign(encoded, linear));
		}
	}

	private static void EncodePq(float* row, int width, float scale)
	{
		for (int x = 0; x < width; x += Vector<float>.Count)
		{
			Vector<float> linear = JxlPlane.Load(row + x);
			Vector<float> size = Vector.Abs(linear) * scale;
			Vector<float> root = Vector.SquareRoot(Vector.SquareRoot(size));
			Vector<float> low = Polynomial(root, 9.863406e-06f, 3.881234e-01f, 1.352821e+02f, 6.889862e+04f, -2.864824e+05f)
				/ Polynomial(root, 3.371868e+01f, 1.477719e+03f, 1.608477e+04f, -4.389884e+04f, -2.072546e+05f);
			Vector<float> high = Polynomial(root, 1.351392e-02f, -1.095778e+00f, 5.522776e+01f, 1.492516e+02f, 4.838434e+01f)
				/ Polynomial(root, 1.012416e+00f, 2.016708e+01f, 9.263710e+01f, 1.120607e+02f, 2.590418e+01f);
			JxlPlane.Store(row + x, CopySign(Vector.ConditionalSelect(Vector.LessThan(size, new Vector<float>(1.2e-4f)), low, high), linear));
		}
	}

	private static float EncodeHlg(float linear)
	{
		const float A = 0.17883277f;
		float size = Math.Abs(linear);
		float encoded = size <= 1f / 12 ? MathF.Sqrt(3 * size) : (A * (float)Math.Log((12 * size) - (1 - (4 * A)))) + 0.5599107295f;
		return linear < 0 ? -encoded : encoded;
	}

	private void ConvertXyb(float* xr, float* yg, float* b, int width)
	{
		float[] m = this.matrix;
		Vector<float> rootL = new(this.biasRoots[0]);
		Vector<float> rootM = new(this.biasRoots[1]);
		Vector<float> rootS = new(this.biasRoots[2]);
		Vector<float> biasL = new(this.biases[0]);
		Vector<float> biasM = new(this.biases[1]);
		Vector<float> biasS = new(this.biases[2]);
		for (int x = 0; x < width; x += Vector<float>.Count)
		{
			Vector<float> first = JxlPlane.Load(xr + x);
			Vector<float> second = JxlPlane.Load(yg + x);
			Vector<float> l = second + first - rootL;
			Vector<float> mid = second - first - rootM;
			Vector<float> s = JxlPlane.Load(b + x) - rootS;
			l = (l * l * l) + biasL;
			mid = (mid * mid * mid) + biasM;
			s = (s * s * s) + biasS;
			JxlPlane.Store(xr + x, (l * m[0]) + (mid * m[1]) + (s * m[2]));
			JxlPlane.Store(yg + x, (l * m[3]) + (mid * m[4]) + (s * m[5]));
			JxlPlane.Store(b + x, (l * m[6]) + (mid * m[7]) + (s * m[8]));
		}

		if (this.transfer == JxlColorEncoding.TransferHlg)
		{
			this.RemoveHlgSystemGamma(xr, yg, b, width);
		}

		this.Encode(xr, width);
		this.Encode(yg, width);
		this.Encode(b, width);
	}

	/// <summary>Turns the light of the display into the light of the scene, which HLG encodes.</summary>
	private void RemoveHlgSystemGamma(float* r, float* g, float* b, int width)
	{
		float exponent = (float)((1 / 1.2 * Math.Pow(1.111, -Math.Log(this.intensityTarget / 1000.0, 2))) - 1);
		if (Math.Abs(exponent) <= 0.01f)
		{
			return;
		}

		for (int x = 0; x < width; x++)
		{
			float luminance = (this.luminances[0] * r[x]) + (this.luminances[1] * g[x]) + (this.luminances[2] * b[x]);
			float ratio = luminance > 0 ? Math.Min((float)Math.Pow(luminance, exponent), 1e9f) : 1f;
			r[x] *= ratio;
			g[x] *= ratio;
			b[x] *= ratio;
		}
	}

	private void Encode(float* row, int width)
	{
		switch (this.transfer)
		{
			case JxlColorEncoding.TransferLinear:
				break;
			case JxlColorEncoding.TransferSrgb:
				EncodeSrgb(row, width);
				break;
			case JxlColorEncoding.TransferPq:
				EncodePq(row, width, this.intensityTarget / 10000f);
				break;
			case JxlColorEncoding.TransferHlg:
				for (int x = 0; x < width; x++)
				{
					row[x] = EncodeHlg(row[x]);
				}

				break;
			case JxlColorEncoding.TransferBt709:
				for (int x = 0; x < width; x += Vector<float>.Count)
				{
					Vector<float> linear = JxlPlane.Load(row + x);
					Vector<float> curve = (Pow(Vector.Max(linear, new Vector<float>(0.01f)), 0.45f) * 1.099f) - new Vector<float>(0.099f);
					JxlPlane.Store(row + x, Vector.ConditionalSelect(Vector.LessThanOrEqual(linear, new Vector<float>(0.018f)), linear * 4.5f, curve));
				}

				break;
			default:
				for (int x = 0; x < width; x += Vector<float>.Count)
				{
					Vector<float> linear = JxlPlane.Load(row + x);
					Vector<float> min = new(1e-5f);
					JxlPlane.Store(row + x, Vector.ConditionalSelect(Vector.LessThanOrEqual(linear, min), Vector<float>.Zero, Pow(Vector.Max(linear, min), this.gamma)));
				}

				break;
		}
	}
}
