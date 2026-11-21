// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>
/// Encodes images as WebP files (RFC 9649): lossy (VP8, with an 'ALPH' chunk when the image has transparency) or
/// lossless (VP8L), still or animated, with optional ICC profile, EXIF and XMP metadata.
/// </summary>
/// <remarks>
/// The simple file format is written when possible ('VP8 ' or 'VP8L' only); the extended format ('VP8X') when the
/// image needs an alpha chunk, metadata or animation. Animation frames are cropped to the rectangle that changed since
/// the previous frame and drawn without blending.
/// </remarks>
internal static class WebPEncoder
{
	/// <summary>The largest width or height of a lossy WebP.</summary>
	public const int MaxLossyDimension = 16383;

	/// <summary>Encodes one image to a stream.</summary>
	/// <param name="image">The image (any layout).</param>
	/// <param name="stream">The output stream.</param>
	/// <param name="options">The options, or <c>null</c> for the defaults (lossy, quality 75).</param>
	public static void Encode(PixelBuffer image, Stream stream, WebPEncoderOptions? options = null)
	{
		Arguments.ThrowIfNull(stream);
		byte[] file = Encode(image, options);
		stream.Write(file, 0, file.Length);
	}

	/// <summary>Encodes one image.</summary>
	/// <param name="image">The image (any layout).</param>
	/// <param name="options">The options, or <c>null</c> for the defaults (lossy, quality 75).</param>
	/// <returns>The file.</returns>
	public static byte[] Encode(PixelBuffer image, WebPEncoderOptions? options = null)
	{
		Arguments.ThrowIfNull(image);
		options ??= new WebPEncoderOptions();
		uint[] argb = ToArgb(image);
		EncodedImage encoded = EncodeImage(argb, image.Width, image.Height, options);
		(byte[]? icc, byte[]? exif) = GetMetadata(options);
		bool extended = encoded.Alpha != null || icc != null || exif != null || options.Xmp != null;
		var chunks = new List<(uint Id, byte[] Data)>();
		if (extended)
		{
			int flags = (icc != null ? 0x20 : 0) | (encoded.HasAlpha ? 0x10 : 0) | (exif != null ? 0x08 : 0) | (options.Xmp != null ? 0x04 : 0);
			chunks.Add((WebPDecoder.ChunkVp8X, Vp8X(flags, image.Width, image.Height)));
			if (icc != null)
			{
				chunks.Add((WebPDecoder.ChunkIcc, icc));
			}
		}

		AddImageChunks(chunks, encoded);
		if (exif != null)
		{
			chunks.Add((WebPDecoder.ChunkExif, exif));
		}

		if (options.Xmp != null)
		{
			chunks.Add((WebPDecoder.ChunkXmp, options.Xmp));
		}

		return Riff(chunks);
	}

	/// <summary>Encodes an animation (all frames the size of the first one).</summary>
	/// <param name="frames">The frames.</param>
	/// <param name="options">The options, or <c>null</c> for the defaults.</param>
	/// <returns>The file.</returns>
	public static byte[] EncodeAnimation(IReadOnlyList<WebPEncoderFrame> frames, WebPEncoderOptions? options = null)
	{
		Arguments.ThrowIfNull(frames);
		if (frames.Count == 0)
		{
			throw new ArgumentException("An animation needs at least one frame.", nameof(frames));
		}

		options ??= new WebPEncoderOptions();
		int width = frames[0].Pixels.Width;
		int height = frames[0].Pixels.Height;
		(byte[]? icc, byte[]? exif) = GetMetadata(options);
		var chunks = new List<(uint Id, byte[] Data)>();
		int flags = 0x02 | 0x10 | (icc != null ? 0x20 : 0) | (exif != null ? 0x08 : 0) | (options.Xmp != null ? 0x04 : 0);
		chunks.Add((WebPDecoder.ChunkVp8X, Vp8X(flags, width, height)));
		if (icc != null)
		{
			chunks.Add((WebPDecoder.ChunkIcc, icc));
		}

		byte[] anim = new byte[6];
		BinaryPrimitives.WriteUInt32LittleEndian(anim, options.BackgroundColor);
		BinaryPrimitives.WriteUInt16LittleEndian(anim.AsSpan(4), (ushort)MathCompat.Clamp(options.LoopCount, 0, 65535));
		chunks.Add((WebPDecoder.ChunkAnim, anim));
		uint[]? previous = null;
		foreach (WebPEncoderFrame frame in frames)
		{
			if (frame.Pixels.Width != width || frame.Pixels.Height != height)
			{
				throw new ArgumentException("All frames must have the size of the first frame.", nameof(frames));
			}

			uint[] argb = ToArgb(frame.Pixels);
			(int x0, int y0, int x1, int y1) = previous == null ? (0, 0, width, height) : ChangedRectangle(previous, argb, width, height);
			previous = argb;
			int fw = x1 - x0;
			int fh = y1 - y0;
			uint[] crop = new uint[fw * fh];
			for (int y = 0; y < fh; y++)
			{
				argb.AsSpan(((y0 + y) * width) + x0, fw).CopyTo(crop.AsSpan(y * fw, fw));
			}

			EncodedImage encoded = EncodeImage(crop, fw, fh, options);
			var sub = new List<(uint Id, byte[] Data)>();
			AddImageChunks(sub, encoded);
			using var payload = new MemoryStream();
			byte[] header = new byte[16];
			WriteUInt24(header, 0, x0 / 2);
			WriteUInt24(header, 3, y0 / 2);
			WriteUInt24(header, 6, fw - 1);
			WriteUInt24(header, 9, fh - 1);
			WriteUInt24(header, 12, MathCompat.Clamp(frame.DurationMilliseconds, 0, 0xFFFFFF));
			header[15] = 0x02; // do not blend, do not dispose
			payload.Write(header);
			WriteChunks(payload, sub);
			chunks.Add((WebPDecoder.ChunkAnmf, payload.ToArray()));
		}

		if (exif != null)
		{
			chunks.Add((WebPDecoder.ChunkExif, exif));
		}

		if (options.Xmp != null)
		{
			chunks.Add((WebPDecoder.ChunkXmp, options.Xmp));
		}

		return Riff(chunks);
	}

	/// <summary>Converts any pixel buffer to ARGB (0xAARRGGBB) pixels, row by row.</summary>
	/// <param name="image">The image.</param>
	/// <returns>The pixels.</returns>
	internal static uint[] ToArgb(PixelBuffer image)
	{
		uint[] argb = new uint[(long)image.Width * image.Height];
		for (int y = 0; y < image.Height; y++)
		{
			PixelConverter.ToArgb(image.Layout, image.Row(y), 0, image.PaletteSpan, argb.AsSpan(y * image.Width, image.Width));
		}

		return argb;
	}

	private static EncodedImage EncodeImage(uint[] argb, int width, int height, WebPEncoderOptions options)
	{
		int effort = MathCompat.Clamp(options.Effort, 0, 9);
		bool hasAlpha = false;
		foreach (uint p in argb)
		{
			if (p < 0xFF000000u)
			{
				hasAlpha = true;
				break;
			}
		}

		if (options.Lossless)
		{
			return new EncodedImage(Vp8LEncoder.Encode(argb, width, height, effort, true), true, null, hasAlpha);
		}

		if (width > MaxLossyDimension || height > MaxLossyDimension)
		{
			throw new ArgumentOutOfRangeException(nameof(argb), "WebP lossy images are limited to 16383 × 16383 pixels.");
		}

		byte[] vp8 = Vp8Encoder.Encode(argb, width, height, MathCompat.Clamp(options.Quality, 0, 100), effort);
		byte[]? alpha = hasAlpha ? EncodeAlpha(argb, width, height, effort) : null;
		return new EncodedImage(vp8, false, alpha, hasAlpha);
	}

	/// <summary>Builds an ALPH payload: the smallest of the filters tried, VP8L-compressed (raw if that is smaller).</summary>
	private static byte[] EncodeAlpha(uint[] argb, int width, int height, int effort)
	{
		int count = width * height;
		byte[] alpha = new byte[count];
		for (int i = 0; i < count; i++)
		{
			alpha[i] = (byte)(argb[i] >> 24);
		}

		byte[] residuals = new byte[count];
		uint[] green = new uint[count];
		byte[]? best = null;
		int[] filters = effort >= 5
			? new[] { WebPAlpha.FilterNone, WebPAlpha.FilterHorizontal, WebPAlpha.FilterVertical, WebPAlpha.FilterGradient }
			: new[] { WebPAlpha.FilterNone, WebPAlpha.FilterGradient };
		foreach (int filter in filters)
		{
			WebPAlpha.Filter(alpha, width, height, filter, residuals);
			for (int i = 0; i < count; i++)
			{
				green[i] = 0xFF000000u | ((uint)residuals[i] << 8);
			}

			byte[] stream = Vp8LEncoder.Encode(green, width, height, Math.Min(effort, 4), false);
			if (best == null || stream.Length + 1 < best.Length)
			{
				best = new byte[stream.Length + 1];
				best[0] = (byte)((filter << 2) | 1);
				stream.CopyTo(best, 1);
			}
		}

		if (best!.Length > count + 1)
		{
			best = new byte[count + 1];
			alpha.CopyTo(best, 1);
		}

		return best;
	}

	private static (int X0, int Y0, int X1, int Y1) ChangedRectangle(uint[] previous, uint[] current, int width, int height)
	{
		int x0 = width;
		int y0 = height;
		int x1 = 0;
		int y1 = 0;
		for (int y = 0; y < height; y++)
		{
			ReadOnlySpan<uint> a = previous.AsSpan(y * width, width);
			ReadOnlySpan<uint> b = current.AsSpan(y * width, width);
			int first = a.CommonPrefixLength(b);
			if (first == width)
			{
				continue;
			}

			int last = width - 1;
			while (a[last] == b[last])
			{
				last--;
			}

			x0 = Math.Min(x0, first);
			x1 = Math.Max(x1, last + 1);
			y0 = Math.Min(y0, y);
			y1 = y + 1;
		}

		if (x1 == 0)
		{
			// Nothing changed: a 1 × 1 frame at the origin repeats the canvas.
			return (0, 0, 1, 1);
		}

		// Frame offsets are stored halved.
		return (x0 & ~1, y0 & ~1, x1, y1);
	}

	private static (byte[]? Icc, byte[]? Exif) GetMetadata(WebPEncoderOptions options)
	{
		if (options.Properties == null)
		{
			return (null, null);
		}

		byte[]? icc = null;
		foreach (PropertyEntry p in options.Properties)
		{
			if (p.Id == PropertyTags.IccProfile && p.Value.Length > 0)
			{
				icc = p.Value;
			}
		}

		byte[]? exif = JpegExif.Write(options.Properties, false);
		return (icc, exif);
	}

	private static void AddImageChunks(List<(uint Id, byte[] Data)> chunks, EncodedImage encoded)
	{
		if (encoded.Alpha != null)
		{
			chunks.Add((WebPDecoder.ChunkAlpha, encoded.Alpha));
		}

		chunks.Add((encoded.Lossless ? WebPDecoder.ChunkVp8L : WebPDecoder.ChunkVp8, encoded.Bitstream));
	}

	private static byte[] Vp8X(int flags, int width, int height)
	{
		byte[] data = new byte[10];
		data[0] = (byte)flags;
		WriteUInt24(data, 4, width - 1);
		WriteUInt24(data, 7, height - 1);
		return data;
	}

	private static void WriteUInt24(Span<byte> data, int offset, int value)
	{
		data[offset] = (byte)value;
		data[offset + 1] = (byte)(value >> 8);
		data[offset + 2] = (byte)(value >> 16);
	}

	private static void WriteChunks(Stream stream, List<(uint Id, byte[] Data)> chunks)
	{
		Span<byte> header = stackalloc byte[8];
		foreach ((uint id, byte[] data) in chunks)
		{
			BinaryPrimitives.WriteUInt32LittleEndian(header, id);
			BinaryPrimitives.WriteUInt32LittleEndian(header.Slice(4), (uint)data.Length);
			stream.Write(header);
			stream.Write(data, 0, data.Length);
			if ((data.Length & 1) != 0)
			{
				stream.WriteByte(0);
			}
		}
	}

	private static byte[] Riff(List<(uint Id, byte[] Data)> chunks)
	{
		using var stream = new MemoryStream();
		stream.Write("RIFF\0\0\0\0WEBP"u8);
		WriteChunks(stream, chunks);
		byte[] file = stream.ToArray();
		if (file.Length - 8L > uint.MaxValue - 1)
		{
			throw new InvalidOperationException("The WebP file would exceed 4 GiB.");
		}

		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), (uint)(file.Length - 8));
		return file;
	}

	/// <summary>An encoded bit stream with its optional alpha chunk.</summary>
	private sealed record EncodedImage(byte[] Bitstream, bool Lossless, byte[]? Alpha, bool HasAlpha);
}
