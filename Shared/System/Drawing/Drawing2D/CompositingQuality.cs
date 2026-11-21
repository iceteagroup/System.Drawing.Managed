// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Drawing2D;

/// <summary>
/// Specifies the quality level to use during compositing.
/// </summary>
public enum CompositingQuality
{
	/// <summary>
	/// Invalid quality.
	/// </summary>
	Invalid = QualityMode.Invalid,

	/// <summary>
	/// Default quality.
	/// </summary>
	Default = QualityMode.Default,

	/// <summary>
	/// High speed, low quality.
	/// </summary>
	HighSpeed = QualityMode.Low,

	/// <summary>
	/// High quality, low speed compositing.
	/// </summary>
	HighQuality = QualityMode.High,

	/// <summary>
	/// Gamma correction is used.
	/// </summary>
	GammaCorrected,

	/// <summary>
	/// Assume linear values.
	/// </summary>
	AssumeLinear
}
