// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Memory;
using System.Numerics;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Pixels;

/// <summary>What a <see cref="PixelAccelerator"/> needs to sample like this class.</summary>
internal sealed partial class ImageSampler
{
	/// <summary>Describes the sampling for an accelerator.</summary>
	/// <param name="kernel">The kernel.</param>
	/// <returns>
	/// <see langword="false"/> for what accelerators do not cover: nearest neighbour, bilinear draws without rotation or
	/// skew (faster than any copy), texels outside the source other than transparent, and large reductions, which average
	/// boxes first.
	/// </returns>
	public bool TryDescribe(out SamplerKernel kernel)
	{
		bool bilinear = this.filter == Filter.Bilinear;
		if ((bilinear ? this.axisAligned : this.filter is not (Filter.Bicubic or Filter.HighQualityBilinear or Filter.HighQualityBicubic))
			|| this.wrap != WrapModeKind.Clamp || this.border != 0
			|| this.texWidth == 0 || this.texHeight == 0
			|| (this.separable && (this.boxX > 1 || this.boxY > 1)))
		{
			kernel = default;
			return false;
		}

		bool prefilter = this.filter != Filter.Bicubic && !bilinear;
		kernel = new SamplerKernel(
			bilinear,
			this.filter == Filter.HighQualityBilinear,
			this.axisAligned,
			prefilter ? Math.Max(1, this.scaleX) : 1,
			prefilter ? Math.Max(1, this.scaleY) : 1,
			new Size(this.texWidth, this.texHeight),
			this.matrix,
			this.PixelCost);
		return true;
	}

	/// <summary>Returns the texel coordinates of a device pixel, as <see cref="Sample(int, int, Span{uint})"/> computes them.</summary>
	/// <param name="x">The device column.</param>
	/// <param name="y">The device row.</param>
	/// <returns>The coordinates: whole numbers are the centres of texels.</returns>
	public (double U, double V) TexelAt(int x, int y)
	{
		double px = x + (double)this.offset;
		double py = y + (double)this.offset;
		Matrix3x2 m = this.matrix;
		return (
			(px * m.M11) + (py * m.M21) + m.M31 - this.offset - this.originX,
			(px * m.M12) + (py * m.M22) + m.M32 - this.offset - this.originY);
	}

	/// <summary>
	/// Returns all texels as premultiplied ARGB: the source's own memory, or a converted copy.
	/// </summary>
	/// <param name="origin">The index of the first texel.</param>
	/// <param name="pitch">The texels from one row to the next.</param>
	/// <param name="rented">The array to give back to <see cref="ArrayBuffers{T}"/> afterwards, if any.</param>
	/// <returns>The texels.</returns>
	public ReadOnlySpan<uint> Texels(out int origin, out int pitch, out byte[]? rented)
	{
		rented = null;
		if (this.directBytes == 0 && this.texData.Length != 0)
		{
			origin = this.texOrigin;
			pitch = this.texPitch;
			return MemoryMarshal.Cast<byte, uint>(this.texData.AsSpan());
		}

		origin = 0;
		pitch = this.texWidth;
		rented = CopyTexels((this.lazySource ?? this.liveSource)!, this.lazyAdjust, this.originX, this.originY, this.texWidth, this.texHeight);
		return MemoryMarshal.Cast<byte, uint>(rented.AsSpan());
	}
}
