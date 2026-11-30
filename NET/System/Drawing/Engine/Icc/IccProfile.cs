// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;

namespace System.Drawing.Engine.Icc;

/// <summary>
/// The parts of an ICC profile (ICC.1, versions 2 and 4) that convert colors of an RGB or gray image to the profile
/// connection space: the matrix and tone curves (rXYZ, gXYZ, bXYZ, rTRC, gTRC, bTRC, kTRC) and the A2B0 lookup table
/// (lut8, lut16 or lutAtoB). Profiles of other color spaces (CMYK...) are read but have no usable transform.
/// </summary>
/// <remarks>Written from the ICC specification. Every offset is checked: a malformed profile throws <see cref="InvalidDataException"/>.</remarks>
internal sealed class IccProfile
{
	private IccProfile()
	{
	}

	/// <summary>Gets the major version (2 or 4).</summary>
	public int Version { get; private set; }

	/// <summary>Gets the data color space signature ("RGB ", "GRAY", "CMYK"...).</summary>
	public string ColorSpace { get; private set; } = string.Empty;

	/// <summary>Gets a value indicating whether the profile connection space is CIELAB (else CIEXYZ).</summary>
	public bool PcsIsLab { get; private set; }

	/// <summary>Gets the red, green and blue colorants (rXYZ, gXYZ, bXYZ), in the PCS (D50), or null.</summary>
	public double[]? Colorants { get; private set; }

	/// <summary>Gets the tone curves: red, green, blue (or the gray curve alone), or null.</summary>
	public IccCurve[]? Curves { get; private set; }

	/// <summary>Gets the A2B0 transform, or null.</summary>
	public IccLut? AToB0 { get; private set; }

	/// <summary>Parses the header, the matrix and curves, and the A2B0 table of a profile.</summary>
	/// <param name="data">The profile bytes.</param>
	/// <returns>The parsed profile.</returns>
	public static IccProfile Parse(ReadOnlySpan<byte> data)
	{
		if (data.Length < 132 || !data.Slice(36, 4).SequenceEqual("acsp"u8))
		{
			throw new InvalidDataException("The ICC profile is not valid.");
		}

		var profile = new IccProfile
		{
			Version = data[8],
			ColorSpace = Signature(data, 16),
			PcsIsLab = Signature(data, 20) == "Lab ",
		};

		uint count = U32(data, 128);
		if (count > 1000 || 132 + (count * 12) > data.Length)
		{
			throw new InvalidDataException("The ICC profile tag table is not valid.");
		}

		IccCurve? r = null, g = null, b = null, k = null;
		double[]? rXyz = null, gXyz = null, bXyz = null;
		for (int i = 0; i < count; i++)
		{
			int at = 132 + (i * 12);
			string tag = Signature(data, at);
			uint offset = U32(data, at + 4), size = U32(data, at + 8);
			if (offset > data.Length || size > data.Length - offset || size < 8)
			{
				continue;
			}

			ReadOnlySpan<byte> element = data.Slice((int)offset, (int)size);
			switch (tag)
			{
				case "rXYZ":
					rXyz = ReadXyz(element);
					break;
				case "gXYZ":
					gXyz = ReadXyz(element);
					break;
				case "bXYZ":
					bXyz = ReadXyz(element);
					break;
				case "rTRC":
					r = IccCurve.Read(element, out _);
					break;
				case "gTRC":
					g = IccCurve.Read(element, out _);
					break;
				case "bTRC":
					b = IccCurve.Read(element, out _);
					break;
				case "kTRC":
					k = IccCurve.Read(element, out _);
					break;
				case "A2B0":
					profile.AToB0 = IccLut.Read(element);
					break;
			}
		}

		if (rXyz is not null && gXyz is not null && bXyz is not null && r is not null && g is not null && b is not null)
		{
			profile.Colorants = new[] { rXyz[0], gXyz[0], bXyz[0], rXyz[1], gXyz[1], bXyz[1], rXyz[2], gXyz[2], bXyz[2] };
			profile.Curves = new[] { r, g, b };
		}
		else if (k is not null)
		{
			profile.Curves = new[] { k };
		}

		return profile;
	}

	/// <summary>Reads a big-endian u32.</summary>
	internal static uint U32(ReadOnlySpan<byte> data, int at)
		=> at >= 0 && at + 4 <= data.Length ? BinaryPrimitives.ReadUInt32BigEndian(data.Slice(at)) : throw new InvalidDataException("The ICC profile is truncated.");

	/// <summary>Reads a big-endian u16.</summary>
	internal static ushort U16(ReadOnlySpan<byte> data, int at)
		=> at >= 0 && at + 2 <= data.Length ? BinaryPrimitives.ReadUInt16BigEndian(data.Slice(at)) : throw new InvalidDataException("The ICC profile is truncated.");

	/// <summary>Reads an s15Fixed16Number.</summary>
	internal static double S15F16(ReadOnlySpan<byte> data, int at) => (int)U32(data, at) / 65536.0;

	/// <summary>Reads a four-character signature.</summary>
	internal static string Signature(ReadOnlySpan<byte> data, int at)
	{
		if (at < 0 || at + 4 > data.Length)
		{
			throw new InvalidDataException("The ICC profile is truncated.");
		}

		return new string(new[] { (char)data[at], (char)data[at + 1], (char)data[at + 2], (char)data[at + 3] });
	}

	private static double[]? ReadXyz(ReadOnlySpan<byte> element)
		=> Signature(element, 0) == "XYZ " && element.Length >= 20 ? new[] { S15F16(element, 8), S15F16(element, 12), S15F16(element, 16) } : null;
}

/// <summary>A tone curve of an ICC profile: curveType (identity, gamma or table) or parametricCurveType.</summary>
internal sealed class IccCurve
{
	private readonly int kind;
	private readonly double[] values;

	private IccCurve(int kind, double[] values)
	{
		this.kind = kind;
		this.values = values;
	}

	/// <summary>Gets the identity curve.</summary>
	public static IccCurve Identity { get; } = new(0, Array.Empty<double>());

	/// <summary>Gets a value indicating whether the curve is a table or the identity (cheap to evaluate).</summary>
	public bool IsTable => this.kind is 0 or 2;

	/// <summary>Reads a curve element (curv or para), and returns its size rounded up to 4 bytes.</summary>
	/// <param name="element">The element (it may be followed by other data).</param>
	/// <param name="size">The size of the element, padded to a multiple of 4.</param>
	/// <returns>The curve.</returns>
	public static IccCurve Read(ReadOnlySpan<byte> element, out int size)
	{
		string type = IccProfile.Signature(element, 0);
		if (type == "curv")
		{
			uint count = IccProfile.U32(element, 8);
			if (count > 65536)
			{
				throw new InvalidDataException("The ICC curve is too large.");
			}

			size = (int)((12 + (count * 2) + 3) & ~3u);
			if (count == 0)
			{
				return Identity;
			}

			if (count == 1)
			{
				return new IccCurve(1, new[] { IccProfile.U16(element, 12) / 256.0 });
			}

			double[] table = new double[count];
			for (int i = 0; i < count; i++)
			{
				table[i] = IccProfile.U16(element, 12 + (i * 2)) / 65535.0;
			}

			return new IccCurve(2, table);
		}

		if (type == "para")
		{
			int function = IccProfile.U16(element, 8);
			int n = function switch { 0 => 1, 1 => 3, 2 => 4, 3 => 5, 4 => 7, _ => throw new InvalidDataException("The ICC parametric curve type is not valid.") };
			double[] p = new double[7];
			for (int i = 0; i < n; i++)
			{
				p[i] = IccProfile.S15F16(element, 12 + (i * 4));
			}

			size = 12 + (n * 4);
			return new IccCurve(10 + function, p);
		}

		throw new InvalidDataException($"The ICC curve type '{type}' is not valid.");
	}

	/// <summary>Evaluates the curve at x in [0, 1].</summary>
	/// <param name="x">The input.</param>
	/// <returns>The output (not clamped for parametric curves).</returns>
	public double Evaluate(double x)
	{
		double[] p = this.values;
		switch (this.kind)
		{
			case 0:
				return x;
			case 1:
				return x <= 0 ? 0 : Math.Pow(x, p[0]);
			case 2:
				double position = MathCompat.Clamp(x, 0, 1) * (p.Length - 1);
				int i = (int)position;
				if (i >= p.Length - 1)
				{
					return p[p.Length - 1];
				}

				double f = position - i;
				return p[i] + ((p[i + 1] - p[i]) * f);
			case 10:
				return x <= 0 ? 0 : Math.Pow(x, p[0]);
			case 11:
				return p[1] != 0 && x >= -p[2] / p[1] ? Pow((x * p[1]) + p[2], p[0]) : 0;
			case 12:
				return p[1] != 0 && x >= -p[2] / p[1] ? Pow((p[1] * x) + p[2], p[0]) + p[3] : p[3];
			case 13:
				return x >= p[4] ? Pow((p[1] * x) + p[2], p[0]) : p[3] * x;
			case 14:
				return x >= p[4] ? Pow((p[1] * x) + p[2], p[0]) + p[5] : (p[3] * x) + p[6];
			default:
				return x;
		}

		static double Pow(double b, double e) => b <= 0 ? 0 : Math.Pow(b, e);
	}
}

/// <summary>
/// An A2B lookup table of an ICC profile (lut8Type, lut16Type or lutAtoBType): curves, a multidimensional table
/// (CLUT), and for lutAtoBType a matrix and more curves; its outputs are in the PCS.
/// </summary>
internal sealed class IccLut
{
	private IccLut()
	{
	}

	/// <summary>Gets the type ("mft1", "mft2", "mAB ").</summary>
	public string Type { get; private set; } = string.Empty;

	public int InputChannels { get; private set; }

	public int OutputChannels { get; private set; }

	/// <summary>Gets the curves applied to the inputs (input tables, or A curves), or null.</summary>
	public IccCurve[]? InputCurves { get; private set; }

	/// <summary>Gets the grid points of each input dimension of the CLUT, or null without a CLUT.</summary>
	public int[]? GridPoints { get; private set; }

	/// <summary>Gets the CLUT values, normalized to [0, 1], output channel fastest.</summary>
	public double[]? Clut { get; private set; }

	/// <summary>Gets the curves after the CLUT (output tables, or M curves), or null.</summary>
	public IccCurve[]? MiddleCurves { get; private set; }

	/// <summary>Gets the 3x4 matrix of lutAtoBType (3x3 and offsets), or null.</summary>
	public double[]? Matrix { get; private set; }

	/// <summary>Gets the B curves of lutAtoBType, or null.</summary>
	public IccCurve[]? OutputCurves { get; private set; }

	/// <summary>Reads an A2B element.</summary>
	/// <param name="element">The element.</param>
	/// <returns>The table, or null for a type this reader does not handle.</returns>
	public static IccLut? Read(ReadOnlySpan<byte> element)
	{
		string type = IccProfile.Signature(element, 0);
		var lut = new IccLut { Type = type };
		if (type is "mft1" or "mft2")
		{
			bool wide = type == "mft2";
			int inputs = element[8], outputs = element[9], grid = element[10];
			if (inputs is < 1 or > 4 || outputs is < 1 or > 4 || grid < 2)
			{
				throw new InvalidDataException("The ICC lookup table is not valid.");
			}

			int inEntries = wide ? IccProfile.U16(element, 48) : 256;
			int outEntries = wide ? IccProfile.U16(element, 50) : 256;
			int at = wide ? 52 : 48;
			if (inEntries < 2 || outEntries < 2 || inEntries > 4096 || outEntries > 4096)
			{
				throw new InvalidDataException("The ICC lookup table is not valid.");
			}

			lut.InputChannels = inputs;
			lut.OutputChannels = outputs;
			lut.InputCurves = ReadTables(element, ref at, inputs, inEntries, wide);
			lut.GridPoints = Enumerable.Repeat(grid, inputs).ToArray();
			long points = (long)Math.Pow(grid, inputs) * outputs;
			lut.Clut = ReadValues(element, ref at, points, wide);
			lut.MiddleCurves = ReadTables(element, ref at, outputs, outEntries, wide);
			return lut;
		}

		if (type == "mAB ")
		{
			int inputs = element[8], outputs = element[9];
			if (inputs is < 1 or > 4 || outputs != 3)
			{
				throw new InvalidDataException("The ICC lookup table is not valid.");
			}

			lut.InputChannels = inputs;
			lut.OutputChannels = outputs;
			uint bOffset = IccProfile.U32(element, 12), matrixOffset = IccProfile.U32(element, 16), mOffset = IccProfile.U32(element, 20);
			uint clutOffset = IccProfile.U32(element, 24), aOffset = IccProfile.U32(element, 28);
			if (bOffset != 0)
			{
				lut.OutputCurves = ReadCurves(element, bOffset, outputs);
			}

			if (matrixOffset != 0)
			{
				lut.Matrix = new double[12];
				for (int i = 0; i < 12; i++)
				{
					lut.Matrix[i] = IccProfile.S15F16(element, (int)matrixOffset + (i * 4));
				}
			}

			if (mOffset != 0)
			{
				lut.MiddleCurves = ReadCurves(element, mOffset, outputs);
			}

			if (clutOffset != 0)
			{
				int at = (int)clutOffset;
				int[] grid = new int[inputs];
				long points = outputs;
				for (int i = 0; i < inputs; i++)
				{
					grid[i] = element[at + i];
					if (grid[i] < 2)
					{
						throw new InvalidDataException("The ICC lookup table is not valid.");
					}

					points *= grid[i];
				}

				int precision = element[at + 16];
				at += 20;
				lut.GridPoints = grid;
				lut.Clut = ReadValues(element, ref at, points, precision == 2);
			}

			if (aOffset != 0)
			{
				lut.InputCurves = ReadCurves(element, aOffset, inputs);
			}

			return lut;
		}

		return null;
	}

	private static IccCurve[] ReadTables(ReadOnlySpan<byte> element, ref int at, int channels, int entries, bool wide)
	{
		var curves = new IccCurve[channels];
		for (int c = 0; c < channels; c++)
		{
			double[] table = ReadValues(element, ref at, entries, wide);
			curves[c] = IccCurveTable.Create(table);
		}

		return curves;
	}

	private static double[] ReadValues(ReadOnlySpan<byte> element, ref int at, long count, bool wide)
	{
		if (count > 1 << 24 || at + (count * (wide ? 2 : 1)) > element.Length)
		{
			throw new InvalidDataException("The ICC lookup table is truncated.");
		}

		double[] values = new double[count];
		for (long i = 0; i < count; i++)
		{
			values[i] = wide ? IccProfile.U16(element, at + (int)(i * 2)) / 65535.0 : element[at + (int)i] / 255.0;
		}

		at += (int)(count * (wide ? 2 : 1));
		return values;
	}

	private static IccCurve[] ReadCurves(ReadOnlySpan<byte> element, uint offset, int count)
	{
		var curves = new IccCurve[count];
		int at = (int)offset;
		for (int i = 0; i < count; i++)
		{
			if (at >= element.Length)
			{
				throw new InvalidDataException("The ICC lookup table is truncated.");
			}

			curves[i] = IccCurve.Read(element.Slice(at), out int size);
			at += size;
		}

		return curves;
	}
}

/// <summary>Creates table curves for the input and output tables of lut8Type and lut16Type.</summary>
internal static class IccCurveTable
{
	/// <summary>Builds a curve from a table (as a curveType with that table).</summary>
	/// <param name="table">The table, normalized.</param>
	/// <returns>The curve.</returns>
	public static IccCurve Create(double[] table)
	{
		// A curv element with the table, read back: one representation for every table curve.
		byte[] element = new byte[12 + (table.Length * 2)];
		"curv"u8.CopyTo(element);
		BinaryPrimitives.WriteUInt32BigEndian(element.AsSpan(8), (uint)table.Length);
		for (int i = 0; i < table.Length; i++)
		{
			BinaryPrimitives.WriteUInt16BigEndian(element.AsSpan(12 + (i * 2)), (ushort)Math.Round(table[i] * 65535));
		}

		return IccCurve.Read(element, out _);
	}
}
