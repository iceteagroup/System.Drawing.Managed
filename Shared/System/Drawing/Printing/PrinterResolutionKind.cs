// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Printing;

/// <summary>
/// Specifies a printer resolution.
/// </summary>
public enum PrinterResolutionKind
{
	/// <summary>
	/// High resolution.
	/// </summary>
	High = -4,

	/// <summary>
	/// Medium resolution.
	/// </summary>
	Medium = -3,

	/// <summary>
	/// Low resolution.
	/// </summary>
	Low = -2,

	/// <summary>
	/// Draft-quality resolution.
	/// </summary>
	Draft = -1,

	/// <summary>
	/// Custom resolution.
	/// </summary>
	Custom = 0,
}
