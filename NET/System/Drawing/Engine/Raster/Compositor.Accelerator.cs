// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Raster;

/// <summary>Fills with an image that a <see cref="PixelAccelerator"/> resampled.</summary>
internal sealed partial class Compositor
{
	/// <summary>
	/// Resamples the image with the accelerator and blends it as any fill, so the edges, the clip and the compositing
	/// modes stay the same.
	/// </summary>
	/// <returns><see langword="false"/> when nothing was drawn.</returns>
	private bool TryFillAccelerated(PixelAccelerator accelerator, Polygon polygon, ImageSampler sampler, Rectangle bounds, AcceleratorMode mode, bool antialias, float pixelCenter, out AcceleratorTiming timing)
	{
		timing = default;
		if ((long)bounds.Width * bounds.Height > int.MaxValue / 4)
		{
			return false;
		}

		uint[] pixels = ArrayBuffers<uint>.Rent(bounds.Width * bounds.Height);
		try
		{
			if (!accelerator.TryResample(sampler, bounds, pixels, mode, out timing))
			{
				return false;
			}

			this.SetSource(new ResampledSource(pixels, bounds));
			this.Rasterize(polygon, antialias, pixelCenter);
			return true;
		}
		finally
		{
			ArrayBuffers<uint>.Return(pixels);
		}
	}

	/// <summary>Pixels computed in advance for the whole area of a fill.</summary>
	private sealed class ResampledSource : IPaintSource
	{
		private readonly uint[] pixels;
		private readonly Rectangle bounds;

		public ResampledSource(uint[] pixels, Rectangle bounds)
		{
			this.pixels = pixels;
			this.bounds = bounds;
		}

		public bool IsOpaque => false;

		public void GetSpan(int x, int y, Span<uint> destination)
			=> this.pixels.AsSpan(((y - this.bounds.Y) * this.bounds.Width) + x - this.bounds.X, destination.Length).CopyTo(destination);
	}
}
