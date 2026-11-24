// Copyright (c) Ice Tea Group LLC.

using System.Numerics;

namespace System.Drawing.Interop.Screen;

/// <summary>
/// Converts the pixels of an X11 <c>ZPixmap</c> image of a TrueColor or DirectColor visual (16, 24 or 32 bits per
/// pixel, either byte order, any channel masks) to opaque <c>Format32bppArgb</c> values.
/// </summary>
internal readonly struct X11Pixels
{
	private readonly Channel red;
	private readonly Channel green;
	private readonly Channel blue;
	private readonly int bytesPerPixel;
	private readonly bool msbFirst;

	/// <summary>Initializes a new instance of the <see cref="X11Pixels"/> struct.</summary>
	/// <param name="bitsPerPixel">The bits per pixel of the image (<c>bits_per_pixel</c>).</param>
	/// <param name="msbFirst">Whether the image is big-endian (<c>byte_order == MSBFirst</c>).</param>
	/// <param name="redMask">The red mask (<c>red_mask</c>).</param>
	/// <param name="greenMask">The green mask (<c>green_mask</c>).</param>
	/// <param name="blueMask">The blue mask (<c>blue_mask</c>).</param>
	/// <exception cref="PlatformNotSupportedException">The format is not a true color format.</exception>
	public X11Pixels(int bitsPerPixel, bool msbFirst, ulong redMask, ulong greenMask, ulong blueMask)
	{
		if (bitsPerPixel is not (16 or 24 or 32) || redMask == 0 || greenMask == 0 || blueMask == 0
			|| redMask > uint.MaxValue || greenMask > uint.MaxValue || blueMask > uint.MaxValue)
		{
			throw new PlatformNotSupportedException(
				$"CopyFromScreen supports X11 screens with a TrueColor or DirectColor visual of 16, 24 or 32 bits per pixel; this screen has {bitsPerPixel} bits per pixel (masks {redMask:X}, {greenMask:X}, {blueMask:X}).");
		}

		this.bytesPerPixel = bitsPerPixel / 8;
		this.msbFirst = msbFirst;
		this.red = new Channel((uint)redMask);
		this.green = new Channel((uint)greenMask);
		this.blue = new Channel((uint)blueMask);
	}

	/// <summary>Converts the rows of an image.</summary>
	/// <param name="source">The image data, from its first row.</param>
	/// <param name="bytesPerLine">The bytes per row of the image (<c>bytes_per_line</c>).</param>
	/// <param name="width">The pixels per row to convert.</param>
	/// <param name="height">The rows to convert.</param>
	/// <param name="destination">The converted pixels.</param>
	/// <param name="destinationStride">The pixels per row of <paramref name="destination"/>.</param>
	public void Convert(ReadOnlySpan<byte> source, int bytesPerLine, int width, int height, Span<uint> destination, int destinationStride)
	{
		for (int y = 0; y < height; y++)
		{
			ReadOnlySpan<byte> row = source.Slice(y * bytesPerLine, width * this.bytesPerPixel);
			Span<uint> output = destination.Slice(y * destinationStride, width);
			for (int x = 0; x < width; x++)
			{
				uint pixel = this.Read(row.Slice(x * this.bytesPerPixel, this.bytesPerPixel));
				output[x] = 0xFF000000 | (this.red.Expand(pixel) << 16) | (this.green.Expand(pixel) << 8) | this.blue.Expand(pixel);
			}
		}
	}

	private uint Read(ReadOnlySpan<byte> p)
	{
		uint value = 0;
		if (this.msbFirst)
		{
			for (int i = 0; i < p.Length; i++)
			{
				value = (value << 8) | p[i];
			}
		}
		else
		{
			for (int i = p.Length - 1; i >= 0; i--)
			{
				value = (value << 8) | p[i];
			}
		}

		return value;
	}

	/// <summary>A channel of a pixel: its mask, and how its value scales to 8 bits.</summary>
	private readonly struct Channel
	{
		private readonly uint mask;
		private readonly int shift;
		private readonly int bits;
		private readonly uint max;

		public Channel(uint mask)
		{
			this.mask = mask;
			this.shift = BitOperations.TrailingZeroCount(mask);
			this.bits = BitOperations.PopCount(mask);
			this.max = (mask >> this.shift) & (this.bits >= 32 ? uint.MaxValue : (1U << this.bits) - 1);
		}

		/// <summary>Returns the 8-bit value of the channel: the top 8 bits of wider channels, narrower ones scaled
		/// to 0-255 with rounding (5 bits: 31 is 255, 16 is 132).</summary>
		public uint Expand(uint pixel)
		{
			uint v = (pixel & this.mask) >> this.shift;
			if (this.bits >= 8)
			{
				return v >> (this.bits - 8);
			}

			return ((v * 255) + (this.max / 2)) / this.max;
		}
	}
}
