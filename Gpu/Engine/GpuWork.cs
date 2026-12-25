// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Gpu;

/// <summary>The kinds of operations, each with a speed of its own on the CPU and on the GPU.</summary>
internal enum GpuOperation
{
	Blur,
	Shadow,
	Resize,
	Rotate,
	RotateBilinear,
}

/// <summary>How much an operation has to do, in the units its time is proportional to.</summary>
/// <param name="Operation">The kind.</param>
/// <param name="Pixels">The pixels of the result.</param>
/// <param name="CpuUnits">The work on the CPU.</param>
/// <param name="Bytes">The bytes copied to the GPU and back.</param>
/// <param name="ShaderUnits">The work of the shaders.</param>
internal readonly record struct GpuWork(GpuOperation Operation, double Pixels, double CpuUnits, double Bytes, double ShaderUnits)
{
	/// <summary>Describes a blur, of colours or only of the alpha of a shadow.</summary>
	public static GpuWork Blur(Size size, bool shadow)
	{
		double pixels = (double)size.Width * size.Height;
		return new GpuWork(shadow ? GpuOperation.Shadow : GpuOperation.Blur, pixels, pixels, pixels * (shadow ? 2 : 8), pixels);
	}

	/// <summary>Describes a resampled image.</summary>
	/// <param name="operation">The kind.</param>
	/// <param name="region">The pixels of the result.</param>
	/// <param name="source">The texels copied.</param>
	/// <param name="covered">The pixels the image covers in the region.</param>
	/// <param name="pixelCost">The cost of a covered pixel on the CPU (ImageSampler.PixelCost).</param>
	/// <param name="tapsX">The texels per pixel of the horizontal kernel.</param>
	/// <param name="tapsY">The texels per pixel of the vertical kernel.</param>
	public static GpuWork Image(GpuOperation operation, Size region, Size source, double covered, int pixelCost, int tapsX, int tapsY)
	{
		double pixels = (double)region.Width * region.Height, texels = (double)source.Width * source.Height;
		double shader = operation switch
		{
			GpuOperation.Resize => ((double)source.Width * region.Height * tapsY) + (pixels * tapsX),
			GpuOperation.Rotate => covered * tapsX * tapsY,
			_ => pixels,
		};
		return new GpuWork(operation, pixels, covered * pixelCost, (pixels + texels) * 4, shader);
	}
}
