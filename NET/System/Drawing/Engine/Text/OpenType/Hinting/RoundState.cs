// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType.Hinting;

/// <summary>The rounding state of the TrueType graphics state.</summary>
internal enum RoundState : byte
{
	/// <summary>Round to the nearest pixel (<c>RTG</c>, the default).</summary>
	Grid,

	/// <summary>Round to the nearest half pixel (<c>RTHG</c>).</summary>
	HalfGrid,

	/// <summary>Round to the nearest half or whole pixel (<c>RTDG</c>).</summary>
	DoubleGrid,

	/// <summary>Round down (towards zero) to a pixel (<c>RDTG</c>).</summary>
	DownToGrid,

	/// <summary>Round up (away from zero) to a pixel (<c>RUTG</c>).</summary>
	UpToGrid,

	/// <summary>No rounding (<c>ROFF</c>).</summary>
	Off,

	/// <summary>Period, phase and threshold set by <c>SROUND</c> or <c>S45ROUND</c>.</summary>
	Super,
}
