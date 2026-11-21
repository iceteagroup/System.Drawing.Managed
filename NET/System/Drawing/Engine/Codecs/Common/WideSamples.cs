// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Common;

/// <summary>
/// Conversions between 16-bit file samples (gamma encoded, 0-65535, as in 16-bit PNG and TIFF) and the GDI+ wide
/// pixel formats (Format48bppRgb, Format64bppArgb, Format64bppPArgb), whose 16-bit channels are linear (gamma 1.0)
/// and scaled to 0-8192 (<see cref="One"/>).
/// </summary>
/// <remarks>
/// GDI+ parity: unverified (the 0-8192 range is widely observed through LockBits on 48/64bpp bitmaps; the transfer
/// curve is assumed to be a pure 2.2 power law, check it against LockBits values of a decoded 16-bit PNG gradient).
/// Colour channels use the power law; alpha is scaled linearly. The tables make the round trip
/// wide → 16-bit → wide exact for every wide value 0-8192.
/// </remarks>
internal static class WideSamples
{
	/// <summary>The value of 1.0 in a GDI+ wide channel.</summary>
	public const int One = 8192;

	/// <summary>The display gamma exponent of the transfer curve.</summary>
	public const double Gamma = 2.2;

	private static ushort[]? toWide;
	private static ushort[]? fromWide;
	private static ushort[]? toWide8;

	/// <summary>Gets the table that maps a 16-bit gamma-encoded colour sample (index) to a linear wide value.</summary>
	public static ushort[] ColorToWide => toWide ??= CreateToWide(65535);

	/// <summary>Gets the table that maps an 8-bit gamma-encoded colour sample (index) to a linear wide value.</summary>
	public static ushort[] Color8ToWide => toWide8 ??= CreateToWide(255);

	/// <summary>Gets the table that maps a linear wide colour value (index 0-8192) to a 16-bit gamma-encoded sample.</summary>
	public static ushort[] WideToColor => fromWide ??= CreateFromWide();

	/// <summary>Converts a 16-bit alpha sample to a wide alpha value.</summary>
	/// <param name="alpha">The 16-bit sample.</param>
	/// <returns>The wide value 0-8192.</returns>
	public static ushort AlphaToWide(ushort alpha) => (ushort)(((alpha * (long)One) + 32767) / 65535);

	/// <summary>Converts a wide alpha value (clamped to 0-8192) to a 16-bit alpha sample.</summary>
	/// <param name="alpha">The wide value.</param>
	/// <returns>The 16-bit sample.</returns>
	public static ushort WideToAlpha(ushort alpha) => alpha >= One ? (ushort)65535 : (ushort)(((alpha * 65535L) + (One / 2)) / One);

	/// <summary>Converts a wide colour value (clamped to 0-8192) to a 16-bit gamma-encoded sample.</summary>
	/// <param name="value">The wide value.</param>
	/// <returns>The 16-bit sample.</returns>
	public static ushort WideToColor16(ushort value) => WideToColor[Math.Min((int)value, One)];

	private static ushort[] CreateToWide(int max)
	{
		ushort[] table = new ushort[max + 1];
		for (int i = 0; i <= max; i++)
		{
			table[i] = (ushort)Math.Round(Math.Pow(i / (double)max, Gamma) * One);
		}

		return table;
	}

	private static ushort[] CreateFromWide()
	{
		ushort[] table = new ushort[One + 1];
		for (int i = 0; i <= One; i++)
		{
			table[i] = (ushort)Math.Round(Math.Pow(i / (double)One, 1 / Gamma) * 65535);
		}

		return table;
	}
}
