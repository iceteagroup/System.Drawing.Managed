// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.IO;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>The color spaces of JPEG XL images.</summary>
internal enum JxlColorSpace
{
	/// <summary>Three color channels.</summary>
	Rgb = 0,

	/// <summary>One gray channel.</summary>
	Gray = 1,

	/// <summary>XYB with its fixed transfer function.</summary>
	Xyb = 2,

	/// <summary>Described by an ICC profile only.</summary>
	Unknown = 3,
}

/// <summary>
/// The color encoding of a JPEG XL image: the color space, white point, primaries and transfer function, or that an ICC
/// profile describes them (ISO/IEC 18181-1, D.3.5).
/// </summary>
/// <remarks>The numbers of white points, primaries and transfer functions are those of ITU-T H.273 where it has them.</remarks>
internal sealed class JxlColorEncoding
{
	/// <summary>The number of the D65 white point, and of the sRGB primaries.</summary>
	public const int Srgb = 1;

	/// <summary>The number of a custom white point or custom primaries.</summary>
	public const int Custom = 2;

	/// <summary>The number of the ITU-R BT.2100 primaries.</summary>
	public const int Bt2100 = 9;

	/// <summary>The number of the white point E.</summary>
	public const int WhiteE = 10;

	/// <summary>The number of the DCI white point, and of the P3 primaries.</summary>
	public const int P3 = 11;

	/// <summary>The number of the ITU-R BT.709 transfer function.</summary>
	public const int TransferBt709 = 1;

	/// <summary>The number of the linear transfer function.</summary>
	public const int TransferLinear = 8;

	/// <summary>The number of the sRGB transfer function.</summary>
	public const int TransferSrgb = 13;

	/// <summary>The number of the perceptual quantizer transfer function.</summary>
	public const int TransferPq = 16;

	/// <summary>The number of the DCI transfer function.</summary>
	public const int TransferDci = 17;

	/// <summary>The number of the hybrid log-gamma transfer function.</summary>
	public const int TransferHlg = 18;

	private const uint GammaScale = 10000000;

	/// <summary>Gets a value indicating whether an ICC profile describes the colors.</summary>
	public bool HasIccProfile { get; private set; }

	/// <summary>Gets the color space.</summary>
	public JxlColorSpace ColorSpace { get; private set; } = JxlColorSpace.Rgb;

	/// <summary>Gets the number of the white point.</summary>
	public int WhitePoint { get; private set; } = Srgb;

	/// <summary>Gets the number of the primaries.</summary>
	public int Primaries { get; private set; } = Srgb;

	/// <summary>Gets the number of the transfer function; 0 with a <see cref="Gamma"/>.</summary>
	public int TransferFunction { get; private set; } = TransferSrgb;

	/// <summary>Gets the exponent linear values are encoded with; 0 with a <see cref="TransferFunction"/>.</summary>
	public double Gamma { get; private set; }

	/// <summary>Gets the chromaticity of the white point.</summary>
	public (double X, double Y) White { get; private set; } = (0.3127, 0.3290);

	/// <summary>Gets the chromaticities of the red, green and blue primary.</summary>
	public (double X, double Y)[] PrimaryChromaticities { get; private set; } = { (0.639998686, 0.330010138), (0.300003784, 0.600003357), (0.150002046, 0.059997204) };

	/// <summary>Gets a value indicating whether the image has one gray channel.</summary>
	public bool IsGray => this.ColorSpace == JxlColorSpace.Gray;

	/// <summary>Gets the numbers of the primaries and of the transfer function in ITU-T H.273; null when it has none for them.</summary>
	public (int Primaries, int Transfer)? Cicp
	{
		get
		{
			const int P3D65 = 12;
			const int TransferGamma22 = 4;
			const int TransferGamma28 = 5;
			int primaries = (this.IsGray ? Srgb : this.Primaries, this.WhitePoint) switch
			{
				(Srgb, Srgb) => Srgb,
				(Bt2100, Srgb) => Bt2100,
				(P3, Srgb) => P3D65,
				(P3, P3) => P3,
				_ => 0,
			};
			int transfer = this.TransferFunction != 0 ? this.TransferFunction
				: Math.Abs(this.Gamma - (1 / 2.2)) < 1e-4 ? TransferGamma22
				: Math.Abs(this.Gamma - (1 / 2.8)) < 1e-4 ? TransferGamma28 : 0;
			return this.HasIccProfile || this.ColorSpace > JxlColorSpace.Gray || primaries == 0 || transfer == 0 ? null : (primaries, transfer);
		}
	}

	/// <summary>Reads a color encoding.</summary>
	/// <param name="reader">The reader.</param>
	/// <returns>The color encoding.</returns>
	public static JxlColorEncoding Read(JxlBitReader reader)
	{
		JxlColorEncoding encoding = new();
		if (reader.ReadBool())
		{
			return encoding;
		}

		encoding.HasIccProfile = reader.ReadBool();
		encoding.ColorSpace = (JxlColorSpace)reader.ReadEnum();
		if (encoding.ColorSpace > JxlColorSpace.Unknown || (encoding.ColorSpace == JxlColorSpace.Unknown && !encoding.HasIccProfile))
		{
			throw new InvalidDataException("The JPEG XL color space is invalid.");
		}

		if (encoding.HasIccProfile)
		{
			return encoding;
		}

		if (encoding.ColorSpace != JxlColorSpace.Xyb)
		{
			encoding.WhitePoint = reader.ReadEnum();
			encoding.White = encoding.WhitePoint switch
			{
				Srgb => encoding.White,
				Custom => ReadChromaticity(reader),
				WhiteE => (1.0 / 3, 1.0 / 3),
				P3 => (0.314, 0.351),
				_ => throw new InvalidDataException("The JPEG XL white point is invalid."),
			};
		}

		if (encoding.ColorSpace == JxlColorSpace.Rgb)
		{
			encoding.Primaries = reader.ReadEnum();
			encoding.PrimaryChromaticities = encoding.Primaries switch
			{
				Srgb => encoding.PrimaryChromaticities,
				Custom => new[] { ReadChromaticity(reader), ReadChromaticity(reader), ReadChromaticity(reader) },
				Bt2100 => new[] { (0.708, 0.292), (0.170, 0.797), (0.131, 0.046) },
				P3 => new[] { (0.680, 0.320), (0.265, 0.690), (0.150, 0.060) },
				_ => throw new InvalidDataException("The JPEG XL primaries are invalid."),
			};
		}

		if (encoding.ColorSpace == JxlColorSpace.Xyb)
		{
			encoding.TransferFunction = 0;
			encoding.Gamma = 1.0 / 3;
		}
		else if (reader.ReadBool())
		{
			uint gamma = reader.ReadBits(24);
			if (gamma > GammaScale || (ulong)gamma * 8192 < GammaScale)
			{
				throw new InvalidDataException("The JPEG XL gamma is invalid.");
			}

			encoding.TransferFunction = 0;
			encoding.Gamma = gamma / (double)GammaScale;
		}
		else
		{
			encoding.TransferFunction = reader.ReadEnum();
			if (encoding.TransferFunction is not (TransferBt709 or TransferLinear or TransferSrgb or TransferPq or TransferDci or TransferHlg))
			{
				throw new InvalidDataException("The JPEG XL transfer function is invalid.");
			}
		}

		return reader.ReadEnum() <= 3 ? encoding : throw new InvalidDataException("The JPEG XL rendering intent is invalid.");
	}

	private static (double X, double Y) ReadChromaticity(JxlBitReader reader)
	{
		double x = ReadCoordinate(reader);
		return (x, ReadCoordinate(reader));
	}

	private static double ReadCoordinate(JxlBitReader reader) =>
		JxlSymbolReader.UnpackSigned(reader.ReadU32(0, 19, 524288, 19, 1048576, 20, 2097152, 21)) / 1000000.0;
}
