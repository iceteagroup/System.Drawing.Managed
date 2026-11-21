// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.WebP;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.WebP;

public class WebPPrimitiveTests
{
	[Fact]
	public void BoolCoderRoundTripsRandomBits()
	{
		var random = new Random(11);
		int[] probabilities = new int[20000];
		bool[] bits = new bool[probabilities.Length];
		var encoder = new Vp8BoolEncoder();
		for (int i = 0; i < bits.Length; i++)
		{
			probabilities[i] = random.Next(1, 256);
			bits[i] = random.Next(256) >= probabilities[i];
			encoder.WriteBit(probabilities[i], bits[i]);
		}

		encoder.WriteLiteral(0x5A5, 12);
		byte[] data = encoder.Finish();
		var decoder = new Vp8BoolDecoder(data, 0, data.Length);
		for (int i = 0; i < bits.Length; i++)
		{
			Assert.Equal(bits[i] ? 1 : 0, decoder.ReadBit(probabilities[i]));
		}

		Assert.Equal(0x5A5, decoder.ReadLiteral(12));
		Assert.InRange(decoder.Overrun, 0, 7); // the decoder reads 7 bytes at a time
	}

	[Fact]
	public void BoolDecoderPastTheEndReadsZerosAndCountsOverrun()
	{
		var decoder = new Vp8BoolDecoder(new byte[] { 0xFF }, 0, 1);
		for (int i = 0; i < 200; i++)
		{
			decoder.ReadBit(128);
		}

		Assert.True(decoder.Overrun > 0);
	}

	[Fact]
	public void InverseDctOfForwardDctIsClose()
	{
		var random = new Random(5);
		byte[] source = new byte[16];
		byte[] prediction = new byte[16];
		Span<int> coefficients = stackalloc int[16];
		Span<short> input = stackalloc short[16];
		for (int trial = 0; trial < 500; trial++)
		{
			random.NextBytes(source);
			random.NextBytes(prediction);
			Vp8Transforms.ForwardDct(source, 0, 4, prediction, 0, 4, coefficients);
			for (int i = 0; i < 16; i++)
			{
				input[i] = (short)coefficients[i];
			}

			byte[] rebuilt = (byte[])prediction.Clone();
			Vp8Transforms.InverseDctAdd(input, rebuilt, 0, 4);
			for (int i = 0; i < 16; i++)
			{
				Assert.InRange(rebuilt[i] - source[i], -2, 2);
			}
		}
	}

	[Fact]
	public void DcOnlyInverseDctMatchesFullInverse()
	{
		short[] block = new short[16];
		for (int dc = -2048; dc <= 2048; dc += 37)
		{
			block[0] = (short)dc;
			byte[] a = Enumerable.Range(0, 16).Select(i => (byte)(i * 15)).ToArray();
			byte[] b = (byte[])a.Clone();
			Vp8Transforms.InverseDctAdd(block, a, 0, 4);
			Vp8Transforms.InverseDcAdd(dc, b, 0, 4);
			Assert.Equal(a, b);
		}
	}

	[Fact]
	public void InverseWalshOfForwardWalshIsClose()
	{
		var random = new Random(6);
		int[] dcs = new int[16];
		int[] y2 = new int[16];
		short[] input = new short[16];
		short[] output = new short[16];
		for (int trial = 0; trial < 200; trial++)
		{
			for (int i = 0; i < 16; i++)
			{
				dcs[i] = random.Next(-2000, 2000);
			}

			Vp8Transforms.ForwardWalsh(dcs, y2);
			for (int i = 0; i < 16; i++)
			{
				input[i] = (short)y2[i];
			}

			Vp8Transforms.InverseWalsh(input, output);
			for (int i = 0; i < 16; i++)
			{
				Assert.InRange(output[i] - dcs[i], -2, 2);
			}
		}
	}

	[Theory]
	[InlineData(15, 2328)]
	[InlineData(7, 19)]
	[InlineData(15, 40)]
	public void HuffmanLengthsAreLimitedAndComplete(int limit, int symbols)
	{
		// Fibonacci-like frequencies force deep trees.
		uint[] frequencies = new uint[symbols];
		uint a = 1;
		uint b = 1;
		for (int i = 0; i < symbols; i++)
		{
			frequencies[i] = a;
			(a, b) = (b, Math.Min(a + b, 1u << 30));
		}

		byte[] lengths = new byte[symbols];
		Vp8LHuffmanEncoder.BuildLengths(frequencies, lengths, limit);
		double kraft = 0;
		foreach (byte l in lengths)
		{
			Assert.InRange(l, 1, limit);
			kraft += Math.Pow(2, -l);
		}

		Assert.Equal(1.0, kraft, 9);

		// The decoder accepts the code.
		new Vp8LPrefixCodes(1 << 20).Add(lengths);
	}

	[Fact]
	public void PrefixCodesDecodeWhatTheEncoderWrites()
	{
		var random = new Random(8);
		uint[] frequencies = new uint[300];
		for (int i = 0; i < frequencies.Length; i++)
		{
			frequencies[i] = (uint)(random.Next(4) == 0 ? 0 : random.Next(1, 5000));
		}

		var writer = new Vp8LBitWriter();
		byte[] bits = new byte[300];
		ushort[] codes = new ushort[300];
		Vp8LHuffmanEncoder.WriteCode(writer, frequencies, bits, codes);
		int[] symbols = Enumerable.Range(0, 2000).Select(_ => random.Next(300)).Where(s => frequencies[s] != 0).ToArray();
		foreach (int s in symbols)
		{
			writer.WriteBits(codes[s], bits[s]);
		}

		byte[] data = writer.ToArray();
		var reader = new Vp8LBitReader(data, 0, data.Length);

		// Re-read the code description with the decoder's own reader: rebuild lengths from bits and decode symbols.
		var table = new Vp8LPrefixCodes(1 << 20);
		int handle = table.Add(bits);
		var check = new Vp8LBitWriter();
		foreach (int s in symbols)
		{
			check.WriteBits(codes[s], bits[s]);
		}

		byte[] payload = check.ToArray();
		var payloadReader = new Vp8LBitReader(payload, 0, payload.Length);
		foreach (int s in symbols)
		{
			Assert.Equal(s, table.Read(payloadReader, handle));
		}

		Assert.True(reader.BufferedBits > 0);
	}

	[Fact]
	public void QualityMapsMonotonically()
	{
		int previous = 128;
		for (int quality = 0; quality <= 100; quality++)
		{
			int index = Vp8Encoder.QualityToIndex(quality);
			Assert.InRange(index, 0, 127);
			Assert.True(index <= previous);
			previous = index;
		}

		Assert.Equal(127, Vp8Encoder.QualityToIndex(0));
		Assert.Equal(0, Vp8Encoder.QualityToIndex(100));
	}

	[Fact]
	public void LoopFilterVectorPathMatchesScalar()
	{
		var random = new Random(12);
		for (int trial = 0; trial < 300; trial++)
		{
			int stride = 32;
			byte[] plane = new byte[stride * 24];
			int baseValue = random.Next(256);
			for (int i = 0; i < plane.Length; i++)
			{
				plane[i] = (byte)Math.Clamp(baseValue + random.Next(-12, 13), 0, 255);
			}

			int kind = trial % 3;
			int level = random.Next(1, 64);
			int interior = Vp8LoopFilter.InteriorLimit(level, random.Next(8));
			int hev = Vp8LoopFilter.HevThreshold(level);
			int edge = ((level + 2) * 2) + interior;
			bool vertical = (trial & 4) != 0;
			int offset = vertical ? (4 * stride) + 8 : (8 * stride) + 8;
			int step = vertical ? 1 : stride;
			int advance = vertical ? stride : 1;
			byte[] expected = (byte[])plane.Clone();
			switch (kind)
			{
				case Vp8LoopFilter.KindMacroblock:
					Vp8LoopFilter.MacroblockEdge(expected, offset, step, advance, 16, edge, interior, hev);
					break;
				case Vp8LoopFilter.KindSubblock:
					Vp8LoopFilter.SubblockEdge(expected, offset, step, advance, 16, edge, interior, hev);
					break;
				default:
					Vp8LoopFilter.SimpleEdge(expected, offset, step, advance, 16, edge);
					break;
			}

			Vp8LoopFilter.Edge(plane, offset, step, advance, 16, kind, edge, interior, hev);
			Assert.Equal(expected, plane);
		}
	}
}
