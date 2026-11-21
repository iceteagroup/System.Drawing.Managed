// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Printing;

/// <summary>
/// Specifies several of the units of measure used for printing.
/// </summary>
public enum PrinterUnit
{
	/// <summary>
	/// The default unit (0.01 in.).
	/// </summary>
	Display = 0,

	/// <summary>
	/// One-thousandth of an inch (0.001 in.).
	/// </summary>
	ThousandthsOfAnInch = 1,

	/// <summary>
	/// One-hundredth of a millimeter (0.01 mm).
	/// </summary>
	HundredthsOfAMillimeter = 2,

	/// <summary>
	/// One-tenth of a millimeter (0.1 mm).
	/// </summary>
	TenthsOfAMillimeter = 3,
}
