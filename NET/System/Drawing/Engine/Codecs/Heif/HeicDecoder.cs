// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Pixels;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Codecs.Heif;

/// <summary>
/// Decodes HEIC images (HEVC image items in a HEIF file) with the decoder of the operating system: SDM does not
/// decode HEVC itself (HEVC is covered by patent licensing).
/// </summary>
/// <remarks>
/// <para>
/// The system decoders: Windows Imaging Component on Windows (with the HEIF Image Extensions and the HEVC Video
/// Extensions installed), ImageIO on macOS and iOS, the NDK image decoder (<c>AImageDecoder</c>, Android 11 and later)
/// on Android, and libheif (libheif.so.1 with an HEVC decoder plugin, such as libde265) on Linux and FreeBSD. Where none
/// is available the image throws <see cref="NotSupportedException"/> with the reason.
/// </para>
/// <para>
/// SDM reads the container itself: the display transforms (clean aperture, rotation, mirroring) are applied by SDM to
/// the image the system decodes without them (libheif, WIC, ImageIO), as for AVIF; Android's decoder applies them
/// itself. The ICC profile and the Exif metadata become property items.
/// </para>
/// </remarks>
internal static class HeicDecoder
{
	/// <summary>Decodes the primary image of a HEIC file already read.</summary>
	/// <param name="data">The file.</param>
	/// <param name="file">The container.</param>
	/// <param name="limits">The limits.</param>
	/// <returns>The image.</returns>
	public static DecodedImage Decode(byte[] data, HeifFile file, CodecLimits limits)
	{
		HeifItem primary = file.Items[file.PrimaryItemId];
		if (primary.Size.Width > 0 && primary.Size.Height > 0)
		{
			CodecGuard.CheckDimensions(primary.Size.Width, primary.Size.Height, limits);
		}

		bool hasAlpha = file.AlphaOf(primary) is not null;
		(uint[] argb, int width, int height, bool transformed) = DecodeWithSystem(data);

		// ImageIO converts the colors to sRGB as it draws; the other system decoders give the colors of the file.
#if NETFRAMEWORK
		const bool srgb = false;
#else
		bool srgb = OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsTvOS();
#endif
		CodecGuard.CheckDimensions(width, height, limits);
		if (!transformed)
		{
			if (primary.CleanAperture is { } clap && clap.Crop(new Size(width, height)) is { } crop)
			{
				argb = AvifDecoder.Crop(argb, width, crop);
				width = crop.Width;
				height = crop.Height;
			}

			for (int i = 0; i < primary.Rotation; i++)
			{
				argb = AvifDecoder.RotateAnticlockwise(argb, width, height);
				(width, height) = (height, width);
			}

			if (primary.Mirror >= 0)
			{
				AvifDecoder.Mirror(argb, width, height, primary.Mirror);
			}
		}

		long total = 0;
		PixelBuffer buffer = CodecGuard.Allocate(width, height, hasAlpha ? PixelLayout.Format32bppArgb : PixelLayout.Format24bppRgb, limits, ref total);
		AvifDecoder.Write(argb, width, height, buffer);
		var image = new DecodedImage { RawFormat = RawFormats.Heif };
		image.Frames.Add(new DecodedFrame(buffer));
		if (primary.IccProfile is { } icc)
		{
			image.Properties.Add(new PropertyEntry(PropertyTags.IccProfile, PropertyTags.TypeByte, icc));
		}
		else if (primary.Color is { } color)
		{
			image.Cicp = (color.Primaries, color.Transfer);
		}

		image.ColorManaged = srgb;
		if (file.ExifOf(primary) is { } exif)
		{
			JpegExif.Read(exif, image.Properties);
		}

		return image;
	}

	/// <summary>Decodes the file with the system decoder: ARGB pixels, size, and whether the transforms are applied.</summary>
	private static (uint[] Argb, int Width, int Height, bool Transformed) DecodeWithSystem(byte[] data)
	{
#if NETFRAMEWORK
		return WicHeic.Decode(data);
#else
		if (OperatingSystem.IsWindows())
		{
			return WicHeic.Decode(data);
		}

		if (OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsTvOS())
		{
			return ImageIoHeic.Decode(data);
		}

		if (OperatingSystem.IsAndroid())
		{
			return AndroidHeic.Decode(data);
		}

		if (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD())
		{
			return LibHeif.Decode(data);
		}

		throw new NotSupportedException($"HEIC images (HEVC) are decoded by the operating system, and {RuntimeInformation.OSDescription} has no HEIC decoder SDM can use.");
#endif
	}

	/// <summary>Packs straight RGBA rows (R, G, B, A bytes) into ARGB values.</summary>
	internal static unsafe uint[] FromRgba(byte* pixels, int width, int height, long stride)
	{
		uint[] argb = new uint[(long)width * height];
		for (int y = 0; y < height; y++)
		{
			byte* row = pixels + (y * stride);
			for (int x = 0; x < width; x++)
			{
				byte* p = row + (x * 4);
				argb[(y * width) + x] = ((uint)p[3] << 24) | ((uint)p[0] << 16) | ((uint)p[1] << 8) | p[2];
			}
		}

		return argb;
	}

	/// <summary>Packs straight BGRA rows into ARGB values.</summary>
	internal static unsafe uint[] FromBgra(byte* pixels, int width, int height, long stride)
	{
		uint[] argb = new uint[(long)width * height];
		for (int y = 0; y < height; y++)
		{
			byte* row = pixels + (y * stride);
			for (int x = 0; x < width; x++)
			{
				byte* p = row + (x * 4);
				argb[(y * width) + x] = ((uint)p[3] << 24) | ((uint)p[2] << 16) | ((uint)p[1] << 8) | p[0];
			}
		}

		return argb;
	}
}
