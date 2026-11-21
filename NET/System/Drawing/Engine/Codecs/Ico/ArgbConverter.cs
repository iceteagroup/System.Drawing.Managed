// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.Ico;

/// <summary>
/// Converts the layouts produced by the C1 decoders to Format32bppArgb, for icon frames. A local helper until the
/// pixel stream (P) provides the general conversions; it should then be replaced by them.
/// </summary>
internal static class ArgbConverter
{
	/// <summary>Converts a buffer to Format32bppArgb (returns the same buffer when it already is).</summary>
	/// <param name="source">The pixels.</param>
	/// <param name="xByteIsAlpha">For Format32bppRgb: treat the fourth byte as alpha (icon XOR images).</param>
	/// <returns>The 32bppArgb pixels, with the source resolution.</returns>
	public static PixelBuffer ToArgb32(PixelBuffer source, bool xByteIsAlpha = false)
	{
		if (source.Layout == PixelLayout.Format32bppArgb)
		{
			return source;
		}

		PixelBuffer result = new(source.Width, source.Height, PixelLayout.Format32bppArgb) { DpiX = source.DpiX, DpiY = source.DpiY };
		uint[] palette = source.Palette ?? Array.Empty<uint>();
		int bits = PixelLayoutInfo.BitsPerPixel(source.Layout);
		for (int y = 0; y < source.Height; y++)
		{
			ReadOnlySpan<byte> src = source.Row(y);
			Span<byte> dst = result.Row(y);
			for (int x = 0; x < source.Width; x++)
			{
				uint argb;
				switch (source.Layout)
				{
					case PixelLayout.Format1bppIndexed:
					case PixelLayout.Format4bppIndexed:
					case PixelLayout.Format8bppIndexed:
					{
						int bit = x * bits;
						int index = (src[bit >> 3] >> (8 - bits - (bit & 7))) & ((1 << bits) - 1);
						argb = index < palette.Length ? palette[index] : 0xFF000000u;
						break;
					}

					case PixelLayout.Format16bppRgb555:
					case PixelLayout.Format16bppArgb1555:
					{
						int v = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(x * 2));
						uint a = source.Layout == PixelLayout.Format16bppRgb555 || (v & 0x8000) != 0 ? 0xFF000000u : 0;
						argb = a | ((uint)Expand5(v >> 10) << 16) | ((uint)Expand5(v >> 5) << 8) | Expand5(v);
						break;
					}

					case PixelLayout.Format16bppRgb565:
					{
						int v = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(x * 2));
						int g = (v >> 5) & 63;
						argb = 0xFF000000u | ((uint)Expand5(v >> 11) << 16) | ((uint)((g << 2) | (g >> 4)) << 8) | Expand5(v);
						break;
					}

					case PixelLayout.Format24bppRgb:
						argb = 0xFF000000u | ((uint)src[(x * 3) + 2] << 16) | ((uint)src[(x * 3) + 1] << 8) | src[x * 3];
						break;

					case PixelLayout.Format32bppRgb:
						argb = BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(x * 4));
						if (!xByteIsAlpha)
						{
							argb |= 0xFF000000u;
						}

						break;

					case PixelLayout.Format32bppPArgb:
					{
						uint v = BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(x * 4));
						uint a = v >> 24;
						argb = v & 0xFF000000u;
						for (int shift = 0; shift < 24; shift += 8)
						{
							uint c = (v >> shift) & 0xFF;
							argb |= (a == 0 ? 0 : Math.Min(255, ((c * 255) + (a / 2)) / a)) << shift;
						}

						break;
					}

					case PixelLayout.Format48bppRgb:
					case PixelLayout.Format64bppArgb:
					case PixelLayout.Format64bppPArgb:
					{
						int size = bits / 8;
						ReadOnlySpan<byte> s = src.Slice(x * size);
						int a = size == 8 ? Math.Min((int)BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(6)), WideSamples.One) : WideSamples.One;
						argb = (uint)(((a * 255) + (WideSamples.One / 2)) / WideSamples.One) << 24;
						for (int c = 0; c < 3; c++)
						{
							int v = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(c * 2));
							if (source.Layout == PixelLayout.Format64bppPArgb)
							{
								v = a == 0 ? 0 : Math.Min(WideSamples.One, ((v * WideSamples.One) + (a / 2)) / a);
							}

							argb |= (uint)((WideSamples.WideToColor16((ushort)v) + 128) / 257) << (c * 8);
						}

						break;
					}

					default:
						throw new NotSupportedException($"Conversion of {source.Layout} is not supported.");
				}

				BinaryPrimitives.WriteUInt32LittleEndian(dst.Slice(x * 4), argb);
			}
		}

		return result;
	}

	private static byte Expand5(int v)
	{
		v &= 31;
		return (byte)((v << 3) | (v >> 2));
	}
}
