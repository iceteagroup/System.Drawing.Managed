// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Printing;

/// <summary>
/// Specifies a series of conversion methods that are useful when interoperating with the Win32 printing API. This
/// class cannot be inherited.
/// </summary>
/// <remarks>
/// The conversions are exact: a value is converted through the ratio of the two units (1 in. = 25.4 mm) and the
/// integer overloads round the result to the nearest integer, halves away from zero.
/// </remarks>
public sealed class PrinterUnitConvert
{
	private PrinterUnitConvert()
	{
	}

	/// <summary>
	/// Converts a double-precision floating-point number from one <see cref="PrinterUnit"/> type to another.
	/// </summary>
	/// <param name="value">The value being converted.</param>
	/// <param name="fromUnit">The unit to convert from.</param>
	/// <param name="toUnit">The unit to convert to.</param>
	/// <returns>A double-precision floating-point number that represents the converted <see cref="PrinterUnit"/>.</returns>
	public static double Convert(double value, PrinterUnit fromUnit, PrinterUnit toUnit)
	{
		if (fromUnit == toUnit)
		{
			return value;
		}

		// Units per inch, as integers so that the ratio is computed with a single rounding.
		return value * UnitsPerInchTimes10(toUnit) / UnitsPerInchTimes10(fromUnit);
	}

	/// <summary>
	/// Converts a 32-bit signed integer from one <see cref="PrinterUnit"/> type to another.
	/// </summary>
	/// <param name="value">The value being converted.</param>
	/// <param name="fromUnit">The unit to convert from.</param>
	/// <param name="toUnit">The unit to convert to.</param>
	/// <returns>A 32-bit signed integer that represents the converted <see cref="PrinterUnit"/>.</returns>
	public static int Convert(int value, PrinterUnit fromUnit, PrinterUnit toUnit)
		=> (int)Math.Round(Convert((double)value, fromUnit, toUnit), MidpointRounding.AwayFromZero);

	/// <summary>
	/// Converts a <see cref="Point"/> from one <see cref="PrinterUnit"/> type to another.
	/// </summary>
	/// <param name="value">The <see cref="Point"/> being converted.</param>
	/// <param name="fromUnit">The unit to convert from.</param>
	/// <param name="toUnit">The unit to convert to.</param>
	/// <returns>A <see cref="Point"/> that represents the converted <see cref="PrinterUnit"/>.</returns>
	public static Point Convert(Point value, PrinterUnit fromUnit, PrinterUnit toUnit)
		=> new(Convert(value.X, fromUnit, toUnit), Convert(value.Y, fromUnit, toUnit));

	/// <summary>
	/// Converts a <see cref="Size"/> from one <see cref="PrinterUnit"/> type to another.
	/// </summary>
	/// <param name="value">The <see cref="Size"/> being converted.</param>
	/// <param name="fromUnit">The unit to convert from.</param>
	/// <param name="toUnit">The unit to convert to.</param>
	/// <returns>A <see cref="Size"/> that represents the converted <see cref="PrinterUnit"/>.</returns>
	public static Size Convert(Size value, PrinterUnit fromUnit, PrinterUnit toUnit)
		=> new(Convert(value.Width, fromUnit, toUnit), Convert(value.Height, fromUnit, toUnit));

	/// <summary>
	/// Converts a <see cref="Rectangle"/> from one <see cref="PrinterUnit"/> type to another.
	/// </summary>
	/// <param name="value">The <see cref="Rectangle"/> being converted.</param>
	/// <param name="fromUnit">The unit to convert from.</param>
	/// <param name="toUnit">The unit to convert to.</param>
	/// <returns>A <see cref="Rectangle"/> that represents the converted <see cref="PrinterUnit"/>.</returns>
	public static Rectangle Convert(Rectangle value, PrinterUnit fromUnit, PrinterUnit toUnit)
		=> new(
			Convert(value.X, fromUnit, toUnit),
			Convert(value.Y, fromUnit, toUnit),
			Convert(value.Width, fromUnit, toUnit),
			Convert(value.Height, fromUnit, toUnit));

	/// <summary>
	/// Converts a <see cref="Margins"/> from one <see cref="PrinterUnit"/> type to another.
	/// </summary>
	/// <param name="value">The <see cref="Margins"/> being converted.</param>
	/// <param name="fromUnit">The unit to convert from.</param>
	/// <param name="toUnit">The unit to convert to.</param>
	/// <returns>A new <see cref="Margins"/> that represents the converted <see cref="PrinterUnit"/>.</returns>
	public static Margins Convert(Margins value, PrinterUnit fromUnit, PrinterUnit toUnit)
	{
		if (value is null)
		{
			throw new ArgumentNullException(nameof(value));
		}

		return new Margins(
			Convert(value.Left, fromUnit, toUnit),
			Convert(value.Right, fromUnit, toUnit),
			Convert(value.Top, fromUnit, toUnit),
			Convert(value.Bottom, fromUnit, toUnit));
	}

	/// <summary>Returns ten times the number of units in an inch (an integer for every unit).</summary>
	/// <param name="unit">The unit.</param>
	/// <returns>The units per inch, times 10.</returns>
	private static double UnitsPerInchTimes10(PrinterUnit unit) => unit switch
	{
		PrinterUnit.Display => 1000D,                     // 100 per inch
		PrinterUnit.ThousandthsOfAnInch => 10000D,        // 1000 per inch
		PrinterUnit.HundredthsOfAMillimeter => 25400D,    // 2540 per inch
		PrinterUnit.TenthsOfAMillimeter => 2540D,         // 254 per inch
		_ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "The value is not a PrinterUnit."),
	};
}
