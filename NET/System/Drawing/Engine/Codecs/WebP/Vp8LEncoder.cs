// Copyright (c) Ice Tea Group LLC.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>
/// Encodes ARGB pixels as a WebP lossless (VP8L) bit stream (RFC 9649 section 3).
/// </summary>
/// <remarks>
/// Images with at most 256 colours use the colour indexing transform (with pixel bundling for 16 colours or fewer);
/// other images use subtract-green and the predictor transform (per-block mode chosen by the smallest sum of absolute
/// residuals). The pixels are then coded with LZ77 (hash chains plus the left and above neighbours as candidates,
/// distances mapped to the short neighbourhood codes when possible) and a colour cache whose size is chosen by
/// estimated entropy, with one prefix code group for the whole image.
/// </remarks>
internal static class Vp8LEncoder
{
	private const int NumLengthCodes = 24;
	private const int NumDistanceCodes = 40;
	private const int MaxLength = 4096;
	private const int MaxDistance = (1 << 20) - 120;

	/// <summary>Distance codes 1-120 as (dx, dy) pairs, as in the decoder.</summary>
	private static readonly sbyte[] DistanceMap =
	{
		0, 1, 1, 0, 1, 1, -1, 1, 0, 2, 2, 0, 1, 2, -1, 2, 2, 1, -2, 1, 2, 2, -2, 2, 0, 3, 3, 0, 1, 3, -1, 3, 3, 1, -3, 1,
		2, 3, -2, 3, 3, 2, -3, 2, 0, 4, 4, 0, 1, 4, -1, 4, 4, 1, -4, 1, 3, 3, -3, 3, 2, 4, -2, 4, 4, 2, -4, 2, 0, 5,
		3, 4, -3, 4, 4, 3, -4, 3, 5, 0, 1, 5, -1, 5, 5, 1, -5, 1, 2, 5, -2, 5, 5, 2, -5, 2, 4, 4, -4, 4, 3, 5, -3, 5,
		5, 3, -5, 3, 0, 6, 6, 0, 1, 6, -1, 6, 6, 1, -6, 1, 2, 6, -2, 6, 6, 2, -6, 2, 4, 5, -4, 5, 5, 4, -5, 4, 3, 6,
		-3, 6, 6, 3, -6, 3, 0, 7, 7, 0, 1, 7, -1, 7, 5, 5, -5, 5, 7, 1, -7, 1, 4, 6, -4, 6, 6, 4, -6, 4, 2, 7, -2, 7,
		7, 2, -7, 2, 3, 7, -3, 7, 7, 3, -7, 3, 5, 6, -5, 6, 6, 5, -6, 5, 8, 0, 4, 7, -4, 7, 7, 4, -7, 4, 8, 1, 8, 2,
		6, 6, -6, 6, 8, 3, 5, 7, -5, 7, 7, 5, -7, 5, 8, 4, 6, 7, -6, 7, 7, 6, -7, 6, 8, 5, 7, 7, -7, 7, 8, 6, 8, 7,
	};

	/// <summary>Distance code (1-120) by (dy * 17) + (dx + 8), or 0.</summary>
	private static readonly byte[] NeighborhoodCode = BuildNeighborhoodCodes();

	/// <summary>The cost of a residual byte: its distance from 0 modulo 256.</summary>
	private static readonly byte[] ByteCost = Enumerable.Range(0, 256).Select(c => (byte)(c < 128 ? c : 256 - c)).ToArray();

	/// <summary>Encodes pixels as a VP8L bit stream.</summary>
	/// <param name="argb">The pixels (0xAARRGGBB), row by row.</param>
	/// <param name="width">The width (1-16384).</param>
	/// <param name="height">The height (1-16384).</param>
	/// <param name="effort">The effort, 0 (fastest) to 9 (smallest).</param>
	/// <param name="withHeader">Whether to write the VP8L header (signature, size, alpha hint, version); the ALPH chunk omits it.</param>
	/// <returns>The bit stream.</returns>
	public static byte[] Encode(ReadOnlySpan<uint> argb, int width, int height, int effort, bool withHeader)
	{
		if (width < 1 || height < 1 || width > Vp8LDecoder.MaxDimension || height > Vp8LDecoder.MaxDimension)
		{
			throw new ArgumentOutOfRangeException(nameof(width), "WebP lossless images are limited to 16384 × 16384 pixels.");
		}

		int count = width * height;
		uint[] pixels = argb.Slice(0, count).ToArray();
		var writer = new Vp8LBitWriter(Math.Max(1024, count / 2));
		if (withHeader)
		{
			bool alphaUsed = false;
			foreach (uint p in pixels)
			{
				if (p < 0xFF000000u)
				{
					alphaUsed = true;
					break;
				}
			}

			writer.WriteBits(Vp8LDecoder.Signature, 8);
			writer.WriteBits((uint)(width - 1), 14);
			writer.WriteBits((uint)(height - 1), 14);
			writer.WriteBits(alphaUsed ? 1u : 0u, 1);
			writer.WriteBits(0, 3);
		}

		int xsize = width;
		uint[]? palette = TryGetPalette(pixels);
		if (palette != null)
		{
			Array.Sort(palette);
			writer.WriteBits(1, 1);
			writer.WriteBits(3, 2);
			writer.WriteBits((uint)(palette.Length - 1), 8);
			uint[] deltas = new uint[palette.Length];
			uint previous = 0;
			for (int i = 0; i < palette.Length; i++)
			{
				deltas[i] = SubPixels(palette[i], previous);
				previous = palette[i];
			}

			EncodeImage(writer, deltas, palette.Length, 1, false, effort);
			pixels = PackIndices(pixels, width, height, palette, out xsize);
		}
		else
		{
			// Subtract green, then the predictor transform on the result.
			writer.WriteBits(1, 1);
			writer.WriteBits(2, 2);
			SubtractGreen(pixels);
			int sizeBits = effort <= 2 ? 5 : 4;
			writer.WriteBits(1, 1);
			writer.WriteBits(0, 2);
			writer.WriteBits((uint)(sizeBits - 2), 3);
			uint[] modes = ChoosePredictors(pixels, width, height, sizeBits, effort);
			EncodeImage(writer, modes, DivRoundUp(width, sizeBits), DivRoundUp(height, sizeBits), false, effort);
			pixels = ComputeResiduals(pixels, width, height, sizeBits, modes);
		}

		writer.WriteBits(0, 1); // no more transforms
		EncodeImage(writer, pixels, xsize, height, true, effort);
		return writer.ToArray();
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static uint SubPixels(uint a, uint b) =>
		(((a | 0x00FF00FFu) - (b & 0xFF00FF00u)) & 0xFF00FF00u) | (((a | 0xFF00FF00u) - (b & 0x00FF00FFu)) & 0x00FF00FFu);

	private static int DivRoundUp(int value, int bits) => (value + (1 << bits) - 1) >> bits;

	private static byte[] BuildNeighborhoodCodes()
	{
		byte[] codes = new byte[8 * 17];
		for (int i = 0; i < 120; i++)
		{
			int dx = DistanceMap[2 * i];
			int dy = DistanceMap[(2 * i) + 1];
			codes[(dy * 17) + dx + 8] = (byte)(i + 1);
		}

		return codes;
	}

	private static uint[]? TryGetPalette(uint[] pixels)
	{
		// Open addressing set of at most 256 colours.
		uint[] keys = new uint[1024];
		bool[] used = new bool[1024];
		int colors = 0;
		uint last = ~pixels[0];
		foreach (uint p in pixels)
		{
			if (p == last)
			{
				continue;
			}

			last = p;
			int h = (int)((p * 0x9E3779B1u) >> 22);
			while (used[h] && keys[h] != p)
			{
				h = (h + 1) & 1023;
			}

			if (!used[h])
			{
				if (++colors > 256)
				{
					return null;
				}

				used[h] = true;
				keys[h] = p;
			}
		}

		uint[] palette = new uint[colors];
		int k = 0;
		for (int i = 0; i < 1024; i++)
		{
			if (used[i])
			{
				palette[k++] = keys[i];
			}
		}

		return palette;
	}

	private static uint[] PackIndices(uint[] pixels, int width, int height, uint[] palette, out int packedWidth)
	{
		int bits = palette.Length > 16 ? 0 : palette.Length > 4 ? 1 : palette.Length > 2 ? 2 : 3;
		packedWidth = DivRoundUp(width, bits);
		int bitsPerPixel = 8 >> bits;
		int mask = (1 << bits) - 1;
		uint[] packed = new uint[packedWidth * height];
		uint last = palette[0];
		int lastIndex = 0;
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				uint p = pixels[(y * width) + x];
				if (p != last)
				{
					last = p;
					lastIndex = Array.BinarySearch(palette, p);
				}

				packed[(y * packedWidth) + (x >> bits)] |= (uint)lastIndex << (8 + ((x & mask) * bitsPerPixel));
			}
		}

		for (int i = 0; i < packed.Length; i++)
		{
			packed[i] |= 0xFF000000u;
		}

		return packed;
	}

	private static void SubtractGreen(uint[] pixels)
	{
		for (int i = 0; i < pixels.Length; i++)
		{
			uint p = pixels[i];
			uint g = (p >> 8) & 0xFF;
			pixels[i] = (p & 0xFF00FF00u) | (((p | 0xFF00FF00u) - ((g << 16) | g)) & 0x00FF00FFu);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static uint Predict(int mode, uint l, uint t, uint tl, uint tr) => mode switch
	{
		1 => l,
		2 => t,
		3 => tr,
		4 => tl,
		5 => Vp8LDecoder.Average2(Vp8LDecoder.Average2(l, tr), t),
		6 => Vp8LDecoder.Average2(l, tl),
		7 => Vp8LDecoder.Average2(l, t),
		8 => Vp8LDecoder.Average2(tl, t),
		9 => Vp8LDecoder.Average2(t, tr),
		10 => Vp8LDecoder.Average2(Vp8LDecoder.Average2(l, tl), Vp8LDecoder.Average2(t, tr)),
		11 => Vp8LDecoder.Select(l, t, tl),
		12 => Vp8LDecoder.ClampAddSubtractFull(l, t, tl),
		13 => Vp8LDecoder.ClampAddSubtractHalf(Vp8LDecoder.Average2(l, t), tl),
		_ => 0xFF000000u,
	};

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int ResidualCost(uint residual)
	{
		byte[] t = ByteCost;
		return t[residual & 0xFF] + t[(residual >> 8) & 0xFF] + t[(residual >> 16) & 0xFF] + t[residual >> 24];
	}

	private static uint[] ChoosePredictors(uint[] pixels, int width, int height, int sizeBits, int effort)
	{
		int blocksWide = DivRoundUp(width, sizeBits);
		int blocksHigh = DivRoundUp(height, sizeBits);
		uint[] modes = new uint[blocksWide * blocksHigh];
		int[] candidates = effort >= 5
			? new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 }
			: effort >= 3 ? new[] { 1, 2, 7, 11, 12, 13 } : new[] { 11 };
		int rowStep = effort >= 5 ? 1 : effort >= 3 ? 4 : 2;
		int size = 1 << sizeBits;
		Span<long> costs = stackalloc long[14];
		for (int by = 0; by < blocksHigh; by++)
		{
			for (int bx = 0; bx < blocksWide; bx++)
			{
				int x0 = Math.Max(bx * size, 1);
				int x1 = Math.Min((bx + 1) * size, width);
				int y0 = Math.Max(by * size, 1);
				int y1 = Math.Min((by + 1) * size, height);
				int best = 11;
				if (candidates.Length > 1 && x0 < x1 && y0 < y1)
				{
					costs.Clear();
					for (int y = y0; y < y1; y += rowStep)
					{
						int row = y * width;
						for (int x = x0; x < x1; x++)
						{
							int i = row + x;
							uint l = pixels[i - 1];
							uint t = pixels[i - width];
							uint tl = pixels[i - width - 1];
							uint tr = pixels[i - width + 1];
							uint p = pixels[i];
							foreach (int m in candidates)
							{
								costs[m] += ResidualCost(SubPixels(p, Predict(m, l, t, tl, tr)));
							}
						}
					}

					long bestCost = long.MaxValue;
					foreach (int m in candidates)
					{
						if (costs[m] < bestCost)
						{
							bestCost = costs[m];
							best = m;
						}
					}
				}

				modes[(by * blocksWide) + bx] = 0xFF000000u | ((uint)best << 8);
			}
		}

		return modes;
	}

	private static uint[] ComputeResiduals(uint[] pixels, int width, int height, int sizeBits, uint[] modes)
	{
		uint[] residuals = new uint[pixels.Length];
		int blocksWide = DivRoundUp(width, sizeBits);
		residuals[0] = SubPixels(pixels[0], 0xFF000000u);
		for (int x = 1; x < width; x++)
		{
			residuals[x] = SubPixels(pixels[x], pixels[x - 1]);
		}

		for (int y = 1; y < height; y++)
		{
			int row = y * width;
			residuals[row] = SubPixels(pixels[row], pixels[row - width]);
			int modeRow = (y >> sizeBits) * blocksWide;
			for (int x = 1; x < width; x++)
			{
				int i = row + x;
				int mode = (int)((modes[modeRow + (x >> sizeBits)] >> 8) & 0xF);
				uint prediction = Predict(mode, pixels[i - 1], pixels[i - width], pixels[i - width - 1], pixels[i - width + 1]);
				residuals[i] = SubPixels(pixels[i], prediction);
			}
		}

		return residuals;
	}

	/// <summary>Encodes an entropy-coded image (color cache info, meta prefix bit for the main image, codes, data).</summary>
	private static void EncodeImage(Vp8LBitWriter writer, uint[] data, int xsize, int ysize, bool isMain, int effort)
	{
		int n = xsize * ysize;
		int[] lengths = new int[n];
		int[] distances = new int[n];
		int tokens = FindMatches(data, xsize, ysize, effort, lengths, distances);
		int cacheBits = isMain && effort > 0 ? ChooseCacheBits(data, lengths, tokens) : 0;
		if (cacheBits > 0)
		{
			writer.WriteBits(1, 1);
			writer.WriteBits((uint)cacheBits, 4);
		}
		else
		{
			writer.WriteBits(0, 1);
		}

		if (isMain)
		{
			writer.WriteBits(0, 1); // one prefix code group
		}

		int cacheSize = cacheBits > 0 ? 1 << cacheBits : 0;
		int greenAlphabet = 256 + NumLengthCodes + cacheSize;
		uint[] green = new uint[greenAlphabet];
		uint[] red = new uint[256];
		uint[] blue = new uint[256];
		uint[] alpha = new uint[256];
		uint[] dist = new uint[NumDistanceCodes];
		int[] codes = new int[tokens]; // per token: cache index + 1, or 0 for a literal/backref
		uint[] cache = new uint[Math.Max(cacheSize, 1)];
		int cacheShift = 32 - cacheBits;
		int pos = 0;
		for (int t = 0; t < tokens; t++)
		{
			int length = lengths[t];
			if (length == 0)
			{
				uint p = data[pos];
				if (cacheBits > 0)
				{
					int key = (int)((p * 0x1E35A7BDu) >> cacheShift);
					if (cache[key] == p)
					{
						codes[t] = key + 1;
						green[256 + NumLengthCodes + key]++;
						pos++;
						continue;
					}

					cache[key] = p;
				}

				green[(p >> 8) & 0xFF]++;
				red[(p >> 16) & 0xFF]++;
				blue[p & 0xFF]++;
				alpha[p >> 24]++;
				pos++;
			}
			else
			{
				green[256 + PrefixCode(length, out _, out _)]++;
				dist[PrefixCode(distances[t], out _, out _)]++;
				if (cacheBits > 0)
				{
					for (int i = 0; i < length; i++)
					{
						uint p = data[pos + i];
						cache[(p * 0x1E35A7BDu) >> cacheShift] = p;
					}
				}

				pos += length;
			}
		}

		// The cache lookup above already inserted literal pixels; cache hits do not change the cache.
		byte[] greenBits = new byte[greenAlphabet];
		ushort[] greenCodes = new ushort[greenAlphabet];
		byte[] redBits = new byte[256];
		ushort[] redCodes = new ushort[256];
		byte[] blueBits = new byte[256];
		ushort[] blueCodes = new ushort[256];
		byte[] alphaBits = new byte[256];
		ushort[] alphaCodes = new ushort[256];
		byte[] distBits = new byte[NumDistanceCodes];
		ushort[] distCodes = new ushort[NumDistanceCodes];
		Vp8LHuffmanEncoder.WriteCode(writer, green, greenBits, greenCodes);
		Vp8LHuffmanEncoder.WriteCode(writer, red, redBits, redCodes);
		Vp8LHuffmanEncoder.WriteCode(writer, blue, blueBits, blueCodes);
		Vp8LHuffmanEncoder.WriteCode(writer, alpha, alphaBits, alphaCodes);
		Vp8LHuffmanEncoder.WriteCode(writer, dist, distBits, distCodes);

		pos = 0;
		for (int t = 0; t < tokens; t++)
		{
			int length = lengths[t];
			if (length == 0)
			{
				if (codes[t] != 0)
				{
					int symbol = 256 + NumLengthCodes + codes[t] - 1;
					writer.WriteBits(greenCodes[symbol], greenBits[symbol]);
				}
				else
				{
					uint p = data[pos];
					uint g = (p >> 8) & 0xFF;
					uint r = (p >> 16) & 0xFF;
					uint b = p & 0xFF;
					uint a = p >> 24;
					writer.WriteBits(greenCodes[g], greenBits[g]);
					writer.WriteBits(redCodes[r], redBits[r]);
					writer.WriteBits(blueCodes[b], blueBits[b]);
					writer.WriteBits(alphaCodes[a], alphaBits[a]);
				}

				pos++;
			}
			else
			{
				int lengthCode = PrefixCode(length, out int lengthExtraBits, out int lengthExtra);
				writer.WriteBits(greenCodes[256 + lengthCode], greenBits[256 + lengthCode]);
				writer.WriteBits((uint)lengthExtra, lengthExtraBits);
				int distanceCode = PrefixCode(distances[t], out int distanceExtraBits, out int distanceExtra);
				writer.WriteBits(distCodes[distanceCode], distBits[distanceCode]);
				writer.WriteBits((uint)distanceExtra, distanceExtraBits);
				pos += length;
			}
		}
	}

	/// <summary>Maps a value (1-based) to its prefix code, extra bit count and extra bits (RFC 9649 section 3.6.2.2).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int PrefixCode(int value, out int extraBits, out int extra)
	{
		int v = value - 1;
		if (v < 4)
		{
			extraBits = 0;
			extra = 0;
			return v;
		}

		int highest = BitOperations.Log2((uint)v);
		int second = (v >> (highest - 1)) & 1;
		extraBits = highest - 1;
		extra = v & ((1 << extraBits) - 1);
		return (2 * highest) + second;
	}

	/// <summary>
	/// Parses the image into tokens: <paramref name="lengths"/>[t] is 0 for a literal pixel, else the length of a
	/// backward reference whose distance code (already mapped, 1-based) is in <paramref name="distances"/>[t].
	/// </summary>
	/// <returns>The number of tokens.</returns>
	private static int FindMatches(uint[] data, int xsize, int ysize, int effort, int[] lengths, int[] distances)
	{
		int n = data.Length;
		int maxChain = effort switch
		{
			0 => 0,
			<= 2 => 4,
			<= 4 => 4,
			<= 6 => 16,
			<= 8 => 32,
			_ => 64,
		};
		int hashBits = n < (1 << 12) ? 12 : n < (1 << 16) ? 16 : 18;
		int[] head = new int[1 << hashBits];
		head.AsSpan().Fill(-1);
		int[] previous = maxChain > 0 ? new int[n] : Array.Empty<int>();
		int shift = 32 - hashBits;
		int tokens = 0;
		int i = 0;
		ReadOnlySpan<uint> span = data;
		while (i < n)
		{
			int bestLength = 0;
			int bestDistance = 0;
			int maxLength = Math.Min(MaxLength, n - i);
			if (maxLength >= 2)
			{
				// Neighbour candidates first: the pixel to the left and the pixel above.
				if (i >= 1 && data[i] == data[i - 1])
				{
					int l = span.Slice(i, maxLength).CommonPrefixLength(span.Slice(i - 1, maxLength));
					if (l > bestLength)
					{
						bestLength = l;
						bestDistance = 1;
					}
				}

				if (i >= xsize && xsize > 1 && bestLength < maxLength && data[i] == data[i - xsize] && data[i + bestLength] == data[i - xsize + bestLength])
				{
					int l = span.Slice(i, maxLength).CommonPrefixLength(span.Slice(i - xsize, maxLength));
					if (l > bestLength)
					{
						bestLength = l;
						bestDistance = xsize;
					}
				}

				if (maxChain > 0 && bestLength < maxLength)
				{
					int h = Hash(data[i], data[i + 1], shift);
					int candidate = head[h];
					int chain = maxChain;
					while (candidate >= 0 && chain-- > 0)
					{
						int d = i - candidate;
						if (d > MaxDistance)
						{
							break;
						}

						if (data[candidate + bestLength] == data[i + bestLength] && data[candidate] == data[i] && data[candidate + 1] == data[i + 1])
						{
							int l = span.Slice(i, maxLength).CommonPrefixLength(span.Slice(candidate, maxLength));
							if (l > bestLength)
							{
								bestLength = l;
								bestDistance = d;
								if (l == maxLength)
								{
									break;
								}
							}
						}

						candidate = previous[candidate];
					}
				}
			}

			if (bestLength >= 2)
			{
				lengths[tokens] = bestLength;
				distances[tokens] = DistanceToCode(bestDistance, xsize);
				tokens++;
				if (maxChain > 0)
				{
					int end = Math.Min(i + bestLength, n - 1);
					for (int k = i; k < end; k++)
					{
						int h = Hash(data[k], data[k + 1], shift);
						previous[k] = head[h];
						head[h] = k;
					}
				}

				i += bestLength;
			}
			else
			{
				lengths[tokens] = 0;
				tokens++;
				if (maxChain > 0 && i + 1 < n)
				{
					int h = Hash(data[i], data[i + 1], shift);
					previous[i] = head[h];
					head[h] = i;
				}

				i++;
			}
		}

		return tokens;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int Hash(uint a, uint b, int shift) => (int)(((a * 0x9E3779B1u) ^ ((b * 0x85EBCA77u) + 0x165667B1u)) >> shift);

	/// <summary>Maps a pixel distance to a distance code: a neighbourhood code (1-120) when one matches, else distance + 120.</summary>
	private static int DistanceToCode(int distance, int xsize)
	{
		int dy = distance / xsize;
		int dx = distance - (dy * xsize);
		if (dy <= 7 && dx <= 8)
		{
			int code = NeighborhoodCode[(dy * 17) + dx + 8];
			if (code != 0)
			{
				return code;
			}
		}

		if (dy + 1 <= 7 && dx - xsize >= -8)
		{
			int code = NeighborhoodCode[((dy + 1) * 17) + dx - xsize + 8];
			if (code != 0)
			{
				return code;
			}
		}

		return distance + 120;
	}

	/// <summary>Chooses the colour cache size with the smallest estimated literal entropy.</summary>
	private static int ChooseCacheBits(uint[] data, int[] lengths, int tokens)
	{
		ReadOnlySpan<int> candidates = stackalloc int[] { 0, 4, 7, 10 };
		double bestBits = double.MaxValue;
		int best = 0;
		foreach (int bits in candidates)
		{
			int cacheSize = bits > 0 ? 1 << bits : 0;
			uint[] green = new uint[256 + cacheSize];
			uint[] red = new uint[256];
			uint[] blue = new uint[256];
			uint[] alpha = new uint[256];
			uint[] cache = new uint[Math.Max(cacheSize, 1)];
			int shift = 32 - bits;
			int pos = 0;
			for (int t = 0; t < tokens; t++)
			{
				int length = lengths[t];
				if (length == 0)
				{
					uint p = data[pos++];
					if (bits > 0)
					{
						int key = (int)((p * 0x1E35A7BDu) >> shift);
						if (cache[key] == p)
						{
							green[256 + key]++;
							continue;
						}

						cache[key] = p;
					}

					green[(p >> 8) & 0xFF]++;
					red[(p >> 16) & 0xFF]++;
					blue[p & 0xFF]++;
					alpha[p >> 24]++;
				}
				else
				{
					if (bits > 0)
					{
						for (int i = 0; i < length; i++)
						{
							uint p = data[pos + i];
							cache[(p * 0x1E35A7BDu) >> shift] = p;
						}
					}

					pos += length;
				}
			}

			double estimate = Entropy(green) + Entropy(red) + Entropy(blue) + Entropy(alpha) + (cacheSize * 2);
			if (estimate < bestBits)
			{
				bestBits = estimate;
				best = bits;
			}
		}

		return best;
	}

	private static double Entropy(uint[] histogram)
	{
		double total = 0;
		foreach (uint f in histogram)
		{
			total += f;
		}

		if (total == 0)
		{
			return 0;
		}

		double bits = 0;
		foreach (uint f in histogram)
		{
			if (f != 0)
			{
				bits += f * MathCompat.Log2(total / f);
			}
		}

		return bits;
	}
}
