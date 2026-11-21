// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.Common;

/// <summary>Validates sizes read from untrusted headers against <see cref="CodecLimits"/> before allocating.</summary>
internal static class CodecGuard
{
	/// <summary>
	/// Checks the dimensions of a frame against the limits and throws <see cref="InvalidDataException"/> when they are
	/// not positive or exceed <see cref="CodecLimits.MaxDimension"/>, <see cref="PixelBuffer.MaxDimension"/> or
	/// <see cref="CodecLimits.MaxPixels"/>.
	/// </summary>
	/// <param name="width">The width read from the file.</param>
	/// <param name="height">The height read from the file.</param>
	/// <param name="limits">The limits.</param>
	public static void CheckDimensions(long width, long height, CodecLimits limits)
	{
		int max = Math.Min(limits.MaxDimension, PixelBuffer.MaxDimension);
		if (width <= 0 || height <= 0)
		{
			throw new InvalidDataException("The image has no pixels.");
		}

		if (width > max || height > max || width * height > limits.MaxPixels)
		{
			throw new InvalidDataException("The image is larger than the decoder limits.");
		}
	}

	/// <summary>
	/// Allocates a pixel buffer for a decoded frame after checking its dimensions and the running total of decoded
	/// bytes against the limits.
	/// </summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="layout">The layout.</param>
	/// <param name="limits">The limits.</param>
	/// <param name="totalBytes">The decoded bytes allocated so far for this image; updated.</param>
	/// <returns>The cleared buffer.</returns>
	public static PixelBuffer Allocate(int width, int height, PixelLayout layout, CodecLimits limits, ref long totalBytes)
	{
		CheckDimensions(width, height, limits);
		long size = (long)PixelLayoutInfo.Stride(layout, width) * height;
		totalBytes = checked(totalBytes + size);
		if (totalBytes > limits.MaxTotalBytes || size > ArrayCompat.MaxLength)
		{
			throw new InvalidDataException("The image is larger than the decoder limits.");
		}

		return new PixelBuffer(width, height, layout);
	}

	/// <summary>Throws <see cref="InvalidDataException"/> when a frame count exceeds the limits.</summary>
	/// <param name="frames">The number of frames.</param>
	/// <param name="limits">The limits.</param>
	public static void CheckFrameCount(long frames, CodecLimits limits)
	{
		if (frames > limits.MaxFrames)
		{
			throw new InvalidDataException("The image has more frames than the decoder limits.");
		}
	}
}
