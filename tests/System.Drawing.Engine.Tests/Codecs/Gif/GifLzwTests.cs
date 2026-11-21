// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Gif;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Gif;

public class GifLzwTests
{
	[Fact]
	public void HandBuiltStreamWithKwKwKAndWidthGrowth()
	{
		// Indices 1 1 1 1 1 2 2 2, minimum code size 2 (clear 4, end 5). Worked by hand from spec appendix F:
		// codes 4, 1, 6 (KwKwK), 6, 2, 9 (KwKwK), 5; the width grows from 3 to 4 bits once slot 8 is reached.
		byte[] data = GifTestBuilder.Pack((4, 3), (1, 3), (6, 3), (6, 3), (2, 4), (9, 4), (5, 4));
		byte[] output = new byte[8];
		int produced = new GifLzwDecoder().Decode(data, 2, output);
		Assert.Equal(8, produced);
		Assert.Equal(new byte[] { 1, 1, 1, 1, 1, 2, 2, 2 }, output);
	}

	[Fact]
	public void ClearCodeMidStreamResetsTableAndWidth()
	{
		byte[] data = GifTestBuilder.Codes(2, 4, 1, 6, 4, 2, 2, 6, 5);
		byte[] output = new byte[7];
		Assert.Equal(7, new GifLzwDecoder().Decode(data, 2, output));
		Assert.Equal(new byte[] { 1, 1, 1, 2, 2, 2, 2 }, output);
	}

	[Fact]
	public void FullTableWithoutClearKeepsDecodingAt12Bits()
	{
		// Minimum code size 8: slots 258..4095 (3838 entries) fill up after 3839 literal codes. The encoder then keeps
		// emitting 12-bit codes without a Clear (deferred clear); the decoder must neither grow past 12 bits nor add.
		var codes = new List<int> { 256 };
		var expected = new List<byte>();
		for (int i = 0; i < 3839; i++)
		{
			codes.Add(i % 251);
			expected.Add((byte)(i % 251));
		}

		// Slot 258 + j holds (literal j, literal j + 1); use a few of them after the table is full.
		foreach (int j in new[] { 0, 42, 3837 })
		{
			codes.Add(258 + j);
			expected.Add((byte)(j % 251));
			expected.Add((byte)((j + 1) % 251));
		}

		codes.Add(7);
		expected.Add(7);
		codes.Add(256); // the Clear finally arrives
		codes.Add(9);
		expected.Add(9);
		codes.Add(257);

		(int Code, int Width)[] packed = GifTestBuilder.WithWidths(8, codes);
		Assert.Equal(12, packed[^5].Width);
		Assert.Equal(12, packed[^3].Width); // the Clear itself
		Assert.Equal(9, packed[^2].Width);

		byte[] output = new byte[expected.Count];
		Assert.Equal(expected.Count, new GifLzwDecoder().Decode(GifTestBuilder.Pack(packed), 8, output));
		Assert.Equal(expected.ToArray(), output);
	}

	[Fact]
	public void MissingEndCodeAndTruncationStopQuietly()
	{
		// Widths 3, 3, 3, 3, 4: exactly two bytes, no End of Information.
		byte[] data = GifTestBuilder.Codes(2, 4, 1, 6, 6, 2);
		Assert.Equal(2, data.Length);
		byte[] output = new byte[100];
		Assert.Equal(6, new GifLzwDecoder().Decode(data, 2, output));
		Assert.Equal(0, new GifLzwDecoder().Decode(ReadOnlySpan<byte>.Empty, 2, output));
	}

	[Fact]
	public void UndefinedCodeEndsTheImage()
	{
		// After "1" only slot 6 can be referenced (KwKwK); 7 is undefined.
		byte[] data = GifTestBuilder.Codes(2, 4, 1, 7, 1, 5);
		byte[] output = new byte[10];
		Assert.Equal(1, new GifLzwDecoder().Decode(data, 2, output));

		// A first code that is not a literal.
		Assert.Equal(0, new GifLzwDecoder().Decode(GifTestBuilder.Codes(2, 4, 6, 5), 2, output));
	}

	[Fact]
	public void OutputIsClippedToTheImage()
	{
		byte[] data = GifTestBuilder.Codes(2, 4, 1, 6, 7, 5); // 1 + 2 + 3 = 6 indices
		byte[] output = new byte[4];
		Assert.Equal(4, new GifLzwDecoder().Decode(data, 2, output));
		Assert.Equal(new byte[] { 1, 1, 1, 1 }, output);
	}

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	[InlineData(6)]
	[InlineData(7)]
	[InlineData(8)]
	public void LiteralStreamsDecodeForEveryMinimumCodeSize(int minCodeSize)
	{
		var random = new Random(minCodeSize);
		byte[] indices = new byte[777];
		for (int i = 0; i < indices.Length; i++)
		{
			indices[i] = (byte)random.Next(1 << minCodeSize);
		}

		byte[] output = new byte[indices.Length];
		Assert.Equal(indices.Length, new GifLzwDecoder().Decode(GifTestBuilder.Literals(minCodeSize, indices), minCodeSize, output));
		Assert.Equal(indices, output);
	}

	[Theory]
	[InlineData(1, 1)]
	[InlineData(1, 2)]
	[InlineData(1, 5000)]
	[InlineData(2, 1)]
	[InlineData(2, 3)]
	[InlineData(2, 100_000)]
	[InlineData(3, 17)]
	[InlineData(4, 65_536)]
	[InlineData(5, 4093)]
	[InlineData(6, 12_345)]
	[InlineData(7, 99_999)]
	[InlineData(8, 0)]
	[InlineData(8, 1)]
	[InlineData(8, 4095)]
	[InlineData(8, 200_000)]
	public void EncoderRoundTrips(int minCodeSize, int length)
	{
		var random = new Random((minCodeSize * 1000) + length);
		foreach (int alphabet in new[] { 1, 2, 1 << minCodeSize })
		{
			if (alphabet > (1 << minCodeSize))
			{
				continue;
			}

			byte[] indices = new byte[length];
			for (int i = 0; i < length; i++)
			{
				// Mix runs (long strings, KwKwK) and noise (many table resets).
				indices[i] = (i / 64) % 2 == 0 ? (byte)random.Next(alphabet) : (byte)((i / 300) % alphabet);
			}

			var writer = new GifByteWriter();
			new GifLzwEncoder().Encode(indices, minCodeSize, writer);
			byte[] stream = writer.ToArray();
			Assert.Equal(minCodeSize, stream[0]);

			// Strip the sub-block framing.
			var data = new List<byte>();
			int pos = 1;
			while (stream[pos] != 0)
			{
				Assert.True(stream[pos] <= 255);
				data.AddRange(stream.AsSpan(pos + 1, stream[pos]).ToArray());
				pos += 1 + stream[pos];
			}

			Assert.Equal(stream.Length - 1, pos);
			byte[] output = new byte[length + 10];
			int produced = new GifLzwDecoder().Decode(data.ToArray(), minCodeSize, output);
			Assert.Equal(length, produced);
			Assert.Equal(indices, output.AsSpan(0, length).ToArray());

			// The stream ends with End of Information: decoding into a larger buffer must not read past it.
			Assert.True(EndsWithEoi(data.ToArray(), minCodeSize));
		}
	}

	/// <summary>Walks the code stream with the reference width model and checks the last real code is End of Information.</summary>
	private static bool EndsWithEoi(byte[] data, int minCodeSize)
	{
		int clear = 1 << minCodeSize;
		int width = minCodeSize + 1;
		int next = clear + 2;
		bool first = true;
		int bitPos = 0;
		while (bitPos + width <= data.Length * 8)
		{
			int code = 0;
			for (int b = 0; b < width; b++, bitPos++)
			{
				code |= ((data[bitPos >> 3] >> (bitPos & 7)) & 1) << b;
			}

			if (code == clear + 1)
			{
				return data.Length * 8 - bitPos < 8;
			}

			if (code == clear)
			{
				width = minCodeSize + 1;
				next = clear + 2;
				first = true;
				continue;
			}

			if (!first && next < 4096)
			{
				next++;
			}

			first = false;
			if (next >= (1 << width) && width < 12)
			{
				width++;
			}
		}

		return false;
	}
}
