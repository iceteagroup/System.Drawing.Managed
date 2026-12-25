// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine;

/// <summary>
/// The hook of the optional GPU package (Gpu/, IceTeaGroup.SystemDrawing-NT.Gpu): it takes over single heavy
/// operations. SDM itself has no GPU code; without the package <see cref="Current"/> stays <see langword="null"/>.
/// </summary>
/// <remarks>
/// A method that returns <see langword="false"/> has changed nothing, and the caller does the work on the CPU. The
/// methods never throw and can be called from any thread. The package is released together with SDM: this contract may
/// change in any version.
/// </remarks>
internal abstract class PixelAccelerator
{
	private static volatile PixelAccelerator? current;

	/// <summary>Gets or sets the accelerator of the process, or <see langword="null"/> for the CPU.</summary>
	public static PixelAccelerator? Current
	{
		get => current;
		set => current = value;
	}

	/// <summary>Does the work of <see cref="GaussianBlur.BlurPArgb"/> or <see cref="GaussianBlur.BlurAlpha"/>.</summary>
	/// <param name="job">The pixels and the blur.</param>
	/// <param name="mode">The setting of the call or its Graphics.</param>
	/// <param name="timing">To stop when the operation is complete, wherever it ran.</param>
	/// <returns><see langword="true"/> when the result is written.</returns>
	public abstract bool TryBlur(in BlurJob job, AcceleratorMode mode, out AcceleratorTiming timing);

	/// <summary>Samples all pixels of <paramref name="region"/>.</summary>
	/// <param name="sampler">The image.</param>
	/// <param name="region">The device pixels.</param>
	/// <param name="result">Receives the rows of the region, premultiplied, without padding.</param>
	/// <param name="mode">The setting of the Graphics.</param>
	/// <param name="timing">To stop when the operation is complete, wherever it ran.</param>
	/// <returns><see langword="true"/> when the result is written.</returns>
	public abstract bool TryResample(ImageSampler sampler, Rectangle region, uint[] result, AcceleratorMode mode, out AcceleratorTiming timing);

	/// <summary>Learns how long an operation took (<see cref="AcceleratorTiming.Stop"/>).</summary>
	/// <param name="timing">The operation.</param>
	/// <param name="milliseconds">The time from the call to the finished pixels.</param>
	public abstract void Record(in AcceleratorTiming timing, double milliseconds);
}
