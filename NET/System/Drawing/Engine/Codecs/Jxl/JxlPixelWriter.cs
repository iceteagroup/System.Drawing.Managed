// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Pixels;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>Turns the floating point planes of a JPEG XL frame into pixels of 8 bits per channel.</summary>
internal static unsafe class JxlPixelWriter
{
	private const int ColorChannels = 3;

	/// <summary>The smallest alpha that associated colors are divided by.</summary>
	private const float MinAlpha = 1f / (1 << 26);

	/// <summary>Writes a frame: its colors aren't associated with alpha any more, and the orientation is applied.</summary>
	/// <param name="image">The image headers.</param>
	/// <param name="planes">The planes; the color planes may be changed.</param>
	/// <param name="limits">The limits.</param>
	/// <param name="totalBytes">The decoded bytes so far; updated.</param>
	/// <returns>The pixels.</returns>
	public static PixelBuffer Write(JxlImageHeader image, JxlPlane[] planes, CodecLimits limits, ref long totalBytes)
	{
		int alphaIndex = Array.FindIndex(image.ExtraChannels, c => c.Type == JxlExtraChannelType.Alpha);
		JxlPlane? alpha = alphaIndex >= 0 ? planes[ColorChannels + alphaIndex] : null;
		bool isAssociated = alphaIndex >= 0 && image.ExtraChannels[alphaIndex].AlphaAssociated;
		int blackIndex = image.IsCmyk ? Array.FindIndex(image.ExtraChannels, c => c.Type == JxlExtraChannelType.Black) : -1;
		JxlPlane? black = blackIndex >= 0 ? planes[ColorChannels + blackIndex] : null;

		int width = planes[0].Width;
		int height = planes[0].Height;
		bool isTransposed = image.Orientation >= 5;
		PixelLayout layout = alpha is not null ? PixelLayout.Format32bppArgb : PixelLayout.Format24bppRgb;
		PixelBuffer pixels = CodecGuard.Allocate(isTransposed ? height : width, isTransposed ? width : height, layout, limits, ref totalBytes);

		int step = alpha is not null ? 4 : 3;
		bool flipX = image.Orientation is 2 or 3 or 7 or 8;
		bool flipY = image.Orientation is 3 or 4 or 6 or 7;
		ParallelRows.For(0, height, width * 2L, () => new uint[width + Vector<uint>.Count], (y, line) =>
		{
			WriteLine(planes, alpha, isAssociated, black, y, line);
			int row = flipY ? height - 1 - y : y;
			if (isTransposed)
			{
				for (int x = 0; x < width; x++)
				{
					WritePixel(pixels.Row(flipX ? width - 1 - x : x).Slice(row * step), line[x], step);
				}

				return;
			}

			if (flipX)
			{
				Array.Reverse(line, 0, width);
			}

			Span<byte> target = pixels.Row(row);
			if (step == 4)
			{
				MemoryMarshal.AsBytes(line.AsSpan(0, width)).CopyTo(target);
				return;
			}

			// Four bytes are written per pixel and the last one is overwritten by the next pixel.
			for (int x = 0; x < width - 1; x++)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(target.Slice(x * 3), line[x]);
			}

			WritePixel(target.Slice((width - 1) * 3), line[width - 1], step);
		});
		return pixels;
	}

	private static void WritePixel(Span<byte> target, uint pixel, int step)
	{
		target[2] = (byte)(pixel >> 16);
		target[1] = (byte)(pixel >> 8);
		target[0] = (byte)pixel;
		if (step == 4)
		{
			target[3] = (byte)(pixel >> 24);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector<int> ToByte(Vector<float> value) =>
		Vector.ConvertToInt32((Vector.Min(Vector.Max(value, Vector<float>.Zero), Vector<float>.One) * 255f) + new Vector<float>(0.5f)) & new Vector<int>(255);

	/// <summary>Writes a row as pixels with the bytes B, G, R and A from the lowest one.</summary>
	private static void WriteLine(JxlPlane[] planes, JxlPlane? alpha, bool isAssociated, JxlPlane? black, int y, uint[] line)
	{
		int width = planes[0].Width;
		int start = planes[0].Start(y);
		int alphaStart = alpha?.Start(y) ?? 0;
		int blackStart = black?.Start(y) ?? 0;
		fixed (float* red = planes[0].Samples, green = planes[1].Samples, blue = planes[2].Samples, alphas = alpha?.Samples, blacks = black?.Samples)
		{
			fixed (uint* target = line)
			{
				for (int x = 0; x < width; x += Vector<float>.Count)
				{
					Vector<float> r = JxlPlane.Load(red + start + x);
					Vector<float> g = JxlPlane.Load(green + planes[1].Start(y) + x);
					Vector<float> b = JxlPlane.Load(blue + planes[2].Start(y) + x);
					if (blacks != null)
					{
						Vector<float> k = JxlPlane.Load(blacks + blackStart + x);
						r *= k;
						g *= k;
						b *= k;
					}

					Vector<int> pixels = Vector<int>.Zero;
					if (alphas != null)
					{
						Vector<float> a = JxlPlane.Load(alphas + alphaStart + x);
						if (isAssociated)
						{
							Vector<float> scale = Vector<float>.One / Vector.Max(new Vector<float>(MinAlpha), a);
							r *= scale;
							g *= scale;
							b *= scale;
						}

						pixels = ToByte(a);
					}

					pixels = (pixels * 256) + ToByte(r);
					pixels = (pixels * 256) + ToByte(g);
					pixels = (pixels * 256) + ToByte(b);
					Unsafe.WriteUnaligned(target + x, pixels);
				}
			}
		}
	}
}
