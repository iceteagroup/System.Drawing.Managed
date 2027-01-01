// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Gpu;

/// <summary>An image that is reduced before the shapes are drawn.</summary>
internal struct GpuReduced
{
	public GpuTexture Source;
	public GpuTexture Target;

	/// <summary>The pass over the columns; the one over the rows follows.</summary>
	public int Step;
}
