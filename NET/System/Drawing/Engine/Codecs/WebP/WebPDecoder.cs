// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Pixels;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>
/// Decodes WebP files (RFC 9649): the simple lossy ('VP8 ') and lossless ('VP8L') formats and the extended format
/// ('VP8X') with alpha ('ALPH'), animation ('ANIM'/'ANMF'), ICC profile, EXIF and XMP.
/// </summary>
/// <remarks>
/// <para><b>Pixel formats.</b> GDI+ has no WebP codec, so the baseline is SDM's current behaviour (observed with
/// 4.2 on this machine): a lossless image is <see cref="PixelLayout.Format32bppArgb"/> even when it is opaque, a lossy
/// image is <see cref="PixelLayout.Format24bppRgb"/> unless it has an 'ALPH' chunk (or the 'VP8X' alpha flag), and an
/// animation is one 32bpp ARGB canvas per frame. GDI+ parity: unverified (no GDI+ reference exists; a lossy 'VP8X'
/// file with the alpha flag but no 'ALPH' chunk is treated as having alpha).</para>
/// <para><b>Animation.</b> Frames are composited eagerly, like the GIF decoder: the canvas starts fully transparent,
/// each frame is alpha-blended (blending method 0, non-premultiplied formula of RFC 9649 section 2.7.1.1 in sRGB
/// space) or copied (method 1) at (2 × Frame X, 2 × Frame Y), and a frame with disposal method 1 clears its rectangle
/// to transparent after it was shown. GDI+ parity: unverified (the 'ANIM' background colour is treated as a hint and
/// not used, as browsers do; blending is not linearized).</para>
/// <para><b>Properties.</b> 0x8773 ICC profile (BYTE) from 'ICCP'; the EXIF tags of an 'EXIF' chunk; for an animation
/// 0x5100 FrameDelay (one LONG per frame, in 1/100 s as for GIF; <see cref="DecodedFrame.DelayMilliseconds"/> is exact)
/// and 0x5101 LoopCount (SHORT). XMP has no GDI+ property id and is only available in <see cref="WebPMetadata.Xmp"/>.</para>
/// <para><b>Limits.</b> Every chunk size is checked against the file, every image size against
/// <see cref="CodecLimits"/>, and the frame count and total decoded size before any canvas is allocated. Malformed
/// data throws <see cref="InvalidDataException"/>.</para>
/// </remarks>
internal static class WebPDecoder
{
	/// <summary>FourCC 'VP8 ' (lossy bit stream).</summary>
	public const uint ChunkVp8 = 0x20385056;

	/// <summary>FourCC 'VP8L' (lossless bit stream).</summary>
	public const uint ChunkVp8L = 0x4C385056;

	/// <summary>FourCC 'VP8X' (extended format header).</summary>
	public const uint ChunkVp8X = 0x58385056;

	/// <summary>FourCC 'ALPH' (alpha plane).</summary>
	public const uint ChunkAlpha = 0x48504C41;

	/// <summary>FourCC 'ANIM' (animation parameters).</summary>
	public const uint ChunkAnim = 0x4D494E41;

	/// <summary>FourCC 'ANMF' (animation frame).</summary>
	public const uint ChunkAnmf = 0x464D4E41;

	/// <summary>FourCC 'ICCP' (colour profile).</summary>
	public const uint ChunkIcc = 0x50434349;

	/// <summary>FourCC 'EXIF'.</summary>
	public const uint ChunkExif = 0x46495845;

	/// <summary>FourCC 'XMP '.</summary>
	public const uint ChunkXmp = 0x20504D58;

	/// <summary>Returns whether the data starts with a RIFF header of form type 'WEBP'.</summary>
	/// <param name="data">The first bytes of the file.</param>
	/// <returns><c>true</c> for a WebP file.</returns>
	public static bool IsWebP(ReadOnlySpan<byte> data) =>
		data.Length >= 12 && data[0] == (byte)'R' && data[1] == (byte)'I' && data[2] == (byte)'F' && data[3] == (byte)'F'
		&& data[8] == (byte)'W' && data[9] == (byte)'E' && data[10] == (byte)'B' && data[11] == (byte)'P';

	/// <summary>Decodes a WebP file from a stream (read to its end).</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="limits">The limits, or <c>null</c> for <see cref="CodecLimits.Default"/>.</param>
	/// <returns>The image.</returns>
	public static DecodedImage Decode(Stream stream, CodecLimits? limits = null) => Decode(CodecInput.ReadAll(stream), limits, out _);

	/// <summary>Decodes a WebP file.</summary>
	/// <param name="data">The file.</param>
	/// <param name="limits">The limits, or <c>null</c> for <see cref="CodecLimits.Default"/>.</param>
	/// <returns>The image.</returns>
	public static DecodedImage Decode(byte[] data, CodecLimits? limits = null) => Decode(data, limits, out _);

	/// <summary>Decodes a WebP file and returns its container metadata.</summary>
	/// <param name="data">The file.</param>
	/// <param name="limits">The limits, or <c>null</c> for <see cref="CodecLimits.Default"/>.</param>
	/// <param name="metadata">Receives the container metadata.</param>
	/// <returns>The image.</returns>
	public static DecodedImage Decode(byte[] data, CodecLimits? limits, out WebPMetadata metadata)
	{
		Arguments.ThrowIfNull(data);
		limits ??= CodecLimits.Default;
		metadata = Parse(data);
		CodecGuard.CheckDimensions(metadata.Width, metadata.Height, limits);
		var image = new DecodedImage { RawFormat = RawFormats.Webp };
		long total = 0;
		if (metadata.IsAnimated)
		{
			DecodeAnimation(data, metadata, limits, image, ref total);
		}
		else
		{
			WebPFrameInfo still = metadata.Still!;
			PixelLayout layout = metadata.HasAlpha ? PixelLayout.Format32bppArgb : PixelLayout.Format24bppRgb;
			PixelBuffer buffer = CodecGuard.Allocate(metadata.Width, metadata.Height, layout, limits, ref total);
			DecodeFrame(data, still, limits, buffer);
			image.Frames.Add(new DecodedFrame(buffer));
		}

		AddProperties(metadata, image);
		return image;
	}

	/// <summary>Parses the container (chunk layout, sizes and metadata) without decoding pixels.</summary>
	/// <param name="data">The file.</param>
	/// <returns>The metadata.</returns>
	public static WebPMetadata Parse(ReadOnlySpan<byte> data)
	{
		if (!IsWebP(data))
		{
			throw new InvalidDataException("The data is not a WebP file.");
		}

		uint riffSize = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4));
		if (riffSize < 12)
		{
			throw new InvalidDataException("The RIFF size is invalid.");
		}

		// Trailing data after the RIFF chunk is ignored; a RIFF size beyond the data is a truncated file.
		if (riffSize > (uint)(data.Length - 8))
		{
			throw new InvalidDataException("The WebP file is truncated.");
		}

		int end = (int)riffSize + 8;
		var metadata = new WebPMetadata();
		int pos = 12;
		ReadChunk(data, pos, end, out uint first, out int payload, out int size, out int next);
		switch (first)
		{
			case ChunkVp8:
			case ChunkVp8L:
			{
				var still = new WebPFrameInfo { BitstreamOffset = payload, BitstreamLength = size, IsLossless = first == ChunkVp8L };
				ReadBitstreamSize(data.Slice(payload, size), still.IsLossless, out int w, out int h);
				metadata.Width = w;
				metadata.Height = h;
				metadata.IsLossless = still.IsLossless;
				metadata.HasAlpha = still.IsLossless;
				metadata.Still = still;
				return metadata;
			}

			case ChunkVp8X:
				ParseExtended(data, payload, size, next, end, metadata);
				return metadata;
			default:
				throw new InvalidDataException("The WebP file has no image chunk.");
		}
	}

	private static void ReadBitstreamSize(ReadOnlySpan<byte> payload, bool lossless, out int width, out int height)
	{
		if (lossless)
		{
			Vp8LDecoder.ReadHeader(payload, out width, out height, out _);
		}
		else
		{
			Vp8Decoder.ReadHeader(payload, out width, out height);
		}
	}

	private static void ParseExtended(ReadOnlySpan<byte> data, int payload, int size, int pos, int end, WebPMetadata metadata)
	{
		if (size < 10)
		{
			throw new InvalidDataException("The VP8X chunk is truncated.");
		}

		int flags = data[payload];
		metadata.IsExtended = true;
		metadata.Width = ReadUInt24(data, payload + 4) + 1;
		metadata.Height = ReadUInt24(data, payload + 7) + 1;
		bool animationFlag = (flags & 0x02) != 0;
		bool alphaFlag = (flags & 0x10) != 0;
		var still = new WebPFrameInfo();
		while (pos < end)
		{
			ReadChunk(data, pos, end, out uint id, out int p, out int n, out pos);
			switch (id)
			{
				case ChunkIcc:
					metadata.IccProfile ??= data.Slice(p, n).ToArray();
					break;
				case ChunkExif:
					metadata.Exif ??= data.Slice(p, n).ToArray();
					break;
				case ChunkXmp:
					metadata.Xmp ??= data.Slice(p, n).ToArray();
					break;
				case ChunkAnim:
					if (n < 6)
					{
						throw new InvalidDataException("The ANIM chunk is truncated.");
					}

					// Stored as [Blue, Green, Red, Alpha]: a little-endian read gives 0xAARRGGBB.
					metadata.BackgroundColor = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(p));
					metadata.LoopCount = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(p + 4));
					break;
				case ChunkAnmf:
					if (animationFlag)
					{
						metadata.Frames.Add(ParseFrame(data, p, n, metadata));
					}

					break;
				case ChunkAlpha:
					if (still.AlphaOffset < 0 && still.BitstreamOffset < 0)
					{
						still.AlphaOffset = p;
						still.AlphaLength = n;
					}

					break;
				case ChunkVp8:
				case ChunkVp8L:
					if (still.BitstreamOffset < 0)
					{
						still.BitstreamOffset = p;
						still.BitstreamLength = n;
						still.IsLossless = id == ChunkVp8L;
					}

					break;
			}
		}

		if (animationFlag)
		{
			if (metadata.Frames.Count == 0)
			{
				throw new InvalidDataException("The animated WebP file has no frames.");
			}

			// A missing ANIM chunk leaves the defaults: loop forever, transparent background.
			metadata.IsAnimated = true;
			metadata.HasAlpha = true;
			metadata.IsLossless = metadata.Frames[0].IsLossless;
			return;
		}

		if (still.BitstreamOffset < 0)
		{
			throw new InvalidDataException("The WebP file has no image chunk.");
		}

		ReadBitstreamSize(data.Slice(still.BitstreamOffset, still.BitstreamLength), still.IsLossless, out int w, out int h);
		if (w != metadata.Width || h != metadata.Height)
		{
			throw new InvalidDataException("The image size does not match the WebP canvas.");
		}

		if (still.IsLossless)
		{
			still.AlphaOffset = -1;
		}

		metadata.IsLossless = still.IsLossless;
		metadata.HasAlpha = still.IsLossless || still.AlphaOffset >= 0 || alphaFlag;
		metadata.Still = still;
	}

	private static WebPFrameInfo ParseFrame(ReadOnlySpan<byte> data, int payload, int size, WebPMetadata metadata)
	{
		if (size < 16)
		{
			throw new InvalidDataException("The ANMF chunk is truncated.");
		}

		var frame = new WebPFrameInfo
		{
			X = ReadUInt24(data, payload) * 2,
			Y = ReadUInt24(data, payload + 3) * 2,
			Width = ReadUInt24(data, payload + 6) + 1,
			Height = ReadUInt24(data, payload + 9) + 1,
			Duration = ReadUInt24(data, payload + 12),
			NoBlend = (data[payload + 15] & 0x02) != 0,
			DisposeToBackground = (data[payload + 15] & 0x01) != 0,
		};
		if ((long)frame.X + frame.Width > metadata.Width || (long)frame.Y + frame.Height > metadata.Height)
		{
			throw new InvalidDataException("An animation frame lies outside the canvas.");
		}

		int pos = payload + 16;
		int end = payload + size;
		while (pos < end)
		{
			ReadChunk(data, pos, end, out uint id, out int p, out int n, out pos);
			if (id == ChunkAlpha && frame.AlphaOffset < 0 && frame.BitstreamOffset < 0)
			{
				frame.AlphaOffset = p;
				frame.AlphaLength = n;
			}
			else if ((id == ChunkVp8 || id == ChunkVp8L) && frame.BitstreamOffset < 0)
			{
				frame.BitstreamOffset = p;
				frame.BitstreamLength = n;
				frame.IsLossless = id == ChunkVp8L;
			}
		}

		if (frame.BitstreamOffset < 0)
		{
			throw new InvalidDataException("An animation frame has no image chunk.");
		}

		ReadBitstreamSize(data.Slice(frame.BitstreamOffset, frame.BitstreamLength), frame.IsLossless, out int w, out int h);
		if (w != frame.Width || h != frame.Height)
		{
			throw new InvalidDataException("An animation frame's image size does not match its ANMF size.");
		}

		if (frame.IsLossless)
		{
			frame.AlphaOffset = -1;
		}

		return frame;
	}

	private static void ReadChunk(ReadOnlySpan<byte> data, int pos, int end, out uint id, out int payload, out int size, out int next)
	{
		if (end - pos < 8)
		{
			throw new InvalidDataException("A RIFF chunk header is truncated.");
		}

		id = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(pos));
		uint length = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(pos + 4));
		payload = pos + 8;
		if (length > (uint)(end - payload))
		{
			throw new InvalidDataException("A RIFF chunk is truncated.");
		}

		size = (int)length;

		// Chunks are padded to an even size; a missing pad byte at the very end is tolerated.
		next = (int)Math.Min((long)payload + size + (size & 1), end);
	}

	private static int ReadUInt24(ReadOnlySpan<byte> data, int offset) => data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16);

	/// <summary>Decodes one image (still or frame) into a buffer of its size (24bpp RGB or 32bpp ARGB).</summary>
	private static void DecodeFrame(byte[] data, WebPFrameInfo frame, CodecLimits limits, PixelBuffer destination)
	{
		if (frame.IsLossless)
		{
			uint[] argb = Vp8LDecoder.Decode(data, frame.BitstreamOffset, frame.BitstreamLength, limits, out int w, out int h);
			if (destination.Layout == PixelLayout.Format32bppArgb)
			{
				MemoryMarshal.AsBytes(argb.AsSpan(0, w * h)).CopyTo(destination.Span);
			}
			else
			{
				for (int y = 0; y < h; y++)
				{
					Span<byte> row = destination.Row(y);
					for (int x = 0; x < w; x++)
					{
						uint p = argb[(y * w) + x];
						row[3 * x] = (byte)p;
						row[(3 * x) + 1] = (byte)(p >> 8);
						row[(3 * x) + 2] = (byte)(p >> 16);
					}
				}
			}

			return;
		}

		Vp8Frame vp8 = Vp8Decoder.Decode(data, frame.BitstreamOffset, frame.BitstreamLength, limits);
		byte[]? alpha = null;
		if (frame.AlphaOffset >= 0 && destination.Layout == PixelLayout.Format32bppArgb)
		{
			alpha = WebPAlpha.Decode(data, frame.AlphaOffset, frame.AlphaLength, vp8.Width, vp8.Height);
		}

		WebPYuv.ToPixels(vp8, alpha, destination);
	}

	private static void DecodeAnimation(byte[] data, WebPMetadata metadata, CodecLimits limits, DecodedImage image, ref long total)
	{
		CodecGuard.CheckFrameCount(metadata.Frames.Count, limits);

		// Check the total size of all canvases before decoding anything.
		long canvasBytes = (long)PixelLayoutInfo.Stride(PixelLayout.Format32bppArgb, metadata.Width) * metadata.Height;
		if (canvasBytes * metadata.Frames.Count > limits.MaxTotalBytes)
		{
			throw new InvalidDataException("The image is larger than the decoder limits.");
		}

		int width = metadata.Width;
		uint[] canvas = new uint[(long)width * metadata.Height];
		WebPFrameInfo? previous = null;
		image.LoopCount = metadata.LoopCount;
		foreach (WebPFrameInfo frame in metadata.Frames)
		{
			if (previous != null && previous.DisposeToBackground)
			{
				for (int y = 0; y < previous.Height; y++)
				{
					canvas.AsSpan(((previous.Y + y) * width) + previous.X, previous.Width).Clear();
				}
			}

			var pixels = new PixelBuffer(frame.Width, frame.Height, PixelLayout.Format32bppArgb);
			DecodeFrame(data, frame, limits, pixels);
			ReadOnlySpan<uint> source = MemoryMarshal.Cast<byte, uint>(pixels.Span);
			for (int y = 0; y < frame.Height; y++)
			{
				ReadOnlySpan<uint> src = source.Slice(y * frame.Width, frame.Width);
				Span<uint> dst = canvas.AsSpan(((frame.Y + y) * width) + frame.X, frame.Width);
				if (frame.NoBlend)
				{
					src.CopyTo(dst);
				}
				else
				{
					Blend(src, dst);
				}
			}

			PixelBuffer output = CodecGuard.Allocate(width, metadata.Height, PixelLayout.Format32bppArgb, limits, ref total);
			MemoryMarshal.AsBytes(canvas.AsSpan()).CopyTo(output.Span);
			image.Frames.Add(new DecodedFrame(output) { DelayMilliseconds = frame.Duration });
			previous = frame;
		}
	}

	/// <summary>Alpha-blends non-premultiplied ARGB pixels over a canvas row (RFC 9649 section 2.7.1.1).</summary>
	private static void Blend(ReadOnlySpan<uint> source, Span<uint> destination)
	{
		for (int i = 0; i < source.Length; i++)
		{
			uint s = source[i];
			uint sa = s >> 24;
			if (sa == 255)
			{
				destination[i] = s;
				continue;
			}

			if (sa == 0)
			{
				continue;
			}

			uint d = destination[i];
			uint da = d >> 24;
			uint dFactor = da * (255 - sa);
			uint blend = (sa * 255) + dFactor;
			if (blend == 0)
			{
				destination[i] = 0;
				continue;
			}

			uint half = blend >> 1;
			uint r = ((((s >> 16) & 0xFF) * sa * 255) + (((d >> 16) & 0xFF) * dFactor) + half) / blend;
			uint g = ((((s >> 8) & 0xFF) * sa * 255) + (((d >> 8) & 0xFF) * dFactor) + half) / blend;
			uint b = (((s & 0xFF) * sa * 255) + ((d & 0xFF) * dFactor) + half) / blend;
			uint a = (blend + 127) / 255;
			destination[i] = (a << 24) | (r << 16) | (g << 8) | b;
		}
	}

	private static void AddProperties(WebPMetadata metadata, DecodedImage image)
	{
		if (metadata.IccProfile != null)
		{
			image.Properties.Add(new PropertyEntry(PropertyTags.IccProfile, PropertyTags.TypeByte, metadata.IccProfile));
		}

		if (metadata.Exif != null)
		{
			// Some writers keep the JPEG APP1 prefix "Exif\0\0" in front of the TIFF header.
			ReadOnlySpan<byte> exif = metadata.Exif;
			if (exif.Length >= 6 && exif[0] == (byte)'E' && exif[1] == (byte)'x' && exif[2] == (byte)'i' && exif[3] == (byte)'f' && exif[4] == 0 && exif[5] == 0)
			{
				exif = exif.Slice(6);
			}

			JpegExif.Read(exif, image.Properties);
		}

		if (metadata.IsAnimated)
		{
			byte[] delays = new byte[metadata.Frames.Count * 4];
			for (int i = 0; i < metadata.Frames.Count; i++)
			{
				BinaryPrimitives.WriteInt32LittleEndian(delays.AsSpan(i * 4), ToHundredths(metadata.Frames[i].Duration));
			}

			image.Properties.Add(new PropertyEntry(PropertyTags.FrameDelay, PropertyTags.TypeLong, delays));
			byte[] loop = new byte[2];
			BinaryPrimitives.WriteUInt16LittleEndian(loop, (ushort)metadata.LoopCount);
			image.Properties.Add(new PropertyEntry(PropertyTags.LoopCount, PropertyTags.TypeShort, loop));
		}
	}

	/// <summary>Converts a frame duration to the unit of the FrameDelay property; a duration is not rounded to 0, which means "as fast as possible".</summary>
	/// <param name="milliseconds">The duration in milliseconds.</param>
	/// <returns>The duration in 1/100 s.</returns>
	internal static int ToHundredths(int milliseconds) => milliseconds <= 0 ? 0 : Math.Max(1, (milliseconds + 5) / 10);
}
