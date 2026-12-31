// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine;

/// <summary>Whether an operation may leave the CPU: the values of the GPU package's GpuMode.</summary>
internal enum AcceleratorMode
{
	/// <summary>As the process setting of the accelerator says.</summary>
	Default,

	/// <summary>When the accelerator expects to be faster.</summary>
	Auto,

	/// <summary>Never.</summary>
	Off,

	/// <summary>Whole pictures (<see cref="PixelAccelerator.TryOpen"/>).</summary>
	Full,
}
