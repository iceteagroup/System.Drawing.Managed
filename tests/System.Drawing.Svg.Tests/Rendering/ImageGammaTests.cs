// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Drawing.Svg.Rendering;
using Xunit;
using static System.Drawing.Svg.Tests.Rendering.RenderTestHelpers;

namespace System.Drawing.Svg.Tests.Rendering;

/// <summary>PNG gAMA handling of raster images (PngGamma: the renderer corrects, the library follows GDI+).</summary>
public class ImageGammaTests
{
	[Fact]
	public void ReadsTheGammaChunk()
	{
		Assert.Equal(1.0, PngGamma.ReadFileGamma(GrayPng(128, ("gAMA", BigEndian(100000)))));
		Assert.Equal(0.45455, PngGamma.ReadFileGamma(GrayPng(128, ("gAMA", BigEndian(45455)))));
	}

	[Fact]
	public void IgnoresMissingInvalidOrOverriddenGamma()
	{
		Assert.Null(PngGamma.ReadFileGamma(GrayPng(128)));
		Assert.Null(PngGamma.ReadFileGamma(GrayPng(128, ("gAMA", BigEndian(0)))));
		Assert.Null(PngGamma.ReadFileGamma(GrayPng(128, ("gAMA", new byte[] { 1, 2 }))));
		Assert.Null(PngGamma.ReadFileGamma(GrayPng(128, ("sRGB", new byte[] { 0 }), ("gAMA", BigEndian(100000)))));
		Assert.Null(PngGamma.ReadFileGamma(GrayPng(128, ("gAMA", BigEndian(100000)), ("iCCP", new byte[] { (byte)'a', 0, 0 }))));
		Assert.Null(PngGamma.ReadFileGamma(new byte[] { 1, 2, 3 }));
		Assert.Null(PngGamma.ReadFileGamma(Array.Empty<byte>()));
	}

	[Fact]
	public void TruncatedChunksDoNotThrow()
	{
		byte[] png = GrayPng(128, ("gAMA", BigEndian(100000)));
		for (int length = 0; length < 60; length++)
		{
			PngGamma.ReadFileGamma(png.AsSpan(0, Math.Min(length, png.Length)).ToArray());
		}
	}

	[Fact]
	public void BuildsTheCorrectionTable()
	{
		byte[] table = PngGamma.BuildTable(1 / 2.2);
		Assert.Equal(0, table[0]);
		Assert.Equal(255, table[255]);
		Assert.Equal(186, table[128]);
	}

	[Theory]
	[InlineData(100000, 186)]
	[InlineData(45455, 128)]
	[InlineData(-1, 128)]
	public void CorrectsLinearImages(int gamma, int expected)
	{
		byte[] png = gamma < 0 ? GrayPng(128) : GrayPng(128, ("gAMA", BigEndian((uint)gamma)));
		string svg = "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><image width='10' height='10' href='data:image/png;base64,"
			+ Convert.ToBase64String(png) + "'/></svg>";
		using Bitmap b = RenderSvg(svg, 10, 10);
		AssertPixel(b, 5, 5, Rgb(expected, expected, expected), 2);
	}

	/// <summary>A 4×4 opaque grey PNG with extra chunks inserted after IHDR.</summary>
	private static byte[] GrayPng(byte value, params (string Type, byte[] Data)[] chunks)
	{
		using var bitmap = new Bitmap(4, 4, PixelFormat.Format32bppArgb);
		for (int y = 0; y < 4; y++)
		{
			for (int x = 0; x < 4; x++)
			{
				bitmap.SetPixel(x, y, Color.FromArgb(255, value, value, value));
			}
		}

		using var stream = new MemoryStream();
		bitmap.Save(stream, ImageFormat.Png);
		byte[] png = stream.ToArray();

		// Signature (8) + IHDR (4 length + 4 type + 13 data + 4 CRC).
		const int afterHeader = 8 + 25;
		using var output = new MemoryStream();
		output.Write(png, 0, afterHeader);
		foreach ((string type, byte[] data) in chunks)
		{
			byte[] typeBytes = global::System.Text.Encoding.ASCII.GetBytes(type);
			output.Write(BigEndian((uint)data.Length), 0, 4);
			output.Write(typeBytes, 0, 4);
			output.Write(data, 0, data.Length);
			byte[] crcInput = new byte[4 + data.Length];
			typeBytes.CopyTo(crcInput, 0);
			data.CopyTo(crcInput, 4);
			output.Write(BigEndian(Crc32(crcInput)), 0, 4);
		}

		output.Write(png, afterHeader, png.Length - afterHeader);
		return output.ToArray();
	}

	private static byte[] BigEndian(uint value) => new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value };

	private static uint Crc32(byte[] data)
	{
		uint crc = 0xFFFFFFFFu;
		foreach (byte b in data)
		{
			crc ^= b;
			for (int k = 0; k < 8; k++)
			{
				crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
			}
		}

		return ~crc;
	}
}
