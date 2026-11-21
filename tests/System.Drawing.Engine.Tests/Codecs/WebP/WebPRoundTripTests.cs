// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.WebP;
using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.WebP;

public class WebPRoundTripTests
{
	[Theory]
	[InlineData(1, 1, 0)]
	[InlineData(3, 5, 4)]
	[InlineData(17, 33, 4)]
	[InlineData(100, 75, 0)]
	[InlineData(100, 75, 4)]
	[InlineData(100, 75, 9)]
	[InlineData(257, 129, 4)]
	public void LosslessPhotoIsExact(int width, int height, int effort)
	{
		PixelBuffer source = WebPTestImages.Photo(width, height, alpha: true);
		byte[] file = WebPEncoder.Encode(source, new WebPEncoderOptions { Lossless = true, Effort = effort });
		Assert.Equal("VP8L", System.Text.Encoding.ASCII.GetString(file, 12, 4));
		DecodedImage image = WebPDecoder.Decode(file, null, out WebPMetadata metadata);
		Assert.True(metadata.IsLossless);
		PixelBuffer decoded = Assert.Single(image.Frames).Pixels;
		Assert.Equal(PixelLayout.Format32bppArgb, decoded.Layout);
		Assert.Equal(WebPTestImages.Argb(source), WebPTestImages.Argb(decoded));
		Assert.Equal(RawFormats.Webp, image.RawFormat);
	}

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	[InlineData(16)]
	[InlineData(17)]
	[InlineData(200)]
	[InlineData(256)]
	public void LosslessPaletteImagesAreExact(int colors)
	{
		PixelBuffer source = WebPTestImages.Palette(61, 37, colors);
		byte[] file = WebPEncoder.Encode(source, new WebPEncoderOptions { Lossless = true });
		PixelBuffer decoded = WebPDecoder.Decode(file).Frames[0].Pixels;
		Assert.Equal(WebPTestImages.Argb(source), WebPTestImages.Argb(decoded));
	}

	[Fact]
	public void LosslessNoiseAndOpaqueImagesAreExact()
	{
		PixelBuffer noise = WebPTestImages.Noise(64, 40);
		Assert.Equal(WebPTestImages.Argb(noise), WebPTestImages.Argb(WebPDecoder.Decode(WebPEncoder.Encode(noise, new WebPEncoderOptions { Lossless = true })).Frames[0].Pixels));

		// An opaque lossless image is still decoded as 32bpp ARGB (SDM's current behaviour).
		PixelBuffer opaque = WebPTestImages.Photo(40, 30);
		PixelBuffer decoded = WebPDecoder.Decode(WebPEncoder.Encode(opaque, new WebPEncoderOptions { Lossless = true })).Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format32bppArgb, decoded.Layout);
		Assert.Equal(WebPTestImages.Argb(opaque), WebPTestImages.Argb(decoded));
	}

	[Fact]
	public void LosslessFromOtherLayouts()
	{
		var rgb = new PixelBuffer(13, 7, PixelLayout.Format24bppRgb);
		new Random(3).NextBytes(rgb.Span);
		var indexed = new PixelBuffer(13, 7, PixelLayout.Format8bppIndexed);
		new Random(4).NextBytes(indexed.Span);
		foreach (PixelBuffer source in new[] { rgb, indexed })
		{
			PixelBuffer decoded = WebPDecoder.Decode(WebPEncoder.Encode(source, new WebPEncoderOptions { Lossless = true })).Frames[0].Pixels;
			Assert.Equal(WebPTestImages.Argb(source), WebPTestImages.Argb(decoded));
		}
	}

	[Theory]
	[InlineData(1, 1)]
	[InlineData(3, 5)]
	[InlineData(17, 33)]
	[InlineData(100, 75)]
	[InlineData(257, 129)]
	public void LossyOpaqueImageIs24bppAndClose(int width, int height)
	{
		PixelBuffer source = WebPTestImages.Photo(width, height, noise: 2);
		byte[] file = WebPEncoder.Encode(source);
		Assert.Equal("VP8 ", System.Text.Encoding.ASCII.GetString(file, 12, 4));
		PixelBuffer decoded = WebPDecoder.Decode(file).Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format24bppRgb, decoded.Layout);
		double psnr = WebPTestImages.PsnrLuma(source, decoded);
		Assert.True(psnr > 30, $"PSNR {psnr:F1}");
	}

	[Fact]
	public void LossyQualityControlsSizeAndError()
	{
		PixelBuffer source = WebPTestImages.Photo(160, 120);
		double previousPsnr = 0;
		int previousSize = 0;
		foreach (int quality in new[] { 0, 25, 50, 75, 90, 100 })
		{
			byte[] file = WebPEncoder.Encode(source, new WebPEncoderOptions { Quality = quality });
			double psnr = WebPTestImages.PsnrLuma(source, WebPDecoder.Decode(file).Frames[0].Pixels);
			Assert.True(psnr >= previousPsnr - 0.2, $"quality {quality}: {psnr:F2} < {previousPsnr:F2}");
			Assert.True(file.Length >= previousSize, $"quality {quality}: {file.Length} < {previousSize}");
			previousPsnr = psnr;
			previousSize = file.Length;
		}

		Assert.True(previousPsnr > 38, $"quality 100: {previousPsnr:F1}");
	}

	[Theory]
	[InlineData(0)]
	[InlineData(4)]
	[InlineData(9)]
	public void LossyWithAlphaKeepsAlphaExactly(int effort)
	{
		PixelBuffer source = WebPTestImages.Photo(90, 50, alpha: true);
		byte[] file = WebPEncoder.Encode(source, new WebPEncoderOptions { Effort = effort });
		Assert.Equal("VP8X", System.Text.Encoding.ASCII.GetString(file, 12, 4));
		Assert.NotEmpty(WebPTestImages.Chunk(file, "ALPH"));
		DecodedImage image = WebPDecoder.Decode(file, null, out WebPMetadata metadata);
		Assert.False(metadata.IsLossless);
		Assert.True(metadata.HasAlpha);
		PixelBuffer decoded = image.Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format32bppArgb, decoded.Layout);
		uint[] a = WebPTestImages.Argb(source);
		uint[] b = WebPTestImages.Argb(decoded);
		for (int i = 0; i < a.Length; i++)
		{
			Assert.Equal(a[i] >> 24, b[i] >> 24);
		}
	}

	[Theory]
	[InlineData(WebPAlpha.FilterNone)]
	[InlineData(WebPAlpha.FilterHorizontal)]
	[InlineData(WebPAlpha.FilterVertical)]
	[InlineData(WebPAlpha.FilterGradient)]
	public void AlphaFiltersRoundTrip(int filter)
	{
		byte[] alpha = new byte[23 * 11];
		new Random(filter).NextBytes(alpha);
		byte[] residuals = new byte[alpha.Length];
		WebPAlpha.Filter(alpha, 23, 11, filter, residuals);
		WebPAlpha.Unfilter(residuals, 23, 11, filter);
		Assert.Equal(alpha, residuals);
	}

	[Fact]
	public void RawAlphaChunkIsDecoded()
	{
		// Hand-built: VP8X + ALPH (compression 0, gradient filter) + the VP8 stream of our own encoder.
		PixelBuffer source = WebPTestImages.Photo(20, 10);
		byte[] vp8 = WebPTestImages.Chunk(WebPEncoder.Encode(source), "VP8 ");
		byte[] alpha = new byte[200];
		for (int i = 0; i < alpha.Length; i++)
		{
			alpha[i] = (byte)(i * 7);
		}

		byte[] alph = new byte[201];
		alph[0] = WebPAlpha.FilterGradient << 2;
		WebPAlpha.Filter(alpha, 20, 10, WebPAlpha.FilterGradient, alph.AsSpan(1));
		byte[] file = WebPTestImages.Riff(("VP8X", WebPTestImages.Vp8X(0x10, 20, 10)), ("ALPH", alph), ("VP8 ", vp8));
		PixelBuffer decoded = WebPDecoder.Decode(file).Frames[0].Pixels;
		uint[] argb = WebPTestImages.Argb(decoded);
		for (int i = 0; i < 200; i++)
		{
			Assert.Equal(alpha[i], (byte)(argb[i] >> 24));
		}
	}

	[Fact]
	public void LossyVp8XWithoutAlphaIs24bpp()
	{
		PixelBuffer source = WebPTestImages.Photo(20, 10);
		byte[] vp8 = WebPTestImages.Chunk(WebPEncoder.Encode(source), "VP8 ");
		byte[] file = WebPTestImages.Riff(("VP8X", WebPTestImages.Vp8X(0, 20, 10)), ("VP8 ", vp8), ("XYZW", new byte[3]));
		Assert.Equal(PixelLayout.Format24bppRgb, WebPDecoder.Decode(file).Frames[0].Pixels.Layout);
	}

	[Fact]
	public void MetadataRoundTrips()
	{
		byte[] icc = new byte[130];
		new Random(9).NextBytes(icc);
		byte[] xmp = "<x:xmpmeta xmlns:x='adobe:ns:meta/'/>"u8.ToArray();
		var properties = new List<PropertyEntry>
		{
			new(PropertyTags.IccProfile, PropertyTags.TypeByte, icc),
			PropertyTags.Ascii(PropertyTags.Artist, "Ice Tea"),
		};
		foreach (bool lossless in new[] { false, true })
		{
			byte[] file = WebPEncoder.Encode(WebPTestImages.Photo(16, 16), new WebPEncoderOptions { Lossless = lossless, Properties = properties, Xmp = xmp });
			DecodedImage image = WebPDecoder.Decode(file, null, out WebPMetadata metadata);
			Assert.True(metadata.IsExtended);
			Assert.Equal(icc, metadata.IccProfile);
			Assert.Equal(xmp, metadata.Xmp);
			Assert.Equal(icc, image.Properties.Single(p => p.Id == PropertyTags.IccProfile).Value);
			Assert.Equal("Ice Tea\0"u8.ToArray(), image.Properties.Single(p => p.Id == PropertyTags.Artist).Value);
			Assert.Equal(PixelLayout.Format24bppRgb == image.Frames[0].Pixels.Layout, !lossless);
		}
	}

	[Fact]
	public void AnimationRoundTripsWithDelaysAndLoopCount()
	{
		var frames = new List<WebPEncoderFrame>();
		for (int f = 0; f < 4; f++)
		{
			PixelBuffer frame = WebPTestImages.Palette(30, 20, 7, seed: 1);
			// Change a moving rectangle so frames are cropped.
			for (int y = 5; y < 12; y++)
			{
				for (int x = 3 + (f * 5); x < 9 + (f * 5); x++)
				{
					BinaryPrimitives.WriteUInt32LittleEndian(frame.Data.AsSpan((y * frame.Stride) + (x * 4)), 0x80FF0000u + (uint)f);
				}
			}

			frames.Add(new WebPEncoderFrame(frame, 40 + (f * 10)));
		}

		frames.Add(new WebPEncoderFrame(frames[3].Pixels.Clone(), 500)); // unchanged frame
		byte[] file = WebPEncoder.EncodeAnimation(frames, new WebPEncoderOptions { Lossless = true, LoopCount = 3 });
		DecodedImage image = WebPDecoder.Decode(file, null, out WebPMetadata metadata);
		Assert.True(metadata.IsAnimated);
		Assert.Equal(5, image.Frames.Count);
		Assert.Equal(3, image.LoopCount);
		for (int f = 0; f < 5; f++)
		{
			Assert.Equal(WebPTestImages.Argb(frames[f].Pixels), WebPTestImages.Argb(image.Frames[f].Pixels));
			Assert.Equal(frames[f].DurationMilliseconds, image.Frames[f].DelayMilliseconds);
		}

		PropertyEntry delays = image.Properties.Single(p => p.Id == PropertyTags.FrameDelay);
		Assert.Equal(PropertyTags.TypeLong, delays.Type);
		Assert.Equal(60, BinaryPrimitives.ReadInt32LittleEndian(delays.Value.AsSpan(8)));
		PropertyEntry loop = image.Properties.Single(p => p.Id == PropertyTags.LoopCount);
		Assert.Equal(3, BinaryPrimitives.ReadUInt16LittleEndian(loop.Value));
	}

	[Fact]
	public void LossyAnimationDecodes()
	{
		var frames = new List<WebPEncoderFrame>
		{
			new(WebPTestImages.Photo(48, 32, alpha: true, seed: 1), 100),
			new(WebPTestImages.Photo(48, 32, alpha: false, seed: 2), 100),
		};
		DecodedImage image = WebPDecoder.Decode(WebPEncoder.EncodeAnimation(frames));
		Assert.Equal(2, image.Frames.Count);
		Assert.All(image.Frames, f => Assert.Equal(PixelLayout.Format32bppArgb, f.Pixels.Layout));
		Assert.True(WebPTestImages.PsnrLuma(frames[1].Pixels, image.Frames[1].Pixels) > 28);
	}

	[Fact]
	public void BlendingAndDisposalFollowRfc()
	{
		// Hand-built animation: frame 1 opaque red full canvas (dispose to background); frame 2 is a half-transparent
		// blue 2x2 square at (2, 2) alpha-blended; frame 3 a 2x2 green square at (0, 0) without blending.
		PixelBuffer Solid(int w, int h, uint argb)
		{
			var b = new PixelBuffer(w, h, PixelLayout.Format32bppArgb);
			for (int i = 0; i < w * h; i++)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(b.Data.AsSpan(i * 4), argb);
			}

			return b;
		}

		byte[] Frame(int x, int y, PixelBuffer pixels, int flags)
		{
			byte[] vp8l = WebPTestImages.Chunk(WebPEncoder.Encode(pixels, new WebPEncoderOptions { Lossless = true }), "VP8L");
			byte[] payload = new byte[16 + 8 + vp8l.Length + (vp8l.Length & 1)];
			payload[0] = (byte)(x / 2);
			payload[3] = (byte)(y / 2);
			payload[6] = (byte)(pixels.Width - 1);
			payload[9] = (byte)(pixels.Height - 1);
			payload[12] = 10;
			payload[15] = (byte)flags;
			"VP8L"u8.CopyTo(payload.AsSpan(16));
			BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(20), vp8l.Length);
			vp8l.CopyTo(payload, 24);
			return payload;
		}

		byte[] anim = new byte[6];
		byte[] file = WebPTestImages.Riff(
			("VP8X", WebPTestImages.Vp8X(0x12, 4, 4)),
			("ANIM", anim),
			("ANMF", Frame(0, 0, Solid(4, 4, 0xFFFF0000u), 0x01)),
			("ANMF", Frame(2, 2, Solid(2, 2, 0x800000FFu), 0x00)),
			("ANMF", Frame(0, 0, Solid(2, 2, 0x4000FF00u), 0x02)));
		DecodedImage image = WebPDecoder.Decode(file);
		Assert.Equal(3, image.Frames.Count);
		Assert.Equal(0xFFFF0000u, PixelTestHelper.Argb(image.Frames[0].Pixels, 3, 3));

		// Frame 1 was disposed to transparent, so frame 2 blends onto transparent: its own colour.
		Assert.Equal(0u, PixelTestHelper.Argb(image.Frames[1].Pixels, 0, 0));
		Assert.Equal(0x800000FFu, PixelTestHelper.Argb(image.Frames[1].Pixels, 3, 3));

		// Frame 3 overwrites without blending.
		Assert.Equal(0x4000FF00u, PixelTestHelper.Argb(image.Frames[2].Pixels, 1, 1));
		Assert.Equal(0x800000FFu, PixelTestHelper.Argb(image.Frames[2].Pixels, 2, 2));
	}

	[Fact]
	public void AlphaBlendingUsesRfcFormula()
	{
		PixelBuffer Solid(uint argb)
		{
			var b = new PixelBuffer(2, 2, PixelLayout.Format32bppArgb);
			for (int i = 0; i < 4; i++)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(b.Data.AsSpan(i * 4), argb);
			}

			return b;
		}

		var frames = new[] { new WebPEncoderFrame(Solid(0xFF0000FFu), 10), new WebPEncoderFrame(Solid(0x80FF0000u), 10) };
		byte[] file = WebPEncoder.EncodeAnimation(frames, new WebPEncoderOptions { Lossless = true });

		// Set the blending bit of the second ANMF to 0 (alpha-blend).
		int second = IndexOf(file, "ANMF"u8, IndexOf(file, "ANMF"u8, 0) + 4);
		file[second + 8 + 15] &= 0xFD;
		DecodedImage image = WebPDecoder.Decode(file);
		uint blended = PixelTestHelper.Argb(image.Frames[1].Pixels, 0, 0);

		// blend.A = 128 + 255 * 127/255 = 255; RGB = (src * 128 + dst * 255 * 127/255) / 255.
		Assert.Equal(0xFF8000_7Fu, blended);
	}

	private static int IndexOf(byte[] data, ReadOnlySpan<byte> pattern, int start)
	{
		int i = data.AsSpan(start).IndexOf(pattern);
		return i < 0 ? -1 : start + i;
	}
}
