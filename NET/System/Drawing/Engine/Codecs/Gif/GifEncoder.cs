// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.Gif;

/// <summary>
/// Writes GIF89a files: one frame (<c>Image.Save</c>) or an animation (<c>Save</c> + <c>SaveAdd</c> with
/// <c>EncoderValue.FrameDimensionTime</c>).
/// </summary>
/// <remarks>
/// <para>Layout of the output: "GIF89a"; a Logical Screen Descriptor as large as the largest frame, with the first frame's
/// palette as the global colour table (size rounded up to a power of two, at least 2), background index 0; a
/// NETSCAPE2.0 extension for animations with a loop count; then per frame an optional Graphic Control Extension (always
/// for animations, otherwise only for a transparent index or a delay), an Image Descriptor at (0, 0), not interlaced,
/// with a local colour table when the palette differs from the global one; LZW data; and the Trailer.</para>
/// <para>With <see cref="GifEncoderOptions.SaveAddLayout"/> (the default of <c>Image.SaveAdd</c>, as GDI+) several
/// frames are written as GDI+ does instead: no NETSCAPE2.0 extension and no Graphic Control Extension after the first
/// image, which loads back as one frame.</para>
/// <para>Animations: frames are full images, so when any frame has transparent pixels every frame uses disposal 2
/// (restore to background, which GDI+ and browsers show as transparent) so that transparent areas do not show earlier
/// frames; otherwise disposal 1 (do not dispose). GDI+ parity: unverified (the disposal GDI+ writes, and whether it uses
/// local colour tables or the halftone palette for all frames).</para>
/// </remarks>
internal static class GifEncoder
{
	/// <summary>Encodes one image.</summary>
	public static void Encode(Stream stream, PixelBuffer image, GifEncoderOptions? options = null)
	{
		Encode(stream, new[] { new GifEncoderFrame(image) }, options);
	}

	/// <summary>Encodes one or more frames.</summary>
	/// <exception cref="NotSupportedException">A frame has a pixel layout the encoder does not read.</exception>
	public static void Encode(Stream stream, IReadOnlyList<GifEncoderFrame> frames, GifEncoderOptions? options = null)
	{
		Arguments.ThrowIfNull(stream);
		byte[] bytes = EncodeToArray(frames, options);
		stream.Write(bytes, 0, bytes.Length);
	}

	/// <summary>Encodes one or more frames into a byte array.</summary>
	public static byte[] EncodeToArray(IReadOnlyList<GifEncoderFrame> frames, GifEncoderOptions? options = null)
	{
		Arguments.ThrowIfNull(frames);
		if (frames.Count == 0)
		{
			throw new ArgumentException("At least one frame is required.", nameof(frames));
		}

		options ??= GifEncoderOptions.Default;
		var indexed = new GifIndexedImage[frames.Count];
		int screenWidth = 0;
		int screenHeight = 0;
		bool anyTransparent = false;
		for (int i = 0; i < frames.Count; i++)
		{
			PixelBuffer pixels = frames[i].Pixels;
			if (pixels.Width > ushort.MaxValue || pixels.Height > ushort.MaxValue)
			{
				throw new ArgumentException("GIF images are limited to 65535 x 65535 pixels.", nameof(frames));
			}

			indexed[i] = GifQuantizer.ToIndexed(pixels, options);
			screenWidth = Math.Max(screenWidth, pixels.Width);
			screenHeight = Math.Max(screenHeight, pixels.Height);

			// Only transparent pixels matter: the GDI+ halftone path always marks an unused entry transparent.
			anyTransparent |= indexed[i].TransparentIndex >= 0 && indexed[i].Indices.AsSpan().IndexOf((byte)indexed[i].TransparentIndex) >= 0;
		}

		var writer = new GifByteWriter((int)Math.Min(64 + ((long)screenWidth * screenHeight / 2), 1 << 26));
		writer.Write("GIF89a"u8);

		uint[] global = indexed[0].Palette;
		int globalBits = TableBits(global.Length);
		writer.WriteUInt16(screenWidth);
		writer.WriteUInt16(screenHeight);
		writer.WriteByte((byte)(0x80 | (7 << 4) | (globalBits - 1)));
		writer.WriteByte(0); // background colour index
		writer.WriteByte(0); // pixel aspect ratio
		WriteColorTable(writer, global, globalBits);

		bool animated = frames.Count > 1 && !options.SaveAddLayout;
		if (animated && options.LoopCount is int loop)
		{
			writer.WriteByte(GifConstants.ExtensionIntroducer);
			writer.WriteByte(GifConstants.ApplicationLabel);
			writer.WriteByte(11);
			writer.Write("NETSCAPE2.0"u8);
			writer.WriteByte(3);
			writer.WriteByte(1);
			writer.WriteUInt16(MathCompat.Clamp(loop, 0, ushort.MaxValue));
			writer.WriteByte(0);
		}

		var lzw = new GifLzwEncoder();
		for (int i = 0; i < frames.Count; i++)
		{
			GifIndexedImage frame = indexed[i];
			int delay = MathCompat.Clamp(frames[i].DelayCentiseconds, 0, ushort.MaxValue);
			if (options.SaveAddLayout && i > 0)
			{
				// GDI+ SaveAdd layout: later images have no Graphic Control Extension.
			}
			else if (animated || frame.TransparentIndex >= 0 || delay > 0)
			{
				int disposal = !animated ? 0 : anyTransparent ? 2 : 1;
				writer.WriteByte(GifConstants.ExtensionIntroducer);
				writer.WriteByte(GifConstants.GraphicControlLabel);
				writer.WriteByte(4);
				writer.WriteByte((byte)((disposal << 2) | (frame.TransparentIndex >= 0 ? 1 : 0)));
				writer.WriteUInt16(delay);
				writer.WriteByte((byte)Math.Max(0, frame.TransparentIndex));
				writer.WriteByte(0);
			}

			bool local = i > 0 && !frame.Palette.AsSpan().SequenceEqual(global);
			int bits = local ? TableBits(frame.Palette.Length) : globalBits;
			writer.WriteByte(GifConstants.ImageSeparator);
			writer.WriteUInt16(0);
			writer.WriteUInt16(0);
			writer.WriteUInt16(frame.Width);
			writer.WriteUInt16(frame.Height);
			writer.WriteByte((byte)(local ? 0x80 | (bits - 1) : 0));
			if (local)
			{
				WriteColorTable(writer, frame.Palette, bits);
			}

			lzw.Encode(frame.Indices, Math.Max(2, bits), writer);
		}

		writer.WriteByte(GifConstants.Trailer);
		return writer.ToArray();
	}

	/// <summary>Reads the per-frame delays (1/100 s) from a GDI+ FrameDelay (0x5100) property item, or <c>null</c>.</summary>
	/// <remarks>
	/// With GDI+ the delays of an animation saved through SaveAdd are taken from the FrameDelay item of the first image
	/// (one LONG per frame). GDI+ parity: unverified (whether each added frame's own item is used instead).
	/// </remarks>
	public static int[]? ReadFrameDelays(IEnumerable<PropertyEntry> properties)
	{
		Arguments.ThrowIfNull(properties);
		foreach (PropertyEntry entry in properties)
		{
			if (entry.Id == GifConstants.PropertyFrameDelay && entry.Value is { Length: >= 4 } value)
			{
				int[] delays = new int[value.Length / 4];
				for (int i = 0; i < delays.Length; i++)
				{
					delays[i] = BinaryPrimitives.ReadInt32LittleEndian(value.AsSpan(i * 4));
				}

				return delays;
			}
		}

		return null;
	}

	/// <summary>Reads the loop count from a GDI+ LoopCount (0x5101) property item, or <c>null</c>.</summary>
	public static int? ReadLoopCount(IEnumerable<PropertyEntry> properties)
	{
		Arguments.ThrowIfNull(properties);
		foreach (PropertyEntry entry in properties)
		{
			if (entry.Id == GifConstants.PropertyLoopCount && entry.Value is { Length: >= 2 } value)
			{
				return BinaryPrimitives.ReadUInt16LittleEndian(value);
			}
		}

		return null;
	}

	/// <summary>Builds the frames of an animation from images and the first image's property items (delays, loop count).</summary>
	public static (List<GifEncoderFrame> Frames, GifEncoderOptions Options) FromProperties(
		IReadOnlyList<PixelBuffer> images, IEnumerable<PropertyEntry> firstImageProperties, GifEncoderOptions? options = null)
	{
		Arguments.ThrowIfNull(images);
		Arguments.ThrowIfNull(firstImageProperties);
		options ??= GifEncoderOptions.Default;
		int[]? delays = ReadFrameDelays(firstImageProperties);
		int? loop = ReadLoopCount(firstImageProperties) ?? options.LoopCount;
		var frames = new List<GifEncoderFrame>(images.Count);
		for (int i = 0; i < images.Count; i++)
		{
			int delay = delays is null || delays.Length == 0 ? 0 : delays[Math.Min(i, delays.Length - 1)];
			frames.Add(new GifEncoderFrame(images[i], delay));
		}

		var merged = new GifEncoderOptions
		{
			Quantizer = options.Quantizer,
			Dither = options.Dither,
			MaxColors = options.MaxColors,
			PreserveTransparency = options.PreserveTransparency,
			LoopCount = loop,
			SaveAddLayout = options.SaveAddLayout,
		};
		return (frames, merged);
	}

	private static int TableBits(int entries)
	{
		int bits = 1;
		while ((1 << bits) < entries)
		{
			bits++;
		}

		return bits;
	}

	private static void WriteColorTable(GifByteWriter writer, uint[] palette, int bits)
	{
		int size = 1 << bits;
		for (int i = 0; i < size; i++)
		{
			uint c = i < palette.Length ? palette[i] : 0;
			writer.WriteByte((byte)(c >> 16));
			writer.WriteByte((byte)(c >> 8));
			writer.WriteByte((byte)c);
		}
	}
}
