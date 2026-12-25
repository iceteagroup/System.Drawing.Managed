// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Gpu;

/// <summary>The GPU cannot be used or stopped working; it never leaves the package.</summary>
internal sealed class GpuException : Exception
{
	public GpuException(string message)
		: base(message)
	{
	}
}
