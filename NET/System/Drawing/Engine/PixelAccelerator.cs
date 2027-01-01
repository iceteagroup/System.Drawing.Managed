// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;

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
		set
		{
			current = value;
			DrawingExtras.Used = true;
		}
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

	/// <summary>
	/// Takes the pixels of a bitmap to the GPU, or returns where they already are: from then on its drawing goes to the
	/// canvas, until something reads the pixels.
	/// </summary>
	/// <param name="buffer">The pixels.</param>
	/// <param name="area">The pixels the clip lets through.</param>
	/// <param name="mode">The setting of the Graphics.</param>
	/// <returns>The canvas, or <see langword="null"/> to draw into memory.</returns>
	public abstract PictureCanvas? TryOpen(PixelBuffer buffer, Rectangle area, AcceleratorMode mode);

	/// <summary>
	/// Copies the pixels of a bitmap to the GPU when that is worth it for an image a canvas draws: they stay there for the
	/// next times, until something reads or changes them.
	/// </summary>
	/// <param name="source">The pixels.</param>
	/// <param name="texels">The number of its pixels the image has.</param>
	public abstract void KeepSource(PixelBuffer source, long texels);

	/// <summary>
	/// Returns where the pixels of a bitmap are on the GPU, or takes them there, for an image that the GPU draws faster: the
	/// result stays there until something reads it.
	/// </summary>
	/// <param name="buffer">The pixels.</param>
	/// <param name="sampler">The image.</param>
	/// <param name="region">The device pixels of the image.</param>
	/// <param name="mode">The setting of the Graphics.</param>
	/// <returns>The canvas for this image only, or <see langword="null"/> to draw into memory.</returns>
	public abstract PictureCanvas? TryKeep(PixelBuffer buffer, ImageSampler sampler, Rectangle region, AcceleratorMode mode);

	/// <summary>
	/// Blurs the pixels of a bitmap on the GPU and leaves them there, when they are there already or the GPU is faster.
	/// </summary>
	/// <param name="buffer">The pixels.</param>
	/// <param name="area">The pixels to blur.</param>
	/// <param name="deviation">The standard deviation.</param>
	/// <param name="edge">What the blur reads outside the area.</param>
	/// <param name="tint">A premultiplied colour that replaces those of the pixels (a shadow), or <see langword="null"/>.</param>
	/// <param name="mode">The setting of the call.</param>
	/// <returns><see langword="false"/> when nothing changed.</returns>
	public abstract bool TryBlurRemote(PixelBuffer buffer, Rectangle area, float deviation, BlurEdge edge, uint? tint, AcceleratorMode mode);

	/// <summary>Draws glass over a picture that the GPU has, into a new layer that then stays there.</summary>
	/// <param name="picture">The pixels behind the glass.</param>
	/// <param name="layer">The layer, of the size of the glass, with nothing in it.</param>
	/// <param name="job">The glass.</param>
	/// <returns><see langword="false"/> when nothing changed.</returns>
	public abstract bool TryGlass(PixelBuffer picture, PixelBuffer layer, in GlassJob job);

	/// <summary>Returns the mean brightness of an area of a picture that the GPU has, from 0 to 1, and leaves the picture there.</summary>
	/// <returns><see langword="null"/> when the GPU cannot.</returns>
	public abstract float? TryMeasure(PixelBuffer picture, Rectangle area);

	/// <summary>Prepares showing pictures in a window.</summary>
	public abstract WindowSurface CreateSurface(in WindowTarget target);

	/// <summary>Learns how long an operation took (<see cref="AcceleratorTiming.Stop"/>).</summary>
	/// <param name="timing">The operation.</param>
	/// <param name="milliseconds">The time from the call to the finished pixels.</param>
	public abstract void Record(in AcceleratorTiming timing, double milliseconds);
}
