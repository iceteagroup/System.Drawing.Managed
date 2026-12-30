// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine;
using System.Drawing.Gpu;

namespace System.Drawing;

/// <summary>Adds the GPU setting to <see cref="Graphics"/>.</summary>
public static class GpuGraphicsExtensions
{
	/// <summary>
	/// Sets whether large operations of this <see cref="Graphics"/> (<c>DrawImage</c> and
	/// <see cref="Imaging.ImageEffects.DropShadow"/>) may run on the GPU.
	/// </summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="mode">
	/// <see cref="GpuMode.Auto"/> to allow the GPU, whether or not <see cref="GpuAcceleration.Mode"/> is set;
	/// <see cref="GpuMode.Full"/> to draw everything there; <see cref="GpuMode.Off"/> for the CPU; <see cref="GpuMode.Default"/> to follow the process again.
	/// </param>
	/// <remarks>
	/// The first <see cref="GpuMode.Auto"/> or <see cref="GpuMode.Full"/> in the process starts the GPU in the background and does not wait for it.
	/// <see cref="Graphics.Save"/> and <see cref="Graphics.Restore(Drawing2D.GraphicsState)"/> do not save and restore
	/// the setting. <see cref="GpuAcceleration.Mode"/> set to <see cref="GpuMode.Off"/> wins over it.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="graphics"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not defined.</exception>
	public static void SetGpuMode(this Graphics graphics, GpuMode mode)
	{
		if (graphics is null)
		{
			throw new ArgumentNullException(nameof(graphics));
		}

		graphics.Acceleration = GpuEngine.Register(mode, nameof(mode));
	}
}
