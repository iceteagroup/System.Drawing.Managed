// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.WebP;
using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.WebP;

public class WebPDecoderTests
{
	[Fact]
	public void HandBuiltLosslessStreamWithCacheAndBackReferences()
	{
		const uint A = 0xFF140A1Eu;
		const uint B = 0xFF140B1Eu;
		const int cacheBits = 4;
		int hashA = (int)(unchecked(A * 0x1E35A7BDu) >> (32 - cacheBits));
		int hashB = (int)(unchecked(B * 0x1E35A7BDu) >> (32 - cacheBits));
		Assert.NotEqual(hashA, hashB);

		var w = new Vp8LBitWriter();
		w.WriteBits(0x2F, 8);
		w.WriteBits(3 - 1, 14);
		w.WriteBits(2 - 1, 14);
		w.WriteBits(0, 1);
		w.WriteBits(0, 3);
		w.WriteBits(0, 1); // no transform
		w.WriteBits(1, 1); // colour cache
		w.WriteBits(cacheBits, 4);
		w.WriteBits(0, 1); // no meta prefix codes

		// Green: literals 10 and 11, length prefix 2 (length 3), cache index of A.
		uint[] greenFrequencies = new uint[256 + 24 + (1 << cacheBits)];
		greenFrequencies[10] = 1;
		greenFrequencies[11] = 1;
		greenFrequencies[256 + 2] = 1;
		greenFrequencies[280 + hashA] = 1;
		byte[] bits = new byte[greenFrequencies.Length];
		ushort[] codes = new ushort[greenFrequencies.Length];
		Vp8LHuffmanEncoder.WriteCode(w, greenFrequencies, bits, codes);

		// Red, blue, alpha, distance: simple one-symbol codes (zero bits per symbol).
		WriteSimple(w, 0x14);
		WriteSimple(w, 0x1E);
		WriteSimple(w, 0xFF);
		WriteSimple(w, 0); // distance prefix 0 = distance code 1 = the pixel above

		void Green(int symbol) => w.WriteBits(codes[symbol], bits[symbol]);
		Green(10); // A
		Green(11); // B
		Green(280 + hashA); // A from the cache
		Green(256 + 2); // copy 3 pixels from one row above
		byte[] stream = w.ToArray();

		byte[] file = WebPTestImages.Riff(("VP8L", stream));
		PixelBuffer decoded = WebPDecoder.Decode(file).Frames[0].Pixels;
		Assert.Equal(new[] { A, B, A, A, B, A }, WebPTestImages.Argb(decoded));
	}

	[Fact]
	public void TrivialVp8LHeaderReading()
	{
		Vp8LDecoder.ReadHeader(new byte[] { 0x2F, 0xFF, 0x3F, 0x00, 0x10 }, out int width, out int height, out bool alpha);
		Assert.Equal(16384, width);
		Assert.Equal(1, height);
		Assert.True(alpha);
		Assert.Throws<InvalidDataException>(() => Vp8LDecoder.ReadHeader(new byte[] { 0x2F, 0, 0, 0, 0x20 }, out _, out _, out _));
	}

	public static IEnumerable<object[]> InvalidFiles()
	{
		byte[] lossless = WebPEncoder.Encode(WebPTestImages.Photo(9, 7), new WebPEncoderOptions { Lossless = true });
		byte[] lossy = WebPEncoder.Encode(WebPTestImages.Photo(9, 7));
		byte[] vp8l = WebPTestImages.Chunk(lossless, "VP8L");
		byte[] vp8 = WebPTestImages.Chunk(lossy, "VP8 ");

		yield return new object[] { "empty", Array.Empty<byte>() };
		yield return new object[] { "not riff", "RIFX\0\0\0\0WEBPVP8 "u8.ToArray() };
		yield return new object[] { "truncated riff", lossless.AsSpan(0, lossless.Length - 5).ToArray() };
		yield return new object[] { "no chunks", WebPTestImages.Riff() };
		yield return new object[] { "unknown first chunk", WebPTestImages.Riff(("ABCD", new byte[4])) };
		yield return new object[] { "bad vp8l signature", WebPTestImages.Riff(("VP8L", new byte[] { 0x2E, 0, 0, 0, 0, 0 })) };
		yield return new object[] { "vp8l version", WebPTestImages.Riff(("VP8L", new byte[] { 0x2F, 0, 0, 0, 0xE0, 0 })) };
		yield return new object[] { "vp8l truncated", WebPTestImages.Riff(("VP8L", vp8l.AsSpan(0, vp8l.Length / 2).ToArray())) };
		yield return new object[] { "vp8 interframe", WebPTestImages.Riff(("VP8 ", Patch(vp8, 0, (byte)(vp8[0] | 1)))) };
		yield return new object[] { "vp8 start code", WebPTestImages.Riff(("VP8 ", Patch(vp8, 3, 0))) };
		yield return new object[] { "vp8 zero size", WebPTestImages.Riff(("VP8 ", Patch(Patch(vp8, 6, 0), 7, 0))) };
		yield return new object[] { "vp8 first partition too long", WebPTestImages.Riff(("VP8 ", Patch(vp8, 2, 0xFF))) };
		yield return new object[] { "vp8x canvas mismatch", WebPTestImages.Riff(("VP8X", WebPTestImages.Vp8X(0, 10, 7)), ("VP8L", vp8l)) };
		yield return new object[] { "vp8x no image", WebPTestImages.Riff(("VP8X", WebPTestImages.Vp8X(0, 9, 7)), ("EXIF", new byte[2])) };
		yield return new object[] { "vp8x short", WebPTestImages.Riff(("VP8X", new byte[6])) };
		yield return new object[] { "animation without frames", WebPTestImages.Riff(("VP8X", WebPTestImages.Vp8X(0x02, 9, 7)), ("ANIM", new byte[6])) };
		yield return new object[] { "frame outside canvas", WebPTestImages.Riff(("VP8X", WebPTestImages.Vp8X(0x02, 9, 7)), ("ANIM", new byte[6]), ("ANMF", Anmf(2, 0, 9, 7, "VP8L", vp8l))) };
		yield return new object[] { "frame size mismatch", WebPTestImages.Riff(("VP8X", WebPTestImages.Vp8X(0x02, 20, 20)), ("ANIM", new byte[6]), ("ANMF", Anmf(0, 0, 8, 7, "VP8L", vp8l))) };
		yield return new object[] { "chunk size beyond riff", Patch(lossless, 18, 0xFF) };
		yield return new object[] { "alpha bad compression", WebPTestImages.Riff(("VP8X", WebPTestImages.Vp8X(0x10, 9, 7)), ("ALPH", new byte[] { 2 }), ("VP8 ", vp8)) };
		yield return new object[] { "alpha raw truncated", WebPTestImages.Riff(("VP8X", WebPTestImages.Vp8X(0x10, 9, 7)), ("ALPH", new byte[10]), ("VP8 ", vp8)) };
	}

	[Theory]
	[MemberData(nameof(InvalidFiles))]
	public void InvalidFilesThrowInvalidData(string name, byte[] file)
	{
		var e = Record.Exception(() => WebPDecoder.Decode(file));
		Assert.True(e is InvalidDataException, $"{name}: {e?.GetType().Name ?? "no exception"} {e?.Message}");
	}

	[Fact]
	public void TransformUsedTwiceIsRejected()
	{
		var w = new Vp8LBitWriter();
		w.WriteBits(0x2F, 8);
		w.WriteBits(0, 28);
		w.WriteBits(0, 4);
		w.WriteBits(1, 1);
		w.WriteBits(2, 2); // subtract green
		w.WriteBits(1, 1);
		w.WriteBits(2, 2); // again
		w.WriteBits(0, 32);
		Assert.Throws<InvalidDataException>(() => WebPDecoder.Decode(WebPTestImages.Riff(("VP8L", w.ToArray()))));
	}

	[Fact]
	public void IncompletePrefixCodeIsRejected()
	{
		Assert.Throws<InvalidDataException>(() => new Vp8LPrefixCodes(1 << 16).Add(new byte[] { 1, 2, 0, 0 }));
		Assert.Throws<InvalidDataException>(() => new Vp8LPrefixCodes(1 << 16).Add(new byte[] { 1, 1, 1 }));
		Assert.Throws<InvalidDataException>(() => new Vp8LPrefixCodes(1 << 16).Add(new byte[4]));
	}

	[Fact]
	public void LimitsAreAppliedBeforeAllocating()
	{
		byte[] file = WebPEncoder.Encode(WebPTestImages.Photo(64, 64), new WebPEncoderOptions { Lossless = true });
		Assert.Throws<InvalidDataException>(() => WebPDecoder.Decode(file, new CodecLimits { MaxPixels = 1000 }));
		Assert.Throws<InvalidDataException>(() => WebPDecoder.Decode(file, new CodecLimits { MaxDimension = 32 }));

		// A tiny file claiming a 16384 x 16384 VP8X canvas with 2000 frames.
		byte[] frame = WebPTestImages.Chunk(WebPEncoder.Encode(WebPTestImages.Photo(1, 1), new WebPEncoderOptions { Lossless = true }), "VP8L");
		var chunks = new List<(string, byte[])> { ("VP8X", WebPTestImages.Vp8X(0x12, 16384, 16384)), ("ANIM", new byte[6]) };
		for (int i = 0; i < 2000; i++)
		{
			chunks.Add(("ANMF", Anmf(0, 0, 1, 1, "VP8L", frame)));
		}

		byte[] huge = WebPTestImages.Riff(chunks.ToArray());
		long before = GC.GetAllocatedBytesForCurrentThread();
		Assert.Throws<InvalidDataException>(() => WebPDecoder.Decode(huge));
		Assert.Throws<InvalidDataException>(() => WebPDecoder.Decode(huge, new CodecLimits { MaxFrames = 100 }));
		Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 64 << 20);
	}

	[Fact]
	public void IsWebPAndParse()
	{
		byte[] file = WebPEncoder.Encode(WebPTestImages.Photo(33, 21, alpha: true));
		Assert.True(WebPDecoder.IsWebP(file));
		Assert.False(WebPDecoder.IsWebP("RIFF\0\0\0\0WAVE"u8));
		WebPMetadata metadata = WebPDecoder.Parse(file);
		Assert.Equal(33, metadata.Width);
		Assert.Equal(21, metadata.Height);
		Assert.True(metadata.HasAlpha);
		Assert.False(metadata.IsAnimated);
	}

	[Fact]
	public void TrailingDataIsIgnored()
	{
		byte[] file = WebPEncoder.Encode(WebPTestImages.Photo(9, 7), new WebPEncoderOptions { Lossless = true });
		byte[] trailing = file.Concat(new byte[] { 1, 2, 3 }).ToArray();
		Assert.Single(WebPDecoder.Decode(trailing).Frames);
		using var stream = new MemoryStream(file);
		Assert.Single(WebPDecoder.Decode(stream).Frames);
	}

	internal static byte[] Anmf(int x, int y, int width, int height, string fourcc, byte[] bitstream)
	{
		byte[] payload = new byte[16 + 8 + bitstream.Length + (bitstream.Length & 1)];
		payload[0] = (byte)(x / 2);
		payload[3] = (byte)(y / 2);
		payload[6] = (byte)(width - 1);
		payload[7] = (byte)((width - 1) >> 8);
		payload[9] = (byte)(height - 1);
		payload[10] = (byte)((height - 1) >> 8);
		payload[15] = 0x02;
		System.Text.Encoding.ASCII.GetBytes(fourcc).CopyTo(payload, 16);
		BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(20), bitstream.Length);
		bitstream.CopyTo(payload, 24);
		return payload;
	}

	private static byte[] Patch(byte[] data, int index, byte value)
	{
		byte[] copy = (byte[])data.Clone();
		copy[index] = value;
		return copy;
	}

	private static void WriteSimple(Vp8LBitWriter w, int symbol)
	{
		w.WriteBits(1, 1); // simple
		w.WriteBits(0, 1); // one symbol
		w.WriteBits(1, 1); // 8-bit symbol
		w.WriteBits((uint)symbol, 8);
	}
}
