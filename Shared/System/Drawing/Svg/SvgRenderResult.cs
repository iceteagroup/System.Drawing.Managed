// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg;

/// <summary>
/// The result of <see cref="SvgDocument.Render"/>.
/// </summary>
public sealed class SvgRenderResult
{
	internal SvgRenderResult(IReadOnlyList<SvgWarning> warnings)
	{
		this.Warnings = warnings;
	}

	/// <summary>
	/// Gets the warnings collected while rendering.
	/// </summary>
	public IReadOnlyList<SvgWarning> Warnings { get; }
}
