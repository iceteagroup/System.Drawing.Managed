// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Bmp;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Gif;
using System.Drawing.Engine.Codecs.Heif;
using System.Drawing.Engine.Codecs.Ico;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Codecs.Jpeg2000;
using System.Drawing.Engine.Codecs.Jxl;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Codecs.Psd;
using System.Drawing.Engine.Codecs.Raw;
using System.Drawing.Engine.Codecs.Tiff;
using System.Drawing.Engine.Codecs.WebP;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Imaging;

/// <summary>
/// Decodes and encodes images through the engine codecs (PNG, BMP/DIB, ICO/CUR, GIF, JPEG), with GDI+ behaviour:
/// the pixel layouts GDI+ reports, its property items and its exceptions. TIFF (multi-page, lazily decoded pages)
/// and WebP are engine codecs too; WebP is not a GDI+ format and keeps SDM's behaviour. Animated PNG, JPEG 2000,
/// JPEG XL, Photoshop files and the previews of camera raw files are beyond GDI+.
/// </summary>
internal static class ImageCodecs
{
	/// <summary>
	/// The name of the <see cref="AppContext"/> switch that makes <c>Image.SaveAdd</c> write animated GIFs (SDM
	/// extension): each added frame becomes an animation frame with the delays of the first image's FrameDelay property
	/// item and a NETSCAPE2.0 extension with its LoopCount. Off by default: GDI+ accepts <c>Save(MultiFrame)</c> and
	/// <c>SaveAdd</c> for GIF but writes a file that loads back as one frame showing the last image (GDI+ goldens
	/// <c>codecs/gif-saveadd-file</c> and <c>-stream</c>), and SDM writes the same by default.
	/// </summary>
	public const string GifSaveAddFramesSwitchName = "System.Drawing.Managed.GifSaveAddFrames";

	/// <summary>The message of the <see cref="ArgumentException"/> GDI+ reports for invalid image data.</summary>
	internal const string InvalidParameter = "Parameter is not valid.";

	/// <summary>The default JPEG quality of GDI+.</summary>
	private const int DefaultJpegQuality = 75;

	/// <summary>The GIF encoder options of the GDI+ <c>SaveAdd</c> layout.</summary>
	private static readonly GifEncoderOptions SaveAddOptions = new() { SaveAddLayout = true };

	/// <summary>A test hook that replaces the decoders of <see cref="Decode(byte[])"/> on the current thread.</summary>
	[ThreadStatic]
	private static Func<byte[], DecodedImageData>? testDecoder;

	/// <summary>
	/// Gets or sets a test hook that replaces the decoders of <see cref="Decode(byte[])"/> on the current thread, to
	/// make a decoder throw what a malformed file would. <see langword="null"/> in production.
	/// </summary>
	internal static Func<byte[], DecodedImageData>? TestDecoder
	{
		get => testDecoder;
		set => testDecoder = value;
	}

	/// <summary>Gets a value indicating whether the <see cref="GifSaveAddFramesSwitchName"/> switch is on (read on every save).</summary>
	private static bool GifSaveAddFrames => AppContext.TryGetSwitch(GifSaveAddFramesSwitchName, out bool enabled) && enabled;

	/// <summary>Identifies the format of encoded image data from its signature.</summary>
	/// <param name="data">The first bytes of the data.</param>
	/// <returns>The GDI+ format GUID, or <see cref="Guid.Empty"/> when the data is not a known image format.</returns>
	public static Guid Identify(ReadOnlySpan<byte> data)
	{
		if (PngDecoder.IsPng(data))
		{
			return RawFormats.Png;
		}

		if (JpegDecoder.IsJpeg(data))
		{
			return RawFormats.Jpeg;
		}

		if (GifDecoder.IsGif(data))
		{
			return RawFormats.Gif;
		}

		if (BmpDecoder.IsBmp(data))
		{
			return RawFormats.Bmp;
		}

		if (IcoDecoder.IsIco(data))
		{
			return RawFormats.Icon;
		}

		if (data.Length >= 4 && ((data[0] == 'I' && data[1] == 'I' && data[2] == 42 && data[3] == 0) || (data[0] == 'M' && data[1] == 'M' && data[2] == 0 && data[3] == 42)))
		{
			return RawFormats.Tiff;
		}

		if (data.Length >= 12 && data.StartsWith("RIFF"u8) && data.Slice(8, 4).SequenceEqual("WEBP"u8))
		{
			return ImageFormat.Webp.Guid;
		}

		if (HeifFile.IsHeif(data))
		{
			return RawFormats.Heif;
		}

		if (Jpeg2000Decoder.IsJpeg2000(data))
		{
			return RawFormats.Jpeg2000;
		}

		if (PsdDecoder.IsPsd(data))
		{
			return RawFormats.Psd;
		}

		if (JxlContainer.IsJxl(data))
		{
			return RawFormats.JpegXl;
		}

		return Guid.Empty;
	}

	/// <summary>
	/// Returns whether an exception thrown by a decoder means that the data is not a valid image: the exceptions the
	/// decoders throw for malformed or unsupported data, and, as defense in depth against a check a hostile file got
	/// past, the ones a missed check ends in (<see cref="IndexOutOfRangeException"/>, <see cref="NullReferenceException"/>,
	/// <see cref="InvalidCastException"/>, <see cref="DivideByZeroException"/>). <see cref="OutOfMemoryException"/> is
	/// not among them: an allocation that fails is not reported as invalid data.
	/// </summary>
	/// <param name="e">The exception.</param>
	/// <returns><see langword="true"/> when the data is to be reported as not valid (<see cref="ArgumentException"/>).</returns>
	internal static bool IsMalformedData(Exception e)
		=> e is InvalidDataException or NotSupportedException or EndOfStreamException or OverflowException or ArgumentException
			or IndexOutOfRangeException or NullReferenceException or InvalidCastException or DivideByZeroException;

	/// <summary>
	/// Decodes an image file. Malformed or unsupported data throws <see cref="ArgumentException"/> ("Parameter is not
	/// valid."), as GDI+ does; the caller maps it for <see cref="Image.FromFile(string)"/>.
	/// </summary>
	/// <param name="data">The whole file.</param>
	/// <returns>The decoded image.</returns>
	public static DecodedImageData Decode(byte[] data)
	{
		try
		{
			return testDecoder is { } hook ? hook(data) : DecodeCore(data);
		}
		catch (Exception e) when (IsMalformedData(e))
		{
			throw new ArgumentException(InvalidParameter, e);
		}
	}

	/// <summary>
	/// Encodes <paramref name="pixels"/> with the encoder <paramref name="codec"/>.
	/// </summary>
	/// <param name="pixels">The pixels (the active frame of the image).</param>
	/// <param name="properties">The property items of the image, written where the format stores them.</param>
	/// <param name="output">The stream.</param>
	/// <param name="codec">The encoder.</param>
	/// <param name="parameters">The encoder parameters, or <see langword="null"/>.</param>
	/// <param name="lossless">For WebP: <see langword="true"/> to write a lossless file (the image was decoded from one).</param>
	public static void Encode(PixelBuffer pixels, IReadOnlyList<PropertyEntry> properties, Stream output, ImageCodecInfo codec, EncoderParameters? parameters, bool lossless = false)
	{
		Guid format = codec.FormatID;
		if (format == RawFormats.Png)
		{
			WithUsedPalette(pixels, p => PngEncoder.Encode(p, output, new PngEncoderOptions { Properties = properties }), opaqueIfUnused: true);
		}
		else if (format == RawFormats.Bmp)
		{
			WithUsedPalette(pixels, p => BmpEncoder.Encode(p, output));
		}
		else if (format == RawFormats.Jpeg)
		{
			EncodeJpeg(pixels, properties, output, parameters);
		}
		else if (format == RawFormats.Gif)
		{
			EncodeGif(new[] { pixels }, properties, output, saveAddLayout: false);
		}
		else if (format == RawFormats.Tiff)
		{
			EncodeTiff(new[] { pixels }, properties, output, parameters);
		}
		else if (format == ImageFormat.Webp.Guid)
		{
			WebPEncoder.Encode(pixels, output, new WebPEncoderOptions { Lossless = lossless, Properties = properties });
		}
		else
		{
			throw new ArgumentException(InvalidParameter, nameof(codec));
		}
	}

	/// <summary>
	/// Encodes several frames into one file (<see cref="Image.SaveAdd(EncoderParameters)"/>): pages of a TIFF or
	/// frames of an animated GIF or PNG.
	/// </summary>
	/// <param name="frames">The frames.</param>
	/// <param name="properties">The property items of the first image.</param>
	/// <param name="output">The stream.</param>
	/// <param name="codec">The encoder.</param>
	/// <param name="parameters">The parameters of the first <c>Save</c>.</param>
	/// <param name="saveAdd">
	/// <see langword="true"/> for the frames of <c>Save(MultiFrame)</c> + <c>SaveAdd</c>, which GIF writes as GDI+
	/// does (see <see cref="GifSaveAddFramesSwitchName"/>); <see langword="false"/> for an animation loaded from a file
	/// and saved again, which keeps its frames (GDI+ golden <c>codecs/gif-anim-resave</c>).
	/// </param>
	public static void EncodeMultiFrame(IReadOnlyList<PixelBuffer> frames, IReadOnlyList<PropertyEntry> properties, Stream output, ImageCodecInfo codec, EncoderParameters? parameters, bool saveAdd = false)
	{
		if (codec.FormatID == RawFormats.Tiff)
		{
			EncodeTiff(frames, properties, output, parameters);
		}
		else if (codec.FormatID == RawFormats.Gif)
		{
			EncodeGif(frames, properties, output, saveAdd && !GifSaveAddFrames);
		}
		else if (codec.FormatID == RawFormats.Png && frames.Count > 1)
		{
			PngEncoder.EncodeAnimation(
				frames,
				GifEncoder.ReadFrameDelays(properties) ?? Array.Empty<int>(),
				GifEncoder.ReadLoopCount(properties) ?? 0,
				output,
				new PngEncoderOptions { Properties = properties });
		}
		else
		{
			// GDI+ encoders without multi-frame support write the first frame only.
			Encode(frames[0], properties, output, codec, parameters);
		}
	}

	/// <summary>
	/// Decodes a JPEG file held in an array rented from <see cref="ArrayBuffers{T}"/> (the first
	/// <paramref name="length"/> bytes), taking ownership of the array: a file decoded on first use keeps it and gives it
	/// back when its images let go of it (<see cref="DeferredJpeg"/>); otherwise it is given back before returning.
	/// Malformed data throws <see cref="ArgumentException"/>, as <see cref="Decode(byte[])"/> does.
	/// </summary>
	/// <param name="data">The rented array.</param>
	/// <param name="length">The length of the file.</param>
	/// <returns>The decoded image.</returns>
	public static DecodedImageData DecodePooledJpeg(byte[] data, int length)
	{
		bool kept = false;
		try
		{
			JpegHeader header = JpegDecoder.ReadHeader(data, length, CodecLimits.Default);
			if (!header.CanDecodeLater)
			{
				DecodedImage jpeg = JpegDecoder.Decode(data, length, CodecLimits.Default, out _);
				return FromDecoded(jpeg, hasRealDpi: HasProperty(jpeg, 0x011A) || HasProperty(jpeg, PropertyTags.PixelPerUnitX) || jpeg.Frames[0].Pixels.DpiX != 96f);
			}

			DecodedImageData deferred = new(new DeferredJpeg(data, length, header, pooled: true), RawFormats.Jpeg)
			{
				HasRealDpi = header.Properties.Exists(p => p.Id is 0x011A or PropertyTags.PixelPerUnitX) || header.DpiX != 96f,
			};
			deferred.Properties.AddRange(header.Properties);
			kept = true;
			return deferred;
		}
		catch (Exception e) when (IsMalformedData(e))
		{
			throw new ArgumentException(InvalidParameter, e);
		}
		finally
		{
			if (!kept)
			{
				ArrayBuffers<byte>.Return(data);
			}
		}
	}

	private static DecodedImageData DecodeCore(byte[] data)
	{
		Guid format = Identify(data);
		if (format == RawFormats.Png)
		{
			// Beyond GDI+, which shows the default image: an animated PNG has its frames, like an animated GIF.
			if (PngDecoder.OpenAnimation(data, PngDecoderOptions.GdiPlus, CodecLimits.Default, out DecodedImage? png) is not { } animation)
			{
				return FromDecoded(png!, hasRealDpi: HasProperty(png!, PropertyTags.PixelPerUnitX));
			}

			DecodedImageData animated = new(animation.DecodeFrame(0), RawFormats.Png) { Frames = new PngFrameProvider(animation) };
			animated.Properties.AddRange(animation.Properties);
			animated.HasRealDpi = animated.Properties.Exists(p => p.Id == PropertyTags.PixelPerUnitX);
			return animated;
		}

		if (format == RawFormats.Jpeg)
		{
			// The header pass throws what the decode would; the pixels are decoded on first use (DeferredJpeg), except
			// for the rare files whose first MCU is corrupt, which are decoded now.
			JpegHeader header = JpegDecoder.ReadHeader(data, data.Length, CodecLimits.Default);
			if (!header.CanDecodeLater)
			{
				DecodedImage jpeg = JpegDecoder.Decode(data, data.Length, CodecLimits.Default, out _);
				return FromDecoded(jpeg, hasRealDpi: HasProperty(jpeg, 0x011A) || HasProperty(jpeg, PropertyTags.PixelPerUnitX) || jpeg.Frames[0].Pixels.DpiX != 96f);
			}

			DecodedImageData deferred = new(new DeferredJpeg(data, header), RawFormats.Jpeg)
			{
				EmbeddedThumbnail = header.Thumbnail,
				HasRealDpi = header.Properties.Exists(p => p.Id is 0x011A or PropertyTags.PixelPerUnitX) || header.DpiX != 96f,
			};
			deferred.Properties.AddRange(header.Properties);
			return deferred;
		}

		if (format == RawFormats.Gif)
		{
			// GDI+ goldens: a GIF reports ImageFlags.HasRealDpi (at 96 dpi), although the format stores no resolution.
			GifFrameSource source = GifDecoder.Open(data);

			// GDI+ goldens: an animation reports ImageFlags.HasAlpha only when its first image has a transparent index
			// (codecs/gif-anim-frames: 77840 without, codecs/gif-still-transparent and gif-encode-*: 77842 with).
			DecodedImageData gif = new(source.DecodeFrame(0), RawFormats.Gif)
			{
				HasRealDpi = true,
				Opaque = source.Metadata.Frames[0].TransparentIndex < 0,
			};
			gif.Properties.AddRange(source.Properties);
			if (source.FrameCount > 1)
			{
				gif.Frames = new GifFrameProvider(source);
			}

			return gif;
		}

		if (format == RawFormats.Bmp)
		{
			DibDecodeResult bmp = BmpDecoder.Decode(data);
			if (bmp.Image == null)
			{
				// BI_JPEG / BI_PNG: the bits are a complete JPEG or PNG file.
				byte[] payload = bmp.EmbeddedPayload.ToArray();
				DecodedImageData embedded = DecodeCore(payload);
				return embedded;
			}

			// GDI+ goldens: 16bpp and RLE-compressed BMPs load as 32bppRgb.
			DibInfo info = bmp.Info;
			if (info.BitCount == 16 || info.Compression is DibCompression.Rle4 or DibCompression.Rle8)
			{
				DecodedFrame frame = bmp.Image.Frames[0];
				PixelBuffer converted = PixelOperations.ConvertTo(frame.Pixels, PixelLayout.Format32bppRgb);
				converted.DpiX = frame.Pixels.DpiX;
				converted.DpiY = frame.Pixels.DpiY;
				bmp.Image.Frames[0] = new DecodedFrame(converted);
			}

			return FromDecoded(bmp.Image, hasRealDpi: info.XPelsPerMeter > 0);
		}

		if (format == RawFormats.Icon)
		{
			IReadOnlyList<IcoEntry> entries = IcoDecoder.ReadDirectory(data, CodecLimits.Default, out _);
			if (entries.Count == 0)
			{
				throw new InvalidDataException("The icon has no images.");
			}

			// GDI+ parity: unverified (which entry GDI+ decodes for a Bitmap: the largest with the deepest colour here).
			int best = 0;
			for (int i = 1; i < entries.Count; i++)
			{
				IcoEntry e = entries[i];
				IcoEntry b = entries[best];
				if ((long)e.Width * e.Height > (long)b.Width * b.Height || ((long)e.Width * e.Height == (long)b.Width * b.Height && e.BitCount > b.BitCount))
				{
					best = i;
				}
			}

			PixelBuffer icon = IcoDecoder.DecodeEntry(data, entries[best]);
			return new DecodedImageData(icon, RawFormats.Icon);
		}

		if (format == RawFormats.Tiff)
		{
			// Beyond GDI+: a camera raw file shows its JPEG preview, and is a JPEG image from here on.
			if (CameraRaw.FindPreview(data, CodecLimits.Default, out List<PropertyEntry> rawProperties) is byte[] preview)
			{
				DecodedImageData photo = DecodeCore(preview);
				photo.Properties.AddRange(rawProperties.FindAll(p => !photo.Properties.Exists(e => e.Id == p.Id)));
				return photo;
			}

			TiffFile tiff = TiffFile.Open(data, data.Length);
			DecodedImageData page = new(tiff.DecodePage(0), RawFormats.Tiff);
			page.Properties.AddRange(tiff.GetProperties(0));
			page.HasRealDpi = page.Properties.Exists(p => p.Id == 0x011A);
			if (tiff.PageCount > 1)
			{
				page.Frames = new TiffFrameProvider(tiff);
			}

			return page;
		}

		if (format == ImageFormat.Webp.Guid)
		{
			DecodedImage webp = WebPDecoder.Decode(data, CodecLimits.Default, out WebPMetadata metadata);
			DecodedImageData result = FromDecoded(webp, hasRealDpi: false);
			result.Lossless = metadata.IsLossless;
			return result;
		}

		if (format == RawFormats.Heif)
		{
			// AVIF is decoded by SDM; HEIC (HEVC) by the operating system's decoder.
			HeifFile heif = HeifFile.Read(data);
			DecodedImage decoded = AvifDecoder.IsAvif(heif)
				? AvifDecoder.Decode(heif, CodecLimits.Default)
				: HeicDecoder.Decode(data, heif, CodecLimits.Default);
			return FromDecoded(decoded, hasRealDpi: false);
		}

		if (format == RawFormats.Jpeg2000)
		{
			DecodedImage jpeg2000 = Jpeg2000Decoder.Decode(data, CodecLimits.Default);
			return FromDecoded(jpeg2000, hasRealDpi: jpeg2000.Frames[0].Pixels.DpiX != 96f);
		}

		if (format == RawFormats.Psd)
		{
			DecodedImage psd = PsdDecoder.Decode(data, CodecLimits.Default);
			return FromDecoded(psd, hasRealDpi: psd.Frames[0].Pixels.DpiX != 96f);
		}

		if (format == RawFormats.JpegXl)
		{
			return FromDecoded(JxlDecoder.Decode(data, CodecLimits.Default), hasRealDpi: false);
		}

		throw new InvalidDataException("The data is not a supported image format.");
	}

	private static DecodedImageData FromDecoded(DecodedImage image, bool hasRealDpi)
	{
		DecodedImageData result = new(image.Frames[0].Pixels, image.RawFormat)
		{
			HasRealDpi = hasRealDpi,
			EmbeddedThumbnail = image.EmbeddedThumbnail,
			Cicp = image.Cicp,
			ColorManaged = image.ColorManaged,
		};
		result.Properties.AddRange(image.Properties);
		if (image.Frames.Count > 1)
		{
			List<PixelBuffer> frames = image.Frames.ConvertAll(f => f.Pixels);
			bool animation = image.RawFormat == RawFormats.Gif || image.RawFormat == RawFormats.JpegXl || image.RawFormat == RawFormats.Webp;
			result.Frames = new BufferFrameProvider(frames, animation ? FrameDimension.Time.Guid : FrameDimension.Page.Guid)
			{
				DelaysMilliseconds = animation ? image.Frames.ConvertAll(f => f.DelayMilliseconds).ToArray() : null,
			};
		}

		return result;
	}

	private static bool HasProperty(DecodedImage image, int id) => image.Properties.Exists(p => p.Id == id);

	private static void EncodeJpeg(PixelBuffer pixels, IReadOnlyList<PropertyEntry> properties, Stream output, EncoderParameters? parameters)
	{
		JpegEncoderOptions options = new()
		{
			Quality = DefaultJpegQuality,
			Properties = properties,

			// GDI+ goldens: a black and white bitmap is saved as a colour JPEG (it loads as 24bpp).
			Grayscale = pixels.Layout == PixelLayout.Format16bppGrayScale,
		};
		if (parameters?.Find(Encoder.Quality)?.GetInteger() is long quality)
		{
			options.Quality = (int)MathCompat.Clamp(quality, 0, 100);
		}

		// Encoder.Transformation: GDI+ rotates or flips losslessly; the engine re-encodes the transformed pixels.
		if (parameters?.Find(Encoder.Transformation)?.GetInteger() is long transform)
		{
			RotateFlipKind? kind = (EncoderValue)transform switch
			{
				EncoderValue.TransformRotate90 => RotateFlipKind.Rotate90FlipNone,
				EncoderValue.TransformRotate180 => RotateFlipKind.Rotate180FlipNone,
				EncoderValue.TransformRotate270 => RotateFlipKind.Rotate270FlipNone,
				EncoderValue.TransformFlipHorizontal => RotateFlipKind.RotateNoneFlipX,
				EncoderValue.TransformFlipVertical => RotateFlipKind.Rotate180FlipX,
				_ => null,
			};
			if (kind != null)
			{
				pixels = PixelOperations.RotateFlip(pixels, kind.Value);
			}
		}

		JpegEncoder.Encode(pixels, output, options);
	}

	/// <summary>Encodes the frames of an animated WebP with the delays of its FrameDelay property item (1/100 s).</summary>
	/// <param name="frames">The frames.</param>
	/// <param name="properties">The property items of the image.</param>
	/// <param name="output">The stream.</param>
	/// <param name="lossless"><see langword="true"/> for a lossless file.</param>
	/// <param name="loadedDelays">
	/// The delays of the loaded file in milliseconds, or <see langword="null"/>. A frame keeps its exact delay as long as
	/// the property item still has that delay in 1/100 s.
	/// </param>
	public static void EncodeWebPAnimation(IReadOnlyList<PixelBuffer> frames, IReadOnlyList<PropertyEntry> properties, Stream output, bool lossless, int[]? loadedDelays)
	{
		byte[]? delays = null;
		int loop = 0;
		foreach (PropertyEntry p in properties)
		{
			if (p.Id == 0x5100)
			{
				delays = p.Value;
			}
			else if (p.Id == 0x5101 && p.Value.Length >= 2)
			{
				loop = BitConverter.ToUInt16(p.Value, 0);
			}
		}

		List<WebPEncoderFrame> list = new(frames.Count);
		for (int i = 0; i < frames.Count; i++)
		{
			int hundredths = delays != null && delays.Length >= (i + 1) * 4 ? BitConverter.ToInt32(delays, i * 4) : 10;
			int delay = loadedDelays != null && i < loadedDelays.Length && WebPDecoder.ToHundredths(loadedDelays[i]) == hundredths
				? loadedDelays[i]
				: (int)Math.Min(hundredths * 10L, int.MaxValue);
			list.Add(new WebPEncoderFrame(frames[i], delay));
		}

		byte[] file = WebPEncoder.EncodeAnimation(list, new WebPEncoderOptions { Lossless = lossless, LoopCount = loop, Properties = properties });
		output.Write(file, 0, file.Length);
	}

	private static void EncodeTiff(IReadOnlyList<PixelBuffer> frames, IReadOnlyList<PropertyEntry> properties, Stream output, EncoderParameters? parameters)
	{
		TiffCompression compression = (parameters?.Find(Encoder.Compression)?.GetInteger() is long value ? (EncoderValue)value : EncoderValue.CompressionLZW) switch
		{
			EncoderValue.CompressionNone => TiffCompression.None,
			EncoderValue.CompressionCCITT3 => TiffCompression.CcittT4,
			EncoderValue.CompressionCCITT4 => TiffCompression.CcittT6,
			EncoderValue.CompressionRle => TiffCompression.CcittRle,
			_ => TiffCompression.Lzw,
		};
		int depth = parameters?.Find(Encoder.ColorDepth)?.GetInteger() is long d ? (int)d : 0;
		TiffEncoderOptions options = new() { Compression = compression, ColorDepth = depth, Properties = properties };
		List<TiffEncoderFrame> pages = new(frames.Count);
		foreach (PixelBuffer frame in frames)
		{
			pages.Add(new TiffEncoderFrame(frame));
		}

		TiffEncoder.Encode(pages, output, options);
	}

	private static void EncodeGif(IReadOnlyList<PixelBuffer> frames, IReadOnlyList<PropertyEntry> properties, Stream output, bool saveAddLayout)
	{
		(List<GifEncoderFrame> gifFrames, GifEncoderOptions options) = GifEncoder.FromProperties(frames, properties, saveAddLayout ? SaveAddOptions : null);
		GifEncoder.Encode(output, gifFrames, options);
	}

	/// <summary>
	/// Runs <paramref name="encode"/> with the palette of an 8bpp buffer reduced to the entries the pixels use (up to
	/// the highest index), as the GDI+ PNG and BMP encoders write it (GDI+ goldens: an 8bpp bitmap that uses indices up
	/// to 223 is saved with 224 entries). The palette is restored afterwards; the pixels are not copied.
	/// </summary>
	private static void WithUsedPalette(PixelBuffer pixels, Action<PixelBuffer> encode, bool opaqueIfUnused = false)
	{
		uint[]? palette = pixels.Palette;
		if (palette == null || !PixelLayoutInfo.IsIndexed(pixels.Layout))
		{
			encode(pixels);
			return;
		}

		// the entries the pixels use.
		Span<bool> used = stackalloc bool[256];
		int bits = PixelLayoutInfo.BitsPerPixel(pixels.Layout);
		int max = 0;
		for (int y = 0; y < pixels.Height; y++)
		{
			Span<byte> row = pixels.Row(y);
			for (int x = 0; x < pixels.Width; x++)
			{
				int index = bits == 8 ? row[x] : PixelConverter.ReadIndex(pixels.Layout, row, x);
				used[index] = true;
				max = Math.Max(max, index);
			}
		}

		int count = pixels.Layout == PixelLayout.Format8bppIndexed ? Math.Min(palette.Length, max + 1) : palette.Length;
		uint[] written = palette.AsSpan(0, count).ToArray();

		// GDI+ goldens: the PNG of an 8bpp bitmap whose used colours are opaque loads as 8bpp indexed without alpha,
		// so the unused (transparent) entries of the default palette do not produce a tRNS chunk.
		bool usedOpaque = true;
		for (int i = 0; i < written.Length; i++)
		{
			usedOpaque &= !used[i] || written[i] >> 24 == 0xFF;
		}

		if (opaqueIfUnused && usedOpaque)
		{
			for (int i = 0; i < written.Length; i++)
			{
				written[i] |= 0xFF000000u;
			}
		}

		if (count == palette.Length && !(opaqueIfUnused && usedOpaque))
		{
			encode(pixels);
			return;
		}

		pixels.Palette = written;
		try
		{
			encode(pixels);
		}
		finally
		{
			pixels.Palette = palette;
		}
	}
}
