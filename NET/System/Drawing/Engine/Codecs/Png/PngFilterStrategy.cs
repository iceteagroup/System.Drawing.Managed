// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Png;

/// <summary>How <see cref="PngEncoder"/> chooses the filter of each scanline.</summary>
internal enum PngFilterStrategy
{
	/// <summary>
	/// The recommendation of W3C PNG section 12.8: filter None for indexed images and bit depths below 8, otherwise
	/// the filter with the minimum sum of absolute differences per row.
	/// </summary>
	Adaptive,

	/// <summary>Filter None on every row.</summary>
	None,

	/// <summary>Filter Sub on every row.</summary>
	Sub,

	/// <summary>Filter Up on every row.</summary>
	Up,

	/// <summary>Filter Average on every row.</summary>
	Average,

	/// <summary>Filter Paeth on every row.</summary>
	Paeth,
}
