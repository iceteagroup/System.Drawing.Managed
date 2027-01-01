// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Gpu;

/// <summary>The part of a buffer that the last upload wrote.</summary>
internal struct GpuBufferPart
{
	public nint Handle;
	public ulong Start;
	public ulong Size;
}
