// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Drawing2D;

/// <summary>
/// The <see cref="InterpolationMode"/> enumeration specifies the algorithm that is used when
/// </summary>
public enum InterpolationMode
{
	/// <summary>
	/// Equivalent to <see cref='QualityMode.Invalid'/>
	/// </summary>
	Invalid = QualityMode.Invalid,

	/// <summary>
	/// Specifies default mode.
	/// </summary>
	Default = QualityMode.Default,

	/// <summary>
	/// Specifies low quality.
	/// </summary>
	Low = 1,

	/// <summary>
	/// Specifies high quality.
	/// </summary>
	High = 2,

	/// <summary>
	/// Specifies bilinear interpolation.
	/// </summary>
	Bilinear = 3,

	/// <summary>
	/// Specifies bicubic interpolation.
	/// </summary>
	Bicubic = 4,

	/// <summary>
	/// Specifies nearest neighbor interpolation.
	/// </summary>
	NearestNeighbor = 5,

	/// <summary>
	/// Specifies high quality bilinear
	///  interpolation.
	/// </summary>
	HighQualityBilinear = 6,

	/// <summary>
	/// Specifies high quality bicubic interpolation.
	/// </summary>
	HighQualityBicubic = 7
}
