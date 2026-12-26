// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Pixels;
using System.Drawing.Pdf.Engine.Imaging.Codecs;

namespace System.Drawing.Engine.Codecs.Jpeg2000;

/// <summary>
/// Decodes JPEG 2000 images (ITU-T T.800): JP2 and JPX files and raw codestreams (J2K, J2C), with the decoder of the PDF
/// engine (<see cref="JpxDecoder"/>).
/// </summary>
/// <remarks>
/// <para>The output has 8 bits per channel: <see cref="PixelLayout.Format32bppArgb"/> when the file declares an opacity
/// channel, else <see cref="PixelLayout.Format24bppRgb"/>. Deeper samples are scaled from their full range. Gray, sRGB,
/// YCbCr, CMYK (converted without a profile, like CMYK JPEG files) and Lab images are converted to RGB. Of an image
/// with other channels (bands of satellite pictures) the first three are shown as RGB, or the first as gray when there are two.</para>
/// <para>A truncated file shows what it holds, as JPEG files do. The ICC profile is a property item, and the capture
/// resolution (or the display resolution) sets the resolution of the image.</para>
/// </remarks>
internal static class Jpeg2000Decoder
{
	private const uint BoxHeader = 0x6A703268; // jp2h
	private const uint BoxResolution = 0x72657320; // res
	private const uint BoxCapture = 0x72657363; // resc
	private const uint BoxDisplay = 0x72657364; // resd

	/// <summary>Gets the signature box every JP2 file starts with (T.800, I.5.1).</summary>
	private static ReadOnlySpan<byte> Signature => new byte[] { 0, 0, 0, 12, 0x6A, 0x50, 0x20, 0x20, 0x0D, 0x0A, 0x87, 0x0A };

	/// <summary>Returns whether <paramref name="data"/> starts like a JP2 file or a codestream (SOC and SIZ markers).</summary>
	/// <param name="data">The first bytes of the file.</param>
	/// <returns><c>true</c> for JPEG 2000.</returns>
	public static bool IsJpeg2000(ReadOnlySpan<byte> data)
		=> data.StartsWith(Signature) || (data.Length >= 4 && data[0] == 0xFF && data[1] == 0x4F && data[2] == 0xFF && data[3] == 0x51);

	/// <summary>Decodes an image.</summary>
	/// <param name="data">The file.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <returns>The image, with one frame.</returns>
	/// <exception cref="InvalidDataException">The data is not a valid JPEG 2000 image or exceeds the limits.</exception>
	public static DecodedImage Decode(byte[] data, CodecLimits? limits = null)
	{
		Arguments.ThrowIfNull(data);
		limits ??= CodecLimits.Default;
		if (!IsJpeg2000(data) || !JpxDecoder.TryReadHeader(data, out int width, out int height, out int channels, out _, out _))
		{
			throw new InvalidDataException("Not a JPEG 2000 image.");
		}

		CodecGuard.CheckDimensions(width, height, limits);
		if ((long)width * height * channels > limits.MaxTotalBytes)
		{
			throw new InvalidDataException("The image is larger than the decoder limits.");
		}

		if (JpxDecoder.Decode(data) is not { DecodedTiles: > 0 } source)
		{
			throw new InvalidDataException("The JPEG 2000 image cannot be decoded.");
		}

		DecodedImage image = new() { RawFormat = RawFormats.Jpeg2000 };
		if (source.IccProfile is { Length: > 0 } profile)
		{
			image.Properties.Add(new PropertyEntry(PropertyTags.IccProfile, PropertyTags.TypeByte, profile));
		}

		long total = 0;
		PixelLayout layout = source.AlphaChannel >= 0 ? PixelLayout.Format32bppArgb : PixelLayout.Format24bppRgb;
		PixelBuffer pixels = CodecGuard.Allocate(source.Width, source.Height, layout, limits, ref total);
		for (int y = 0; y < source.Height; y++)
		{
			ConvertRow(source, source.Data.AsSpan(y * source.Width * source.Components, source.Width * source.Components), pixels.Row(y));
		}

		if (ReadResolution(data) is { } resolution)
		{
			pixels.DpiX = resolution.X;
			pixels.DpiY = resolution.Y;
		}

		image.Frames.Add(new DecodedFrame(pixels));
		return image;
	}

	private static void ConvertRow(JpxImage image, ReadOnlySpan<byte> samples, Span<byte> row)
	{
		int channels = image.Components;

		// The opacity channel follows the colors, in the order the decoder gives them.
		int alpha = image.AlphaChannel;
		int colors = alpha >= 0 ? alpha : channels;
		bool cmyk = image.ColorSpace == JpxColorSpace.Cmyk && colors >= 4;
		bool lab = image.ColorSpace == JpxColorSpace.Lab && colors >= 3;
		bool ycc = colors >= 3 && (image.ColorSpace == JpxColorSpace.Ycc || (image.ColorSpace == JpxColorSpace.Unknown && image.HasSubsampledChroma));
		int size = alpha >= 0 ? 4 : 3;
		for (int s = 0, o = 0; s < samples.Length; s += channels, o += size)
		{
			byte r = samples[s];
			byte g = r;
			byte b = r;
			if (colors >= 3)
			{
				g = samples[s + 1];
				b = samples[s + 2];
				if (cmyk)
				{
					int light = 255 - samples[s + 3];
					r = (byte)((((255 - r) * light) + 127) / 255);
					g = (byte)((((255 - g) * light) + 127) / 255);
					b = (byte)((((255 - b) * light) + 127) / 255);
				}
				else if (lab)
				{
					// The default ranges and offsets of T.801, M.11.7.4: a* spans 170 from -85, b* spans 200 from -75.
					(r, g, b) = LabColor.ToSrgb(r * (100 / 255.0), (g - 128) * (170 / 255.0), (b - 96) * (200 / 255.0));
				}
				else if (ycc)
				{
					double luma = r;
					double cb = g - 128;
					double cr = b - 128;
					r = ToByte(luma + (1.402 * cr));
					g = ToByte(luma - (0.344136 * cb) - (0.714136 * cr));
					b = ToByte(luma + (1.772 * cb));
				}
			}

			if (alpha >= 0)
			{
				byte a = samples[s + alpha];
				row[o + 3] = a;
				if (image.AlphaPremultiplied && a is > 0 and < 255)
				{
					r = (byte)Math.Min(255, ((r * 255) + (a / 2)) / a);
					g = (byte)Math.Min(255, ((g * 255) + (a / 2)) / a);
					b = (byte)Math.Min(255, ((b * 255) + (a / 2)) / a);
				}
			}

			row[o] = b;
			row[o + 1] = g;
			row[o + 2] = r;
		}
	}

	private static byte ToByte(double value) => (byte)MathCompat.Clamp((int)Math.Round(value), 0, 255);

	/// <summary>Reads the resolution box of a JP2 file (T.800, I.5.3.7) in dots per inch, or returns <c>null</c>.</summary>
	private static (float X, float Y)? ReadResolution(ReadOnlySpan<byte> data)
	{
		if (!data.StartsWith(Signature))
		{
			return null;
		}

		ReadOnlySpan<byte> resolution = FindBox(FindBox(data, BoxHeader), BoxResolution);
		ReadOnlySpan<byte> value = FindBox(resolution, BoxCapture);
		if (value.Length < 10)
		{
			value = FindBox(resolution, BoxDisplay);
		}

		if (value.Length < 10)
		{
			return null;
		}

		// Vertical and horizontal pixels per meter: numerators and denominators, then the exponents of 10.
		float y = ToDpi(value, 0, 8);
		float x = ToDpi(value, 4, 9);
		return x is > 0 and < 1e6f && y is > 0 and < 1e6f ? (x, y) : null;
	}

	private static float ToDpi(ReadOnlySpan<byte> value, int fraction, int exponent)
	{
		int denominator = BinaryPrimitives.ReadUInt16BigEndian(value.Slice(fraction + 2));
		return denominator == 0 ? 0 : (float)(BinaryPrimitives.ReadUInt16BigEndian(value.Slice(fraction)) / (double)denominator * Math.Pow(10, (sbyte)value[exponent]) * 0.0254);
	}

	/// <summary>Returns the content of the first box of a type, or an empty span.</summary>
	private static ReadOnlySpan<byte> FindBox(ReadOnlySpan<byte> boxes, uint type)
	{
		while (boxes.Length >= 8)
		{
			ulong length = BinaryPrimitives.ReadUInt32BigEndian(boxes);
			int header = 8;
			if (length == 1 && boxes.Length >= 16)
			{
				length = BinaryPrimitives.ReadUInt64BigEndian(boxes.Slice(8));
				header = 16;
			}

			if (length == 0 || length > (ulong)boxes.Length)
			{
				length = (ulong)boxes.Length;
			}

			if (length < (ulong)header)
			{
				break;
			}

			if (BinaryPrimitives.ReadUInt32BigEndian(boxes.Slice(4)) == type)
			{
				return boxes.Slice(header, (int)length - header);
			}

			boxes = boxes.Slice((int)length);
		}

		return default;
	}
}
