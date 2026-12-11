// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Svg.Rendering;
using Xunit;
using static System.Drawing.Svg.Tests.Rendering.RenderTestHelpers;

namespace System.Drawing.Svg.Tests.Images;

/// <summary>An <c>&lt;image&gt;</c> is checked against MaxPixels from its header, before the decoder allocates its pixels.</summary>
public class SvgImageHeaderLimitTests
{
	[Fact]
	public void PngHeaderIsProbed()
	{
		Assert.True(RasterHeaderProbe.TryGetDimensions(Png(1234, 567), out long w, out long h));
		Assert.Equal(1234, w);
		Assert.Equal(567, h);
	}

	[Fact]
	public void GifHeaderIsProbed()
	{
		byte[] gif = new byte[16];
		"GIF89a"u8.CopyTo(gif);
		BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(6), 300);
		BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(8), 200);
		Assert.True(RasterHeaderProbe.TryGetDimensions(gif, out long w, out long h));
		Assert.Equal((300, 200), (w, h));
	}

	[Fact]
	public void BmpHeaderIsProbed()
	{
		byte[] bmp = new byte[54];
		bmp[0] = (byte)'B';
		bmp[1] = (byte)'M';
		BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(14), 40);
		BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18), 640);
		BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22), -480);
		Assert.True(RasterHeaderProbe.TryGetDimensions(bmp, out long w, out long h));
		Assert.Equal((640, 480), (w, h));
	}

	[Fact]
	public void JpegHeaderIsProbed()
	{
		// SOI, APP0 (length 4), SOF0 (length 11): precision 8, height 700, width 900.
		byte[] jpeg =
		[
			0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00,
			0xFF, 0xC0, 0x00, 0x0B, 0x08, 0x02, 0xBC, 0x03, 0x84, 0x01, 0x01, 0x11, 0x00,
		];
		Assert.True(RasterHeaderProbe.TryGetDimensions(jpeg, out long w, out long h));
		Assert.Equal((900, 700), (w, h));
	}

	[Fact]
	public void WebPLosslessHeaderIsProbed()
	{
		byte[] webp = new byte[30];
		"RIFF"u8.CopyTo(webp);
		"WEBP"u8.CopyTo(webp.AsSpan(8));
		"VP8L"u8.CopyTo(webp.AsSpan(12));
		webp[20] = 0x2F;
		uint bits = (uint)((100 - 1) | ((50 - 1) << 14));
		BinaryPrimitives.WriteUInt32LittleEndian(webp.AsSpan(21), bits);
		Assert.True(RasterHeaderProbe.TryGetDimensions(webp, out long w, out long h));
		Assert.Equal((100, 50), (w, h));
	}

	[Fact]
	public void UnknownDataHasNoDimensions()
	{
		Assert.False(RasterHeaderProbe.TryGetDimensions([1, 2, 3, 4, 5, 6, 7, 8], out _, out _));
	}

	[Fact]
	public void ImageOverMaxPixelsIsSkippedBeforeDecoding()
	{
		// The header declares 20,000 x 20,000 pixels; the data stops after it. A decode would fail silently, a header
		// check reports the limit.
		string uri = "data:image/png;base64," + Convert.ToBase64String(Png(20_000, 20_000));
		string svg = $"<svg width='10' height='10'><image href='{uri}' width='10' height='10'/></svg>";
		(Bitmap b, SvgRenderResult result) = Render(Load(svg), 10, 10);
		b.Dispose();
		Assert.Contains(result.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded && w.Message.Contains("MaxPixels", StringComparison.Ordinal));
	}

	[Fact]
	public void HeaderDimensionsWhoseProductOverflowsAreOverTheLimit()
	{
		// 4,294,967,295 x 4,294,967,295 wraps a 64-bit product to a negative number, which a multiplying comparison passed.
		Assert.True(RasterHeaderProbe.TryGetDimensions(Png(uint.MaxValue, uint.MaxValue), out long w, out long h));
		Assert.Equal((uint.MaxValue, uint.MaxValue), ((uint)w, (uint)h));
		Assert.True(RasterHeaderProbe.ExceedsPixels(w, h, 64L * 1024 * 1024));
		Assert.True(RasterHeaderProbe.ExceedsPixels(uint.MaxValue, 3, 64L * 1024 * 1024));
		Assert.False(RasterHeaderProbe.ExceedsPixels(8192, 8192, 64L * 1024 * 1024));
		Assert.True(RasterHeaderProbe.ExceedsPixels(8193, 8192, 64L * 1024 * 1024));
		Assert.False(RasterHeaderProbe.ExceedsPixels(uint.MaxValue, 0, 64L * 1024 * 1024));

		string uri = "data:image/png;base64," + Convert.ToBase64String(Png(uint.MaxValue, uint.MaxValue));
		string svg = $"<svg width='10' height='10'><image href='{uri}' width='10' height='10'/></svg>";
		(Bitmap b, SvgRenderResult result) = Render(Load(svg), 10, 10);
		b.Dispose();
		Assert.Contains(result.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded && w.Message.Contains("MaxPixels", StringComparison.Ordinal));
	}

	[Fact]
	public void MaxPixelsLimitIsConfigurable()
	{
		string uri = "data:image/png;base64," + Convert.ToBase64String(Png(100, 100));
		string svg = $"<svg width='10' height='10'><image href='{uri}' width='10' height='10'/></svg>";
		var options = new SvgLoadOptions { Limits = new SvgLimits { MaxPixels = 5_000 } };
		(Bitmap b, SvgRenderResult result) = Render(Load(svg, options), 10, 10);
		b.Dispose();
		Assert.Contains(result.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
	}

	private static byte[] Png(uint width, uint height)
	{
		byte[] data = new byte[33];
		byte[] signature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];
		signature.CopyTo(data, 0);
		BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(8), 13);
		"IHDR"u8.CopyTo(data.AsSpan(12));
		BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(16), width);
		BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(20), height);
		data[24] = 8;
		data[25] = 6;
		return data;
	}
}
