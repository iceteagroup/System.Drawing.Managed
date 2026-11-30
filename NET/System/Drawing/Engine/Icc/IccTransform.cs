// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Icc;

/// <summary>
/// A transform of 8-bit RGB or gray colors described by an ICC profile, or by CICP code points, to sRGB: the source
/// colors to the profile connection space (CIEXYZ, D50), then to linear sRGB (its primaries adapted to D50 with the
/// Bradford transform, as LittleCMS builds sRGB), then encoded with the sRGB curve and clipped.
/// </summary>
/// <remarks>
/// <para>
/// An ICC profile with an A2B0 table is converted through it (the perceptual intent, as LittleCMS and Chrome do by
/// default); a profile with a matrix and curves through them (colorimetric). Gray profiles map gray to equal R, G and B.
/// </para>
/// <para>
/// A matrix-and-curves transform is evaluated per pixel through tables (one per input channel, and one for the sRGB
/// curve). A lookup-table transform is sampled once on a 33 x 33 x 33 grid, which pixels interpolate tetrahedrally
/// (LittleCMS optimizes such transforms the same way).
/// </para>
/// </remarks>
internal sealed class IccTransform
{
	private const int CurveSize = 4096;
	private const int EncodeSize = 16384;

	/// <summary>CIEXYZ of the D50 illuminant of the profile connection space (as LittleCMS: cmsD50_XYZ).</summary>
	private static readonly double[] D50 = { 0.9642, 1.0, 0.8249 };

	/// <summary>The perceptual reference medium black of ICC.1 version 4 (as LittleCMS: PERCEPTUAL_BLACK).</summary>
	private static readonly double[] PerceptualBlack = { 0.00336, 0.0034731, 0.00287 };

	/// <summary>The sRGB curve as a table over linear [0, 1].</summary>
	private static readonly Lazy<byte[]> Encode = new(() =>
	{
		byte[] table = new byte[EncodeSize + 1];
		for (int i = 0; i <= EncodeSize; i++)
		{
			table[i] = (byte)Math.Round(EncodeSrgb((double)i / EncodeSize) * 255);
		}

		return table;
	});

	/// <summary>The sRGB (and BT.709) primaries and D65 white point.</summary>
	private static readonly double[] SrgbPrimaries = { 0.64, 0.33, 0.30, 0.60, 0.15, 0.06, 0.3127, 0.3290 };

	/// <summary>Linear sRGB from PCS XYZ (D50).</summary>
	private static readonly Lazy<double[]> SrgbFromXyz = new(() => Invert(RgbToXyzD50(0.64, 0.33, 0.30, 0.60, 0.15, 0.06, 0.3127, 0.3290)));

	private readonly bool gray;
	private readonly double[][]? inputs;
	private readonly double[]? matrix;
	private readonly double[]? offset;
	private readonly RgbLut? lut;

	private IccTransform(bool gray, double[][]? inputs, double[]? matrix, double[]? offset, RgbLut? lut)
	{
		this.offset = offset;
		this.gray = gray;
		this.inputs = inputs;
		this.matrix = matrix;
		this.lut = lut;
	}

	/// <summary>Gets the sRGB curve: encoded values to linear light.</summary>
	public static Func<double, double> DecodeSrgb { get; } = v => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);

	/// <summary>Gets a value indicating whether the transform takes gray (one channel) input.</summary>
	public bool IsGray => this.gray;

	/// <summary>Creates the transform of an ICC profile, or returns null when the profile cannot be used (CMYK, no transform).</summary>
	/// <param name="profile">The profile bytes.</param>
	/// <returns>The transform.</returns>
	/// <remarks>
	/// Black point compensation maps the black of the profile to the sRGB black, as LittleCMS does in a perceptual
	/// transform to its (version 4) sRGB profile: the black of a version 4 table profile is the perceptual reference
	/// black of ICC.1 (L* 3.1), the black of other profiles their device black.
	/// </remarks>
	public static IccTransform? FromIcc(ReadOnlySpan<byte> profile)
	{
		IccProfile icc = IccProfile.Parse(profile);
		bool isGray = icc.ColorSpace == "GRAY";
		if (!isGray && icc.ColorSpace != "RGB ")
		{
			return null;
		}

		int channels = isGray ? 1 : 3;
		bool matrixShaper = isGray ? icc.Curves is { Length: 1 } : icc.Colorants is not null && icc.Curves is { Length: 3 };
		Func<double[], double[]> toXyz;
		bool lut = icc.AToB0 is { } a2b && a2b.InputChannels == channels && a2b.OutputChannels == 3;
		if (lut)
		{
			IccLut table = icc.AToB0!;
			toXyz = device => ToXyz(icc.PcsIsLab, EvaluateLut(table, device, icc.PcsIsLab));
		}
		else if (matrixShaper && isGray)
		{
			IccCurve k = icc.Curves![0];
			toXyz = device =>
			{
				double v = k.Evaluate(device[0]);
				return icc.PcsIsLab ? LabToXyz(v * 100, 0, 0) : new[] { D50[0] * v, D50[1] * v, D50[2] * v };
			};
		}
		else if (matrixShaper)
		{
			IccCurve[] rgb = icc.Curves!;
			double[] colorants = icc.Colorants!;
			toXyz = device => Apply(colorants, new[] { rgb[0].Evaluate(device[0]), rgb[1].Evaluate(device[1]), rgb[2].Evaluate(device[2]) });
		}
		else
		{
			return null;
		}

		// The black point of the profile and the compensation (per XYZ channel: scale and offset).
		double[] black;
		if (icc.Version >= 4 && lut && !matrixShaper)
		{
			black = PerceptualBlack;
		}
		else
		{
			double[] xyz = toXyz(new double[channels]);
			black = XyzToL(xyz[1]) > 50 ? LabToXyz(50, 0, 0) : xyz;
		}

		double[] scale = new double[3], offset = new double[3];
		for (int c = 0; c < 3; c++)
		{
			scale[c] = D50[c] / (D50[c] - black[c]);
			offset[c] = -D50[c] * black[c] / (D50[c] - black[c]);
		}

		if (isGray)
		{
			double[] y = new double[256];
			for (int i = 0; i < 256; i++)
			{
				y[i] = (toXyz(new[] { i / 255.0 })[1] * scale[1]) + offset[1];
			}

			return new IccTransform(true, new[] { y }, null, null, null);
		}

		if (!lut)
		{
			IccCurve[] curves = icc.Curves!;
			double[] compensated = Multiply(new[] { scale[0], 0, 0, 0, scale[1], 0, 0, 0, scale[2] }, icc.Colorants!);
			return FromMatrix(curves[0].Evaluate, curves[1].Evaluate, curves[2].Evaluate, compensated, Apply(SrgbFromXyz.Value, offset));
		}

		double[] toSrgb = Multiply(SrgbFromXyz.Value, new[] { scale[0], 0, 0, 0, scale[1], 0, 0, 0, scale[2] });
		return new IccTransform(false, null, null, null, new RgbLut(icc.AToB0!, icc.PcsIsLab, toSrgb, Apply(SrgbFromXyz.Value, offset)));
	}

	/// <summary>
	/// Creates the transform of CICP code points (ITU-T H.273: color primaries and transfer characteristics), or returns
	/// null when the colors are sRGB already or the code points are not supported.
	/// </summary>
	/// <param name="primaries">The color primaries.</param>
	/// <param name="transfer">The transfer characteristics.</param>
	/// <returns>The transform.</returns>
	public static IccTransform? FromCicp(int primaries, int transfer)
	{
		double[]? xy = primaries switch
		{
			1 or 2 => null,
			5 => new[] { 0.64, 0.33, 0.29, 0.60, 0.15, 0.06, 0.3127, 0.3290 },
			6 or 7 => new[] { 0.630, 0.340, 0.310, 0.595, 0.155, 0.070, 0.3127, 0.3290 },
			9 => new[] { 0.708, 0.292, 0.170, 0.797, 0.131, 0.046, 0.3127, 0.3290 },
			11 => new[] { 0.680, 0.320, 0.265, 0.690, 0.150, 0.060, 0.314, 0.351 },
			12 => new[] { 0.680, 0.320, 0.265, 0.690, 0.150, 0.060, 0.3127, 0.3290 },
			_ => Array.Empty<double>(),
		};
		Func<double, double>? curve = transfer switch
		{
			2 or 13 => null,
			1 or 6 or 14 or 15 => v => v < 0.081 ? v / 4.5 : Math.Pow((v + 0.099) / 1.099, 1 / 0.45),
			4 => v => Math.Pow(v, 2.2),
			5 => v => Math.Pow(v, 2.8),
			8 => v => v,
			16 => Pq,
			18 => Hlg,
			_ => v => v,
		};
		if (xy is { Length: 0 } || (transfer is not (1 or 2 or 4 or 5 or 6 or 8 or 13 or 14 or 15 or 16 or 18)))
		{
			return null;
		}

		if (xy is null && curve is null)
		{
			return null;
		}

		return FromPrimaries(xy ?? SrgbPrimaries, curve ?? DecodeSrgb);
	}

	/// <summary>
	/// Creates the transform of RGB colors given by their primaries and white point (CIE xy: red, green, blue, white)
	/// and a curve from the encoded values to linear light (the same for the three channels).
	/// </summary>
	/// <param name="xy">The chromaticities: red x, y, green x, y, blue x, y, white x, y.</param>
	/// <param name="toLinear">The curve.</param>
	/// <returns>The transform.</returns>
	public static IccTransform FromPrimaries(double[] xy, Func<double, double> toLinear)
		=> FromMatrix(toLinear, toLinear, toLinear, RgbToXyzD50(xy[0], xy[1], xy[2], xy[3], xy[4], xy[5], xy[6], xy[7]), new double[3]);

	/// <summary>Converts the colors of a buffer in place.</summary>
	/// <param name="pixels">The pixels: 24 and 32 bpp layouts and palettes are converted, other layouts left as they are.</param>
	/// <returns><see langword="true"/> when the layout was converted.</returns>
	/// <remarks>Alpha is kept (premultiplied colors are converted unpremultiplied); a gray transform converts gray colors only.</remarks>
	public bool Apply(PixelBuffer pixels)
	{
		if (pixels.Palette is { } palette && PixelLayoutInfo.IsIndexed(pixels.Layout))
		{
			for (int i = 0; i < palette.Length; i++)
			{
				uint c = palette[i];
				(byte r, byte g, byte b) = this.Convert((byte)(c >> 16), (byte)(c >> 8), (byte)c);
				palette[i] = (c & 0xFF000000) | ((uint)r << 16) | ((uint)g << 8) | b;
			}

			return true;
		}

		int bytes = pixels.Layout switch
		{
			PixelLayout.Format24bppRgb => 3,
			PixelLayout.Format32bppRgb or PixelLayout.Format32bppArgb or PixelLayout.Format32bppPArgb => 4,
			_ => 0,
		};
		if (bytes == 0)
		{
			return false;
		}

		bool premultiplied = pixels.Layout == PixelLayout.Format32bppPArgb;
		for (int y = 0; y < pixels.Height; y++)
		{
			Span<byte> row = pixels.Row(y);
			if (premultiplied)
			{
				for (int x = 0, at = 0; x < pixels.Width; x++, at += 4)
				{
					int a = row[at + 3];
					if (a == 0)
					{
						continue;
					}

					(byte r, byte g, byte b) = this.Convert(Unpremultiply(row[at + 2], a), Unpremultiply(row[at + 1], a), Unpremultiply(row[at], a));
					row[at] = (byte)(((b * a) + 127) / 255);
					row[at + 1] = (byte)(((g * a) + 127) / 255);
					row[at + 2] = (byte)(((r * a) + 127) / 255);
				}
			}
			else if (this.gray)
			{
				for (int x = 0, at = 0; x < pixels.Width; x++, at += bytes)
				{
					byte v = row[at];
					if (row[at + 1] == v && row[at + 2] == v)
					{
						(byte k, _, _) = this.Transform(v, v, v);
						row[at] = row[at + 1] = row[at + 2] = k;
					}
				}
			}
			else
			{
				this.TransformBgr(row, pixels.Width, bytes);
			}
		}

		return true;

		static byte Unpremultiply(byte c, int a) => (byte)Math.Min(255, ((c * 255) + (a / 2)) / a);
	}

	/// <summary>Transforms pixels in place: B, G, R bytes at a stride of <paramref name="bytesPerPixel"/> (3 or 4; alpha untouched).</summary>
	/// <param name="pixels">The row.</param>
	/// <param name="count">The number of pixels.</param>
	/// <param name="bytesPerPixel">3 or 4.</param>
	public void TransformBgr(Span<byte> pixels, int count, int bytesPerPixel)
	{
		if (this.matrix is { } m && this.inputs is { Length: 3 } tables && this.offset is { } o)
		{
			// The matrix path inline (the common case: most embedded profiles are matrix profiles).
			byte[] encode = Encode.Value;
			double[] tr = tables[0], tg = tables[1], tb = tables[2];
			for (int i = 0, at = 0; i < count; i++, at += bytesPerPixel)
			{
				double lr = tr[pixels[at + 2]], lg = tg[pixels[at + 1]], lb = tb[pixels[at]];
				pixels[at + 2] = encode[Index((m[0] * lr) + (m[1] * lg) + (m[2] * lb) + o[0])];
				pixels[at + 1] = encode[Index((m[3] * lr) + (m[4] * lg) + (m[5] * lb) + o[1])];
				pixels[at] = encode[Index((m[6] * lr) + (m[7] * lg) + (m[8] * lb) + o[2])];
			}

			return;
		}

		for (int i = 0, at = 0; i < count; i++, at += bytesPerPixel)
		{
			(byte r, byte g, byte b) = this.Transform(pixels[at + 2], pixels[at + 1], pixels[at]);
			pixels[at] = b;
			pixels[at + 1] = g;
			pixels[at + 2] = r;
		}
	}

	/// <summary>Transforms one color; a gray transform converts gray colors only.</summary>
	private (byte R, byte G, byte B) Convert(byte r, byte g, byte b)
		=> this.gray && (r != g || g != b) ? (r, g, b) : this.Transform(r, g, b);

	/// <summary>Transforms one color.</summary>
	/// <param name="r">The red (or gray) value.</param>
	/// <param name="g">The green value.</param>
	/// <param name="b">The blue value.</param>
	/// <returns>The sRGB color.</returns>
	public (byte R, byte G, byte B) Transform(byte r, byte g, byte b)
	{
		byte[] encode = Encode.Value;
		if (this.gray && this.inputs is { } grayTable)
		{
			// Gray profiles: the luminance as equal sRGB channels (the PCS white is the sRGB white).
			byte v = encode[Index(grayTable[0][r])];
			return (v, v, v);
		}

		if (this.matrix is { } m && this.inputs is { } tables && this.offset is { } o)
		{
			double lr = tables[0][r], lg = tables[1][g], lb = tables[2][b];
			return (
				encode[Index((m[0] * lr) + (m[1] * lg) + (m[2] * lb) + o[0])],
				encode[Index((m[3] * lr) + (m[4] * lg) + (m[5] * lb) + o[1])],
				encode[Index((m[6] * lr) + (m[7] * lg) + (m[8] * lb) + o[2])]);
		}

		return this.lut!.Transform(r, g, b);
	}

	/// <summary>The sRGB curve, clipped to [0, 1].</summary>
	private static double EncodeSrgb(double v) => Unit(EncodeExtended(v));

	/// <summary>The sRGB curve, extended by symmetry (not clipped).</summary>
	private static double EncodeExtended(double v)
	{
		double a = Math.Abs(v);
		double e = a <= 0.0031308 ? a * 12.92 : (1.055 * Math.Pow(a, 1 / 2.4)) - 0.055;
		return v < 0 ? -e : e;
	}

	/// <summary>The index of a linear value in the sRGB curve table (NaN, from a damaged profile, as 0).</summary>
	private static int Index(double linear) => linear > 0 ? (linear < 1 ? (int)((linear * EncodeSize) + 0.5) : EncodeSize) : 0;

	/// <summary>Clamps to [0, 1], NaN (from a damaged profile) to 0.</summary>
	private static double Unit(double v) => v > 0 ? (v < 1 ? v : 1) : 0;

	private static IccTransform FromMatrix(Func<double, double> r, Func<double, double> g, Func<double, double> b, double[] colorants, double[] offset)
	{
		double[][] tables = new double[3][];
		Func<double, double>[] curves = { r, g, b };
		for (int c = 0; c < 3; c++)
		{
			tables[c] = new double[256];
			for (int i = 0; i < 256; i++)
			{
				tables[c][i] = curves[c](i / 255.0);
			}
		}

		return new IccTransform(false, tables, Multiply(SrgbFromXyz.Value, colorants), offset, null);
	}

	/// <summary>
	/// The tetrahedron of a unit cube that holds a point: the offsets of its two middle corners (from the corner at the
	/// origin, given the strides of the three axes) and the weights of the four corners (origin, middle, middle, far).
	/// </summary>
	private static (int C1, int C2, double W0, double W1, double W2, double W3) Tetrahedron(double rx, double ry, double rz, int sx, int sy, int sz)
	{
		if (rx >= ry && ry >= rz)
		{
			return (sx, sx + sy, 1 - rx, rx - ry, ry - rz, rz);
		}

		if (rx >= rz && rz >= ry)
		{
			return (sx, sx + sz, 1 - rx, rx - rz, rz - ry, ry);
		}

		if (rz >= rx && rx >= ry)
		{
			return (sz, sx + sz, 1 - rz, rz - rx, rx - ry, ry);
		}

		if (ry >= rx && rx >= rz)
		{
			return (sy, sx + sy, 1 - ry, ry - rx, rx - rz, rz);
		}

		if (ry >= rz && rz >= rx)
		{
			return (sy, sy + sz, 1 - ry, ry - rz, rz - rx, rx);
		}

		return (sz, sy + sz, 1 - rz, rz - ry, ry - rx, rx);
	}

	/// <summary>Evaluates an A2B table: device values in [0, 1] to PCS XYZ or Lab (decoded).</summary>
	private static double[] EvaluateLut(IccLut lut, double[] input, bool lab)
	{
		double[] v = (double[])input.Clone();
		if (lut.InputCurves is { } a)
		{
			for (int i = 0; i < v.Length; i++)
			{
				v[i] = Unit(a[i].Evaluate(v[i]));
			}
		}

		if (lut.Clut is { } clut && lut.GridPoints is { } grid)
		{
			v = InterpolateClut(clut, grid, lut.OutputChannels, v);
		}

		if (lut.MiddleCurves is { } m)
		{
			for (int i = 0; i < v.Length; i++)
			{
				v[i] = Unit(m[i].Evaluate(Unit(v[i])));
			}
		}

		if (lut.Matrix is { } matrix)
		{
			double[] w = new double[3];
			for (int i = 0; i < 3; i++)
			{
				w[i] = Unit((matrix[i * 3] * v[0]) + (matrix[(i * 3) + 1] * v[1]) + (matrix[(i * 3) + 2] * v[2]) + matrix[9 + i]);
			}

			v = w;
		}

		if (lut.OutputCurves is { } bCurves)
		{
			for (int i = 0; i < v.Length; i++)
			{
				v[i] = Unit(bCurves[i].Evaluate(v[i]));
			}
		}

		// The PCS encodings: lut16Type uses the legacy 16-bit Lab encoding (L* 100 at 0xFF00), lut8Type and
		// lutAtoBType the version 4 one; XYZ is u1Fixed15 (1 at 0x8000 of 0xFFFF; 8-bit values scale as 16-bit ones).
		if (!lab)
		{
			const double scale = 65535.0 / 32768.0;
			return new[] { v[0] * scale, v[1] * scale, v[2] * scale };
		}

		return lut.Type == "mft2"
			? new[] { v[0] * 100 * 65535 / 65280, (v[1] * 65535 / 256) - 128, (v[2] * 65535 / 256) - 128 }
			: new[] { v[0] * 100, (v[1] * 255) - 128, (v[2] * 255) - 128 };
	}

	/// <summary>
	/// Interpolation of a CLUT (first input the slowest, output channel fastest): tetrahedral with three inputs, as
	/// LittleCMS interpolates, multilinear otherwise.
	/// </summary>
	private static double[] InterpolateClut(double[] clut, int[] grid, int outputs, double[] input)
	{
		int n = input.Length;
		int[] lo = new int[n];
		double[] frac = new double[n];
		int[] strides = new int[n];
		int stride = outputs;
		for (int i = n - 1; i >= 0; i--)
		{
			strides[i] = stride;
			stride *= grid[i];
			double p = Unit(input[i]) * (grid[i] - 1);
			lo[i] = Math.Min((int)p, grid[i] - 2);
			frac[i] = p - lo[i];
		}

		double[] result = new double[outputs];
		if (n == 3)
		{
			int base0 = (lo[0] * strides[0]) + (lo[1] * strides[1]) + (lo[2] * strides[2]);
			(int c1, int c2, double w0, double w1, double w2, double w3) = Tetrahedron(frac[0], frac[1], frac[2], strides[0], strides[1], strides[2]);
			int c3 = strides[0] + strides[1] + strides[2];
			for (int o = 0; o < outputs; o++)
			{
				result[o] = (w0 * clut[base0 + o]) + (w1 * clut[base0 + c1 + o]) + (w2 * clut[base0 + c2 + o]) + (w3 * clut[base0 + c3 + o]);
			}

			return result;
		}

		for (int corner = 0; corner < (1 << n); corner++)
		{
			double weight = 1;
			int at = 0;
			for (int i = 0; i < n; i++)
			{
				bool high = ((corner >> i) & 1) != 0;
				weight *= high ? frac[i] : 1 - frac[i];
				at += (lo[i] + (high ? 1 : 0)) * strides[i];
			}

			if (weight == 0)
			{
				continue;
			}

			for (int o = 0; o < outputs; o++)
			{
				result[o] += weight * clut[at + o];
			}
		}

		return result;
	}

	private static double[] ToXyz(bool lab, double[] pcs) => lab ? LabToXyz(pcs[0], pcs[1], pcs[2]) : pcs;

	/// <summary>L* of a luminance (D50 white: Y 1).</summary>
	private static double XyzToL(double y) => y > 216.0 / 24389 ? (116 * Math.Pow(y, 1.0 / 3)) - 16 : y * 24389 / 27;

	private static double[] LabToXyz(double l, double a, double b)
	{
		double fy = (l + 16) / 116, fx = fy + (a / 500), fz = fy - (b / 200);
		return new[] { D50[0] * F(fx), D50[1] * F(fy), D50[2] * F(fz) };

		static double F(double t) => t > 6.0 / 29 ? t * t * t : 3 * (6.0 / 29) * (6.0 / 29) * (t - (4.0 / 29));
	}

	/// <summary>The matrix of linear RGB to XYZ for primaries and a white point (xy), adapted to D50 with Bradford.</summary>
	private static double[] RgbToXyzD50(double rx, double ry, double gx, double gy, double bx, double by, double wx, double wy)
	{
		double[] primaries = { rx / ry, gx / gy, bx / by, 1, 1, 1, (1 - rx - ry) / ry, (1 - gx - gy) / gy, (1 - bx - by) / by };
		double[] white = { wx / wy, 1, (1 - wx - wy) / wy };
		double[] s = Apply(Invert(primaries), white);
		double[] m = new double[9];
		for (int row = 0; row < 3; row++)
		{
			for (int col = 0; col < 3; col++)
			{
				m[(row * 3) + col] = primaries[(row * 3) + col] * s[col];
			}
		}

		// Bradford adaptation from the white point to D50.
		double[] bradford = { 0.8951, 0.2664, -0.1614, -0.7502, 1.7135, 0.0367, 0.0389, -0.0685, 1.0296 };
		double[] cs = Apply(bradford, white), cd = Apply(bradford, D50);
		double[] scale = { cd[0] / cs[0], 0, 0, 0, cd[1] / cs[1], 0, 0, 0, cd[2] / cs[2] };
		double[] adapt = Multiply(Invert(bradford), Multiply(scale, bradford));
		return Multiply(adapt, m);
	}

	private static double[] Apply(double[] m, double[] v)
		=> new[] { (m[0] * v[0]) + (m[1] * v[1]) + (m[2] * v[2]), (m[3] * v[0]) + (m[4] * v[1]) + (m[5] * v[2]), (m[6] * v[0]) + (m[7] * v[1]) + (m[8] * v[2]) };

	private static double[] Multiply(double[] a, double[] b)
	{
		double[] r = new double[9];
		for (int i = 0; i < 3; i++)
		{
			for (int j = 0; j < 3; j++)
			{
				r[(i * 3) + j] = (a[i * 3] * b[j]) + (a[(i * 3) + 1] * b[3 + j]) + (a[(i * 3) + 2] * b[6 + j]);
			}
		}

		return r;
	}

	private static double[] Invert(double[] m)
	{
		double det = (m[0] * ((m[4] * m[8]) - (m[5] * m[7]))) - (m[1] * ((m[3] * m[8]) - (m[5] * m[6]))) + (m[2] * ((m[3] * m[7]) - (m[4] * m[6])));
		if (Math.Abs(det) < 1e-12)
		{
			throw new InvalidDataException("The color matrix cannot be inverted.");
		}

		return new[]
		{
			((m[4] * m[8]) - (m[5] * m[7])) / det, ((m[2] * m[7]) - (m[1] * m[8])) / det, ((m[1] * m[5]) - (m[2] * m[4])) / det,
			((m[5] * m[6]) - (m[3] * m[8])) / det, ((m[0] * m[8]) - (m[2] * m[6])) / det, ((m[2] * m[3]) - (m[0] * m[5])) / det,
			((m[3] * m[7]) - (m[4] * m[6])) / det, ((m[1] * m[6]) - (m[0] * m[7])) / det, ((m[0] * m[4]) - (m[1] * m[3])) / det,
		};
	}

	/// <summary>SMPTE ST 2084 (PQ) to linear, 1 at the SDR reference white of 203 cd/m² (ITU-R BT.2408); clipped later.</summary>
	private static double Pq(double v)
	{
		const double M1 = 2610.0 / 16384, M2 = 2523.0 / 4096 * 128, C1 = 3424.0 / 4096, C2 = 2413.0 / 4096 * 32, C3 = 2392.0 / 4096 * 32;
		double p = Math.Pow(Math.Max(v, 0), 1 / M2);
		double nits = 10000 * Math.Pow(Math.Max(p - C1, 0) / (C2 - (C3 * p)), 1 / M1);
		return nits / 203;
	}

	/// <summary>ARIB STD-B67 (HLG) to linear scene light, 1 at the HLG reference white (75% signal, ITU-R BT.2408); clipped later.</summary>
	private static double Hlg(double v)
	{
		static double Inverse(double e)
		{
			const double A = 0.17883277, B = 1 - (4 * A), C = 0.55991073;
			return e <= 0.5 ? e * e / 3 : (Math.Exp((e - C) / A) + B) / 12;
		}

		return Inverse(v) / Inverse(0.75);
	}

	/// <summary>
	/// An RGB A2B table evaluated per color without allocations: the A curves as tables of the 256 input values, the
	/// CLUT tetrahedrally, the M and B curves as tables of 4097 points (linearly interpolated, as LittleCMS evaluates
	/// curves at 16-bit precision) unless they are tables already, then the PCS to linear sRGB.
	/// </summary>
	private sealed class RgbLut
	{
		private readonly double[][] a;
		private readonly double[]? clut;
		private readonly int gx;
		private readonly int gy;
		private readonly int gz;
		private readonly int sx;
		private readonly int sy;
		private readonly IccCurve[]? m;
		private readonly double[][]? mTables;
		private readonly double[]? matrix;
		private readonly IccCurve[]? b;
		private readonly double[][]? bTables;
		private readonly string type;
		private readonly bool lab;
		private readonly double[] toSrgb;
		private readonly double[] offset;

		public RgbLut(IccLut lut, bool lab, double[] toSrgb, double[] offset)
		{
			this.type = lut.Type;
			this.lab = lab;
			this.toSrgb = toSrgb;
			this.offset = offset;
			this.a = new double[3][];
			for (int c = 0; c < 3; c++)
			{
				this.a[c] = new double[256];
				for (int i = 0; i < 256; i++)
				{
					this.a[c][i] = lut.InputCurves is { } curves ? Unit(curves[c].Evaluate(i / 255.0)) : i / 255.0;
				}
			}

			if (lut.Clut is { } clut && lut.GridPoints is { } grid)
			{
				this.clut = clut;
				(this.gx, this.gy, this.gz) = (grid[0], grid[1], grid[2]);
				this.sy = grid[2] * 3;
				this.sx = grid[1] * this.sy;
			}

			this.m = lut.MiddleCurves;
			this.mTables = Tabulate(lut.MiddleCurves);
			this.matrix = lut.Matrix;
			this.b = lut.OutputCurves;
			this.bTables = Tabulate(lut.OutputCurves);
		}

		public (byte R, byte G, byte B) Transform(byte r, byte g, byte b)
		{
			double v0 = this.a[0][r], v1 = this.a[1][g], v2 = this.a[2][b];
			if (this.clut is { } clut)
			{
				double fx = v0 * (this.gx - 1), fy = v1 * (this.gy - 1), fz = v2 * (this.gz - 1);
				int x0 = Math.Min((int)fx, this.gx - 2), y0 = Math.Min((int)fy, this.gy - 2), z0 = Math.Min((int)fz, this.gz - 2);
				int at = (x0 * this.sx) + (y0 * this.sy) + (z0 * 3);
				(int c1, int c2, double w0, double w1, double w2, double w3) = Tetrahedron(fx - x0, fy - y0, fz - z0, this.sx, this.sy, 3);
				int c3 = at + this.sx + this.sy + 3;
				c1 += at;
				c2 += at;
				v0 = (w0 * clut[at]) + (w1 * clut[c1]) + (w2 * clut[c2]) + (w3 * clut[c3]);
				v1 = (w0 * clut[at + 1]) + (w1 * clut[c1 + 1]) + (w2 * clut[c2 + 1]) + (w3 * clut[c3 + 1]);
				v2 = (w0 * clut[at + 2]) + (w1 * clut[c1 + 2]) + (w2 * clut[c2 + 2]) + (w3 * clut[c3 + 2]);
			}

			if (this.m is { } m)
			{
				v0 = Curve(m[0], this.mTables![0], v0);
				v1 = Curve(m[1], this.mTables[1], v1);
				v2 = Curve(m[2], this.mTables[2], v2);
			}

			if (this.matrix is { } k)
			{
				double w0 = (k[0] * v0) + (k[1] * v1) + (k[2] * v2) + k[9];
				double w1 = (k[3] * v0) + (k[4] * v1) + (k[5] * v2) + k[10];
				double w2 = (k[6] * v0) + (k[7] * v1) + (k[8] * v2) + k[11];
				(v0, v1, v2) = (Unit(w0), Unit(w1), Unit(w2));
			}

			if (this.b is { } bc)
			{
				v0 = Curve(bc[0], this.bTables![0], v0);
				v1 = Curve(bc[1], this.bTables[1], v1);
				v2 = Curve(bc[2], this.bTables[2], v2);
			}

			double x, y, z;
			if (!this.lab)
			{
				const double Scale = 65535.0 / 32768.0;
				(x, y, z) = (v0 * Scale, v1 * Scale, v2 * Scale);
			}
			else
			{
				double l, la, lb;
				if (this.type == "mft2")
				{
					(l, la, lb) = (v0 * 100 * 65535 / 65280, (v1 * 65535 / 256) - 128, (v2 * 65535 / 256) - 128);
				}
				else
				{
					(l, la, lb) = (v0 * 100, (v1 * 255) - 128, (v2 * 255) - 128);
				}

				double fy = (l + 16) / 116, fx = fy + (la / 500), fz = fy - (lb / 200);
				(x, y, z) = (D50[0] * LabF(fx), D50[1] * LabF(fy), D50[2] * LabF(fz));
			}

			double[] t = this.toSrgb, o = this.offset;
			byte[] encode = Encode.Value;
			return (
				encode[Index((t[0] * x) + (t[1] * y) + (t[2] * z) + o[0])],
				encode[Index((t[3] * x) + (t[4] * y) + (t[5] * z) + o[1])],
				encode[Index((t[6] * x) + (t[7] * y) + (t[8] * z) + o[2])]);
		}

		private static double LabF(double t) => t > 6.0 / 29 ? t * t * t : 3 * (6.0 / 29) * (6.0 / 29) * (t - (4.0 / 29));

		private static double[][]? Tabulate(IccCurve[]? curves)
		{
			if (curves is null)
			{
				return null;
			}

			double[][] tables = new double[curves.Length][];
			for (int c = 0; c < curves.Length; c++)
			{
				if (!curves[c].IsTable)
				{
					tables[c] = new double[CurveSize + 1];
					for (int i = 0; i <= CurveSize; i++)
					{
						tables[c][i] = Unit(curves[c].Evaluate((double)i / CurveSize));
					}
				}
			}

			return tables;
		}

		private static double Curve(IccCurve curve, double[]? table, double v)
		{
			v = Unit(v);
			if (table is null)
			{
				return Unit(curve.Evaluate(v));
			}

			double p = v * CurveSize;
			int i = Math.Min((int)p, CurveSize - 1);
			return table[i] + ((table[i + 1] - table[i]) * (p - i));
		}
	}
}
