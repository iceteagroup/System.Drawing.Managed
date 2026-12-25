// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing;

/// <summary>
/// Whether large drawing operations may run on the GPU: for the process (<see cref="GpuAcceleration.Mode"/>), for one
/// <see cref="Graphics"/> (<see cref="GpuGraphicsExtensions.SetGpuMode"/>) or for one call.
/// </summary>
public enum GpuMode
{
	/// <summary>
	/// Not set. For the process: only a <see cref="Graphics"/> or a call set to <see cref="Auto"/> uses the GPU. For a
	/// <see cref="Graphics"/> or a call: as the process.
	/// </summary>
	Default,

	/// <summary>Operations that are faster on the GPU of the computer run there, all others on the CPU.</summary>
	Auto,

	/// <summary>Always the CPU. For the process this is final: no <see cref="Graphics"/> or call can change it.</summary>
	Off,
}
