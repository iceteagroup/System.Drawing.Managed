// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Pixels;
using System.IO;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>
/// Decodes JPEG XL images (ISO/IEC 18181): lossy (VarDCT) and lossless (modular) ones, animations, layers, alpha and spot
/// colors, bare codestreams and containers with Exif metadata.
/// </summary>
/// <remarks>
/// <para>
/// The image is <see cref="PixelLayout.Format32bppArgb"/> with an alpha channel, <see cref="PixelLayout.Format24bppRgb"/>
/// without. Samples of more than 8 bits are rounded. Colors stay in the color encoding of the image, which is given as an
/// ICC profile property or as CICP numbers; only images stored as XYB with an ICC profile are converted to sRGB.
/// </para>
/// <para>The orientation is applied to the pixels.</para>
/// </remarks>
internal sealed class JxlDecoder
{
	private const int ReferenceCount = 4;
	private const int LfLevels = 4;
	private const int ColorChannels = 3;
	private const int OrientationTag = 0x0112;

	private readonly JxlImageHeader image;
	private readonly byte[] codestream;
	private readonly CodecLimits limits;
	private readonly JxlColorConverter converter;
	private readonly JxlReferenceFrame?[] references = new JxlReferenceFrame?[ReferenceCount];
	private readonly JxlPlane[]?[] lfFrames = new JxlPlane[LfLevels + 1][];
	private int position;
	private uint visibleFrame;
	private uint hiddenFrame;

	private JxlDecoder(byte[] codestream, CodecLimits limits)
	{
		this.codestream = codestream;
		this.limits = limits;
		JxlBitReader reader = new(codestream, 0, codestream.Length);
		this.image = JxlImageHeader.Read(reader, limits);
		this.position = reader.ByteOffset;
		this.converter = new JxlColorConverter(this.image);
	}

	/// <summary>Receives a shown frame.</summary>
	/// <param name="image">The image headers.</param>
	/// <param name="frame">The frame header.</param>
	/// <param name="planes">The color planes and those of the extra channels, in the size and color encoding of the image.</param>
	internal delegate void FrameReceiver(JxlImageHeader image, JxlFrameHeader frame, JxlPlane[] planes);

	/// <summary>Decodes a JPEG XL image.</summary>
	/// <param name="data">The file.</param>
	/// <param name="limits">The limits.</param>
	/// <returns>The image.</returns>
	public static DecodedImage Decode(byte[] data, CodecLimits? limits = null)
	{
		try
		{
			return DecodeImage(data, limits ?? CodecLimits.Default);
		}
		catch (OverflowException e)
		{
			throw new InvalidDataException("The JPEG XL data is damaged.", e);
		}
	}

	/// <summary>Decodes a JPEG XL image and passes on its frames with floating point samples.</summary>
	/// <param name="data">The file.</param>
	/// <param name="limits">The limits.</param>
	/// <param name="receiver">Receives each shown frame.</param>
	internal static void Decode(byte[] data, CodecLimits limits, FrameReceiver receiver) =>
		new JxlDecoder(JxlContainer.Read(data).Codestream, limits).DecodeFrames(receiver);

	private static DecodedImage DecodeImage(byte[] data, CodecLimits limits)
	{
		JxlContainer container = JxlContainer.Read(data);
		JxlDecoder decoder = new(container.Codestream, limits);
		DecodedImage result = new() { RawFormat = RawFormats.JpegXl };
		long totalBytes = 0;
		decoder.DecodeFrames((image, frame, planes) =>
		{
			PixelBuffer pixels = JxlPixelWriter.Write(image, planes, limits, ref totalBytes);
			double delay = frame.Duration * image.TickMilliseconds;
			result.Frames.Add(new DecodedFrame(pixels) { DelayMilliseconds = (int)Math.Min(int.MaxValue, Math.Round(delay)) });
		});

		if (decoder.image.IsAnimation && result.Frames.Count > 1)
		{
			result.LoopCount = (int)Math.Min(int.MaxValue, decoder.image.LoopCount);
			byte[] delays = new byte[result.Frames.Count * 4];
			for (int i = 0; i < result.Frames.Count; i++)
			{
				// Hundredths of a second, as for GIF.
				BinaryPrimitives.WriteInt32LittleEndian(delays.AsSpan(i * 4), (int)Math.Round(result.Frames[i].DelayMilliseconds / 10.0));
			}

			byte[] loop = new byte[2];
			BinaryPrimitives.WriteUInt16LittleEndian(loop, (ushort)Math.Min(ushort.MaxValue, decoder.image.LoopCount));
			result.Properties.Add(new PropertyEntry(PropertyTags.FrameDelay, PropertyTags.TypeLong, delays));
			result.Properties.Add(new PropertyEntry(PropertyTags.LoopCount, PropertyTags.TypeShort, loop));
		}

		if (decoder.image.IccProfile is byte[] profile && !decoder.converter.IsSrgb && !decoder.image.IsCmyk)
		{
			result.Properties.Add(new PropertyEntry(PropertyTags.IccProfile, PropertyTags.TypeByte, profile));
		}
		else if (!decoder.converter.IsSrgb)
		{
			result.Cicp = decoder.image.ColorEncoding.Cicp;
		}

		if (container.Exif is byte[] exif)
		{
			JpegExif.Read(exif, result.Properties);
			result.Properties.RemoveAll(p => p.Id == OrientationTag);
		}

		return result;
	}

	private void DecodeFrames(FrameReceiver receiver)
	{
		if (!this.image.PreviewSize.IsEmpty)
		{
			this.position = JxlFrame.Read(this.image, this.codestream, this.position, isPreview: true, this.limits).End;
		}

		bool isLast = false;
		for (long count = 1; !isLast; count++)
		{
			CodecGuard.CheckFrameCount(count, this.limits);
			JxlFrame frame = JxlFrame.Read(this.image, this.codestream, this.position, isPreview: false, this.limits);
			this.position = frame.End;
			isLast = frame.Header.IsLast;
			bool isShown = frame.Header.IsShown && (isLast || frame.Header.Duration > 0);
			if (isShown)
			{
				this.visibleFrame++;
				this.hiddenFrame = 0;
			}
			else
			{
				this.hiddenFrame++;
			}

			JxlPlane[]? planes = this.DecodeFrame(frame);
			if (isShown && planes is not null)
			{
				receiver(this.image, frame.Header, planes);
			}
		}
	}

	/// <summary>Decodes a frame, saves it for later frames if they may need it, and returns it combined with those below; null for low frequency frames.</summary>
	private JxlPlane[]? DecodeFrame(JxlFrame frame)
	{
		JxlFrameHeader header = frame.Header;
		JxlPlane[] planes = frame.Decode(this.references, header.UsesLfFrame ? this.lfFrames[header.LfLevel] : null, this.limits);
		this.ApplyFilters(frame, planes);
		if (header.Type == JxlFrameType.LowFrequency)
		{
			this.lfFrames[header.LfLevel - 1] = planes;
			return null;
		}

		if (header.CanBeReferenced && header.SaveBeforeColorTransform)
		{
			this.references[header.SaveAsReference] = new JxlReferenceFrame(header.IsShown ? Array.ConvertAll(planes, p => p.Clone()) : planes, true);
			if (!header.IsShown)
			{
				return null;
			}
		}

		this.converter.Convert(planes, header.ColorTransform);
		if (header.IsShown && this.NeedsBlending(header))
		{
			planes = this.Blend(header, planes);
		}

		bool hasSpotColors = Array.Exists(this.image.ExtraChannels, c => c.Type == JxlExtraChannelType.SpotColor);
		if (header.CanBeReferenced && !header.SaveBeforeColorTransform)
		{
			this.references[header.SaveAsReference] = new JxlReferenceFrame(hasSpotColors ? Array.ConvertAll(planes, p => p.Clone()) : planes, false);
		}

		if (hasSpotColors)
		{
			this.AddSpotColors(planes);
		}

		return planes;
	}

	/// <summary>Undoes the subsampling, filters the planes, and draws patches, splines and noise.</summary>
	private void ApplyFilters(JxlFrame frame, JxlPlane[] planes)
	{
		JxlFrameHeader header = frame.Header;
		for (int c = 0; c < ColorChannels; c++)
		{
			if (header.HShift[c] != 0)
			{
				planes[c] = JxlUpsampler.DoubleWidth(planes[c], header.Width);
			}

			if (header.VShift[c] != 0)
			{
				planes[c] = JxlUpsampler.DoubleHeight(planes[c], header.Height);
			}
		}

		JxlPlane?[] spare = new JxlPlane?[ColorChannels];
		if (header.HasGaborish)
		{
			JxlGaborish.Apply(planes, spare, header.GaborishWeights);
		}

		if (header.EpfIterations > 0)
		{
			new JxlEdgePreservingFilter(header, frame.InverseSigmas).Apply(planes, spare);
		}

		// Extra channels are enlarged along with the colors, unless their scales differ.
		bool isTogether = header.Upsampling != 1 && Array.TrueForAll(header.ExtraUpsampling, s => s == header.Upsampling);
		if (!isTogether)
		{
			this.Upsample(header, planes, ColorChannels, planes.Length);
		}

		frame.Patches?.Draw(planes, this.image.ExtraChannels);
		frame.Splines?.Draw(planes, header, frame.YToX, frame.YToB);
		this.Upsample(header, planes, 0, isTogether ? planes.Length : ColorChannels);
		frame.Noise?.Add(planes, header.GroupSize, this.visibleFrame, this.hiddenFrame, frame.YToX, frame.YToB);
	}

	private void Upsample(JxlFrameHeader header, JxlPlane[] planes, int from, int to)
	{
		for (int c = from; c < to; c++)
		{
			int scale = c < ColorChannels ? header.Upsampling : header.ExtraUpsampling[c - ColorChannels];
			if (scale != 1)
			{
				planes[c] = JxlUpsampler.Upsample(planes[c], scale, header.UpsampledWidth, header.UpsampledHeight, this.image.UpsamplingWeights);
			}
		}
	}

	private bool NeedsBlending(JxlFrameHeader header) =>
		!header.Origin.IsEmpty || header.UpsampledWidth != this.image.Width || header.UpsampledHeight != this.image.Height
		|| header.Blending.Mode != JxlBlendMode.Replace || Array.Exists(header.ExtraBlending, b => b.Mode != JxlBlendMode.Replace);

	/// <summary>Combines a frame with the reference frames below it.</summary>
	private JxlPlane[] Blend(JxlFrameHeader header, JxlPlane[] planes)
	{
		int width = this.image.Width;
		int height = this.image.Height;
		JxlPlane?[] background = new JxlPlane?[planes.Length];
		JxlPlane[] result = new JxlPlane[planes.Length];
		for (int c = 0; c < planes.Length; c++)
		{
			JxlReferenceFrame? reference = this.references[c < ColorChannels ? header.Blending.Source : header.ExtraBlending[c - ColorChannels].Source];
			if (reference is not null && (reference.Width < width || reference.Height < height || (c < ColorChannels && reference.IsBeforeColorTransform)))
			{
				throw new InvalidDataException("A JPEG XL frame is drawn on an unsuitable one.");
			}

			background[c] = reference?.Planes[c];
			result[c] = new JxlPlane(width, height);
		}

		int left = Math.Max(0, header.Origin.X);
		int right = (int)Math.Min(width, (long)header.Origin.X + header.UpsampledWidth);
		JxlLayerBlending color = ToLayerBlending(header.Blending);
		JxlLayerBlending[] extra = Array.ConvertAll(header.ExtraBlending, ToLayerBlending);
		ParallelRows.For(0, height, width * 4L, () => new JxlBlender(this.image.ExtraChannels, width), (y, blender) =>
		{
			long frameY = (long)y - header.Origin.Y;
			bool isInside = frameY >= 0 && frameY < header.UpsampledHeight && right > left;
			if (!isInside || left > 0 || right < width)
			{
				for (int c = 0; c < result.Length; c++)
				{
					background[c]?.Row(y).Slice(0, width).CopyTo(result[c].Row(y));
				}
			}

			if (isInside)
			{
				blender.Blend(new JxlLayer(background, left, y), new JxlLayer(planes, left - header.Origin.X, (int)frameY), new JxlLayer(result, left, y), right - left, color, extra);
			}
		});
		return result;
	}

	private static JxlLayerBlending ToLayerBlending(JxlBlending blending) => new(
		blending.Mode switch
		{
			JxlBlendMode.Add => JxlLayerMode.Add,
			JxlBlendMode.Blend => JxlLayerMode.BlendAbove,
			JxlBlendMode.AlphaWeightedAdd => JxlLayerMode.WeightedAddAbove,
			JxlBlendMode.Multiply => JxlLayerMode.Multiply,
			_ => JxlLayerMode.Replace,
		},
		blending.AlphaChannel,
		blending.Clamp);

	private void AddSpotColors(JxlPlane[] planes)
	{
		for (int i = 0; i < this.image.ExtraChannels.Length; i++)
		{
			JxlExtraChannel channel = this.image.ExtraChannels[i];
			if (channel.Type != JxlExtraChannelType.SpotColor)
			{
				continue;
			}

			JxlPlane ink = planes[ColorChannels + i];
			for (int c = 0; c < ColorChannels; c++)
			{
				JxlPlane plane = planes[c];
				float color = channel.SpotColor[c];
				ParallelRows.For(0, plane.Height, plane.Width, y =>
				{
					Span<float> row = plane.Row(y);
					ReadOnlySpan<float> amounts = ink.Row(y);
					for (int x = 0; x < row.Length; x++)
					{
						float amount = channel.SpotColor[3] * amounts[x];
						row[x] = (amount * color) + ((1f - amount) * row[x]);
					}
				});
			}
		}
	}
}
