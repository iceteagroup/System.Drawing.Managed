// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Common;

/// <summary>Converts CIE L*a*b* colors (D50 white, as ICC and Photoshop use) to sRGB.</summary>
internal static class LabColor
{
	private static readonly byte[] SrgbTable = CreateSrgbTable();

	/// <summary>Converts a color.</summary>
	/// <param name="l">L*, 0 to 100.</param>
	/// <param name="a">a*.</param>
	/// <param name="b">b*.</param>
	/// <returns>The sRGB color, clipped to its gamut.</returns>
	public static (byte R, byte G, byte B) ToSrgb(double l, double a, double b)
	{
		double fy = (l + 16) / 116;
		double x = 0.96422 * Inverse(fy + (a / 500));
		double y = Inverse(fy);
		double z = 0.82521 * Inverse(fy - (b / 200));

		// XYZ (D50) to linear sRGB, with the Bradford adaptation to D65.
		return (
			LinearToSrgb((3.1338561 * x) - (1.6168667 * y) - (0.4906146 * z)),
			LinearToSrgb((-0.9787684 * x) + (1.9161415 * y) + (0.0334540 * z)),
			LinearToSrgb((0.0719453 * x) - (0.2289914 * y) + (1.4052427 * z)));
	}

	/// <summary>Converts a linear value to an 8-bit sRGB sample, clipped to 0 to 1.</summary>
	/// <param name="value">The linear value; NaN is 0.</param>
	/// <returns>The sample.</returns>
	public static byte LinearToSrgb(double value)
		=> value >= 1 ? (byte)255 : value > 0 ? SrgbTable[(int)((value * (SrgbTable.Length - 1)) + 0.5)] : (byte)0;

	private static double Inverse(double t) => t > 6.0 / 29 ? t * t * t : 3 * (6.0 / 29) * (6.0 / 29) * (t - (4.0 / 29));

	private static byte[] CreateSrgbTable()
	{
		byte[] table = new byte[(1 << 14) + 1];
		for (int i = 0; i < table.Length; i++)
		{
			double v = i / (double)(table.Length - 1);
			table[i] = (byte)Math.Round(255 * (v <= 0.0031308 ? 12.92 * v : (1.055 * Math.Pow(v, 1 / 2.4)) - 0.055));
		}

		return table;
	}
}
