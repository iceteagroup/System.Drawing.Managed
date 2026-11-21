// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Tiff;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Tiff;

/// <summary>PackBits, LZW and CCITT primitives, against vectors worked out by hand from the specifications.</summary>
public class TiffPrimitiveTests
{
	[Fact]
	public void PackBitsDecodesTheSpecificationExample()
	{
		// TIFF 6.0 section 9.
		byte[] packed = { 0xFE, 0xAA, 0x02, 0x80, 0x00, 0x2A, 0xFD, 0xAA, 0x03, 0x80, 0x00, 0x2A, 0x22, 0xF7, 0xAA };
		byte[] expected =
		{
			0xAA, 0xAA, 0xAA, 0x80, 0x00, 0x2A, 0xAA, 0xAA, 0xAA, 0xAA, 0x80, 0x00, 0x2A, 0x22,
			0xAA, 0xAA, 0xAA, 0xAA, 0xAA, 0xAA, 0xAA, 0xAA, 0xAA, 0xAA,
		};
		byte[] output = new byte[expected.Length];
		Assert.Equal(expected.Length, TiffPackBits.Decode(packed, output));
		Assert.Equal(expected, output);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void PackBitsRoundTrips(int seed)
	{
		var random = new Random(seed);
		byte[] row = new byte[700];
		for (int i = 0; i < row.Length; i++)
		{
			row[i] = random.Next(4) == 0 ? (byte)random.Next(256) : (byte)(i / 37);
		}

		var sink = new TiffByteSink();
		TiffPackBits.EncodeRow(row, sink);
		byte[] output = new byte[row.Length];
		Assert.Equal(row.Length, TiffPackBits.Decode(sink.WrittenSpan, output));
		Assert.Equal(row, output);
	}

	[Fact]
	public void PackBitsStopsAtTheDestination()
	{
		byte[] output = new byte[3];
		Assert.Equal(3, TiffPackBits.Decode(new byte[] { 0x81, 7 }, output));
		Assert.Equal(new byte[] { 7, 7, 7 }, output);
	}

	[Fact]
	public void LzwDecodesHandWorkedVector()
	{
		// "ABABABA": Clear, 'A', 'B', 258 (AB), 260 (ABA), EOI - all 9 bits, MSB first (TIFF 6.0 section 13).
		byte[] data = PackCodes(new[] { 256, 65, 66, 258, 260, 257 }, _ => 9, msbFirst: true);
		byte[] output = new byte[7];
		Assert.Equal(7, TiffLzw.Decode(data, output));
		Assert.Equal("ABABABA"u8.ToArray(), output);
	}

	[Fact]
	public void LzwDecodesOldStyleLsbFirstData()
	{
		byte[] data = PackCodes(new[] { 256, 65, 66, 258, 260, 257 }, _ => 9, msbFirst: false);
		Assert.Equal(0, data[0]);
		Assert.Equal(1, data[1] & 1);
		byte[] output = new byte[7];
		Assert.Equal(7, TiffLzw.Decode(data, output));
		Assert.Equal("ABABABA"u8.ToArray(), output);
	}

	[Theory]
	[InlineData(0, 10)]
	[InlineData(1, 5000)]
	[InlineData(2, 200_000)]
	[InlineData(3, 1)]
	[InlineData(4, 0)]
	public void LzwRoundTrips(int seed, int length)
	{
		var random = new Random(seed);
		byte[] data = new byte[length];
		for (int i = 0; i < length; i++)
		{
			// Mix of runs and noise, so the table fills and resets several times.
			data[i] = (byte)(random.Next(3) == 0 ? random.Next(256) : (i / 13) & 0x1F);
		}

		var sink = new TiffByteSink();
		TiffLzw.Encode(data, sink);
		byte[] output = new byte[length];
		Assert.Equal(length, TiffLzw.Decode(sink.WrittenSpan, output));
		Assert.Equal(data, output);
	}

	[Fact]
	public void LzwMatchesAnIndependentReferenceEncoderAcrossWidthChanges()
	{
		// The reference below is a plain dictionary LZW written for this test: the code width grows one code early
		// (the first 10-bit code follows the creation of table entry 510), and ClearCode is sent at 4094 entries.
		var random = new Random(9);
		byte[] data = new byte[60_000];
		random.NextBytes(data);
		for (int i = 0; i < data.Length; i++)
		{
			data[i] &= 0x0F;
		}

		byte[] reference = ReferenceLzw(data);
		var sink = new TiffByteSink();
		TiffLzw.Encode(data, sink);
		Assert.Equal(reference, sink.ToArray());
		byte[] output = new byte[data.Length];
		Assert.Equal(data.Length, TiffLzw.Decode(reference, output));
		Assert.Equal(data, output);
	}

	[Fact]
	public void LzwStopsAtInvalidCodesAndTheDestination()
	{
		byte[] data = PackCodes(new[] { 256, 65, 400, 66 }, _ => 9, msbFirst: true);
		byte[] output = new byte[8];
		Assert.Equal(1, TiffLzw.Decode(data, output));

		var sink = new TiffByteSink();
		TiffLzw.Encode(new byte[1000], sink);
		byte[] small = new byte[10];
		Assert.Equal(10, TiffLzw.Decode(sink.WrittenSpan, small));
	}

	[Fact]
	public void FaxCodeTablesArePrefixFree()
	{
		foreach (bool black in new[] { false, true })
		{
			var codes = new List<string>();
			codes.AddRange(black ? TiffFaxCodes.BlackTerminating : TiffFaxCodes.WhiteTerminating);
			codes.AddRange(black ? TiffFaxCodes.BlackMakeup : TiffFaxCodes.WhiteMakeup);
			codes.AddRange(TiffFaxCodes.ExtendedMakeup);
			codes.Add("000000000001");
			Assert.Equal(64 + 27 + 13 + 1, codes.Count);
			double kraft = 0;
			for (int i = 0; i < codes.Count; i++)
			{
				kraft += Math.Pow(2, -codes[i].Length);
				for (int j = 0; j < codes.Count; j++)
				{
					if (i != j)
					{
						Assert.False(codes[j].StartsWith(codes[i], StringComparison.Ordinal), $"{codes[i]} is a prefix of {codes[j]}");
					}
				}
			}

			Assert.True(kraft <= 1.0);
		}
	}

	[Fact]
	public void ModifiedHuffmanDecodesHandWorkedRow()
	{
		// One 8-pixel black row: white run 0 (00110101), black run 8 (000101), padded to a byte boundary.
		byte[] data = { 0b0011_0101, 0b0001_0100 };
		byte[] row = new byte[1];
		Assert.Equal(1, TiffFax.Decode(data, row, 8, 1, 1, TiffFaxMode.ModifiedHuffman, false));
		Assert.Equal(0xFF, row[0]);
	}

	[Fact]
	public void Group4DecodesHandWorkedRows()
	{
		// Row 0 black: H (001), white 0 (00110101), black 8 (000101). Row 1 black again: V0 V0 (a1 = b1 = 0, then
		// a1 = b1 = 8). Row 2 white:
		// a1 = 8 (no change), b1 = 0 (black start), b2 = 8, so b2 < a1 fails, |a1 - b1| = 8: H, white 8 (10011),
		// black 0 (0000110111).
		string bits = "001" + "00110101" + "000101" + "11" + "001" + "10011" + "0000110111" + "000000000001000000000001";
		byte[] data = Bits(bits);
		byte[] rows = new byte[3];
		Assert.Equal(3, TiffFax.Decode(data, rows, 8, 3, 1, TiffFaxMode.Group4, false));
		Assert.Equal(new byte[] { 0xFF, 0xFF, 0x00 }, rows);
	}

	[Theory]
	[InlineData((int)TiffFaxMode.ModifiedHuffman, 1)]
	[InlineData((int)TiffFaxMode.Group3, 2)]
	[InlineData((int)TiffFaxMode.Group4, 3)]
	[InlineData((int)TiffFaxMode.Group4, 4)]
	public void FaxRoundTrips(int mode, int seed)
	{
		var random = new Random(seed);
		foreach (int width in new[] { 1, 7, 8, 13, 64, 1728, 5000 })
		{
			int rows = 23;
			int rowBytes = (width + 7) / 8;
			byte[] image = new byte[rowBytes * rows];
			for (int y = 0; y < rows; y++)
			{
				// Long runs, short runs, copies of the previous row with small shifts (vertical modes) and noise.
				int colour = 0;
				int x = 0;
				while (x < width)
				{
					int run = random.Next(4) switch { 0 => random.Next(1, 4), 1 => random.Next(1, 70), 2 => random.Next(1, 3000), _ => random.Next(1, 10) };
					for (int i = x; i < Math.Min(width, x + run); i++)
					{
						if (colour == 1)
						{
							image[(y * rowBytes) + (i >> 3)] |= (byte)(0x80 >> (i & 7));
						}
					}

					x += run;
					colour ^= 1;
				}

				if (y > 0 && random.Next(3) == 0)
				{
					Array.Copy(image, (y - 1) * rowBytes, image, y * rowBytes, rowBytes);
				}

				int spare = (rowBytes * 8) - width;
				image[(y * rowBytes) + rowBytes - 1] &= (byte)(0xFF << spare);
			}

			var sink = new TiffByteSink();
			TiffFax.Encode(image, width, rows, rowBytes, (TiffFaxMode)mode, sink);
			byte[] decoded = new byte[image.Length];
			Assert.Equal(rows, TiffFax.Decode(sink.WrittenSpan, decoded, width, rows, rowBytes, (TiffFaxMode)mode, false));
			Assert.Equal(image, decoded);
		}
	}

	[Fact]
	public void FaxStopsAtGarbageWithoutThrowing()
	{
		byte[] garbage = new byte[64];
		new Random(3).NextBytes(garbage);
		byte[] rows = new byte[16 * 4];
		foreach (TiffFaxMode mode in Enum.GetValues<TiffFaxMode>())
		{
			try
			{
				TiffFax.Decode(garbage, rows, 30, 16, 4, mode, true);
			}
			catch (NotSupportedException)
			{
				// Uncompressed mode extension.
			}
		}
	}

	internal static byte[] Bits(string bits)
	{
		byte[] data = new byte[(bits.Length + 7) / 8];
		for (int i = 0; i < bits.Length; i++)
		{
			if (bits[i] == '1')
			{
				data[i >> 3] |= (byte)(0x80 >> (i & 7));
			}
		}

		return data;
	}

	internal static byte[] PackCodes(IReadOnlyList<int> codes, Func<int, int> width, bool msbFirst)
	{
		var output = new List<byte>();
		ulong buffer = 0;
		int count = 0;
		for (int i = 0; i < codes.Count; i++)
		{
			int w = width(i);
			if (msbFirst)
			{
				buffer = (buffer << w) | (uint)codes[i];
				count += w;
				while (count >= 8)
				{
					count -= 8;
					output.Add((byte)(buffer >> count));
				}
			}
			else
			{
				buffer |= (ulong)codes[i] << count;
				count += w;
				while (count >= 8)
				{
					output.Add((byte)buffer);
					buffer >>= 8;
					count -= 8;
				}
			}
		}

		if (count > 0)
		{
			output.Add(msbFirst ? (byte)(buffer << (8 - count)) : (byte)buffer);
		}

		return output.ToArray();
	}

	private static byte[] ReferenceLzw(byte[] data)
	{
		var codes = new List<int>();
		var widths = new List<int>();
		var table = new Dictionary<string, int>();
		int next = 258;
		void Emit(int code)
		{
			codes.Add(code);

			// Early change: entries up to next - 1 exist; the decoder knows one fewer.
			int known = next - 1;
			widths.Add(known >= 2047 ? 12 : known >= 1023 ? 11 : known >= 511 ? 10 : 9);
		}

		Emit(256);
		string w = ((char)data[0]).ToString();
		for (int i = 1; i < data.Length; i++)
		{
			string wk = w + (char)data[i];
			if (wk.Length == 1 || table.ContainsKey(wk))
			{
				w = wk;
				continue;
			}

			Emit(w.Length == 1 ? w[0] : table[w]);
			table[wk] = next++;
			if (next == 4094)
			{
				Emit(256);
				table.Clear();
				next = 258;
			}

			w = ((char)data[i]).ToString();
		}

		Emit(w.Length == 1 ? w[0] : table[w]);
		next++;
		Emit(257);
		int index = 0;
		return PackCodes(codes, _ => widths[index++], msbFirst: true);
	}
}
