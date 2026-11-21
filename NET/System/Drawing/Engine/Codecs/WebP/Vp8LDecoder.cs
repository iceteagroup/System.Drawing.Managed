// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>
/// Decodes the WebP lossless bit stream (VP8L, RFC 9649 section 3) into ARGB pixels (0xAARRGGBB).
/// </summary>
/// <remarks>
/// Supports every transform (predictor, colour, subtract-green, colour indexing with pixel bundling), the colour cache,
/// meta prefix codes (entropy image) and LZ77 backward references with the 120 short distance codes. Every size read
/// from the stream is validated before anything is allocated; a malformed stream throws
/// <see cref="InvalidDataException"/>.
/// </remarks>
internal sealed class Vp8LDecoder
{
	/// <summary>The signature byte that starts a VP8L chunk.</summary>
	public const byte Signature = 0x2F;

	/// <summary>The largest width or height of a lossless image (14 bits).</summary>
	public const int MaxDimension = 1 << 14;

	private const int PredictorTransform = 0;
	private const int ColorTransform = 1;
	private const int SubtractGreenTransform = 2;
	private const int ColorIndexingTransform = 3;
	private const int NumLengthCodes = 24;
	private const int NumDistanceCodes = 40;
	private const int CodeLengthCodes = 19;

	private static readonly byte[] CodeLengthCodeOrder = { 17, 18, 0, 1, 2, 3, 4, 5, 16, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 };

	/// <summary>Distance codes 1-120 as (dx, dy): the pixel dx columns to the left and dy rows above (RFC 9649 section 3.6.2.2.1).</summary>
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

	private readonly Vp8LBitReader reader;
	private readonly Vp8LPrefixCodes codes;
	private readonly Vp8LPrefixCodes lengthCodes = new(1 << 10);
	private readonly List<Transform> transforms = new();
	private int transformMask;

	private Vp8LDecoder(byte[] data, int offset, int length, long maxTableEntries)
	{
		this.reader = new Vp8LBitReader(data, offset, length);
		this.codes = new Vp8LPrefixCodes(maxTableEntries);
	}

	/// <summary>Reads the VP8L header (signature, dimensions, alpha hint, version).</summary>
	/// <param name="data">The VP8L chunk payload.</param>
	/// <param name="width">Receives the width.</param>
	/// <param name="height">Receives the height.</param>
	/// <param name="alphaIsUsed">Receives the alpha_is_used hint.</param>
	public static void ReadHeader(ReadOnlySpan<byte> data, out int width, out int height, out bool alphaIsUsed)
	{
		if (data.Length < 5 || data[0] != Signature)
		{
			throw new InvalidDataException("The lossless bit stream has no VP8L signature.");
		}

		uint bits = (uint)(data[1] | (data[2] << 8) | (data[3] << 16) | (data[4] << 24));
		width = (int)(bits & 0x3FFF) + 1;
		height = (int)((bits >> 14) & 0x3FFF) + 1;
		alphaIsUsed = ((bits >> 28) & 1) != 0;
		if ((bits >> 29) != 0)
		{
			throw new InvalidDataException("The lossless bit stream has an unknown version.");
		}
	}

	/// <summary>Decodes a VP8L chunk payload (header included).</summary>
	/// <param name="data">The bytes.</param>
	/// <param name="offset">The offset of the payload.</param>
	/// <param name="length">The payload length.</param>
	/// <param name="limits">The limits.</param>
	/// <param name="width">Receives the width.</param>
	/// <param name="height">Receives the height.</param>
	/// <returns>The pixels, row by row, as 0xAARRGGBB.</returns>
	public static uint[] Decode(byte[] data, int offset, int length, CodecLimits limits, out int width, out int height)
	{
		ReadHeader(data.AsSpan(offset, length), out width, out height, out _);
		Common.CodecGuard.CheckDimensions(width, height, limits);
		var decoder = new Vp8LDecoder(data, offset + 5, length - 5, MaxTableEntries(length));
		return decoder.DecodeImageStream(width, height);
	}

	/// <summary>Decodes a headerless image stream of known size (the ALPH chunk with compression 1).</summary>
	/// <param name="data">The bytes.</param>
	/// <param name="offset">The offset of the stream.</param>
	/// <param name="length">The stream length.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns>The pixels, row by row, as 0xAARRGGBB.</returns>
	public static uint[] DecodeStream(byte[] data, int offset, int length, int width, int height)
	{
		var decoder = new Vp8LDecoder(data, offset, length, MaxTableEntries(length));
		return decoder.DecodeImageStream(width, height);
	}

	/// <summary>The prefix tables may use at most 16 MiB or 64 entries per input byte, whichever is larger.</summary>
	private static long MaxTableEntries(int length) => Math.Max(4L << 20, (long)length * 64);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int DivRoundUp(int value, int bits) => (value + (1 << bits) - 1) >> bits;

	/// <summary>Adds two ARGB pixels channel by channel modulo 256.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal static uint AddPixels(uint a, uint b) =>
		(((a & 0xFF00FF00u) + (b & 0xFF00FF00u)) & 0xFF00FF00u) | (((a & 0x00FF00FFu) + (b & 0x00FF00FFu)) & 0x00FF00FFu);

	/// <summary>Averages two ARGB pixels channel by channel, rounding down (Average2 of RFC 9649 section 3.5.1).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal static uint Average2(uint a, uint b) => (((a ^ b) & 0xFEFEFEFEu) >> 1) + (a & b);

	/// <summary>The Select predictor of RFC 9649 section 3.5.1: L or T, whichever is closer to L + T - TL.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal static uint Select(uint l, uint t, uint tl)
	{
		int pa = Math.Abs((int)(t >> 24) - (int)(tl >> 24)) + Math.Abs((int)((t >> 16) & 0xFF) - (int)((tl >> 16) & 0xFF))
			+ Math.Abs((int)((t >> 8) & 0xFF) - (int)((tl >> 8) & 0xFF)) + Math.Abs((int)(t & 0xFF) - (int)(tl & 0xFF));
		int pb = Math.Abs((int)(l >> 24) - (int)(tl >> 24)) + Math.Abs((int)((l >> 16) & 0xFF) - (int)((tl >> 16) & 0xFF))
			+ Math.Abs((int)((l >> 8) & 0xFF) - (int)((tl >> 8) & 0xFF)) + Math.Abs((int)(l & 0xFF) - (int)(tl & 0xFF));

		// |p - L| = |T - TL| per channel and |p - T| = |L - TL|: L is chosen when it is strictly closer.
		return pa < pb ? l : t;
	}

	/// <summary>Clamp(a + b - c) per channel.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal static uint ClampAddSubtractFull(uint a, uint b, uint c)
	{
		uint r = 0;
		for (int shift = 0; shift < 32; shift += 8)
		{
			int v = (int)((a >> shift) & 0xFF) + (int)((b >> shift) & 0xFF) - (int)((c >> shift) & 0xFF);
			r |= (uint)MathCompat.Clamp(v, 0, 255) << shift;
		}

		return r;
	}

	/// <summary>Clamp(a + (a - b) / 2) per channel.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal static uint ClampAddSubtractHalf(uint a, uint b)
	{
		uint r = 0;
		for (int shift = 0; shift < 32; shift += 8)
		{
			int va = (int)((a >> shift) & 0xFF);
			int v = va + ((va - (int)((b >> shift) & 0xFF)) / 2);
			r |= (uint)MathCompat.Clamp(v, 0, 255) << shift;
		}

		return r;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int ColorTransformDelta(sbyte t, sbyte c) => (t * c) >> 5;

	private uint[] DecodeImageStream(int width, int height)
	{
		int xsize = width;
		while (this.reader.ReadBits(1) != 0)
		{
			int type = (int)this.reader.ReadBits(2);
			if ((this.transformMask & (1 << type)) != 0)
			{
				throw new InvalidDataException("A lossless transform is used twice.");
			}

			this.transformMask |= 1 << type;
			var transform = new Transform { Type = type, Width = xsize, Height = height };
			switch (type)
			{
				case PredictorTransform:
				case ColorTransform:
					transform.Bits = (int)this.reader.ReadBits(3) + 2;
					transform.Data = this.DecodeEntropyCodedImage(DivRoundUp(xsize, transform.Bits), DivRoundUp(height, transform.Bits), false);
					break;
				case ColorIndexingTransform:
					int colors = (int)this.reader.ReadBits(8) + 1;
					transform.Bits = colors > 16 ? 0 : colors > 4 ? 1 : colors > 2 ? 2 : 3;
					uint[] table = this.DecodeEntropyCodedImage(colors, 1, false);
					uint[] palette = new uint[256];
					uint previous = 0;
					for (int i = 0; i < colors; i++)
					{
						previous = AddPixels(previous, table[i]);
						palette[i] = previous;
					}

					transform.Data = palette;
					xsize = DivRoundUp(xsize, transform.Bits);
					break;
			}

			this.transforms.Add(transform);
		}

		uint[] pixels = this.DecodeEntropyCodedImage(xsize, height, true);
		for (int i = this.transforms.Count - 1; i >= 0; i--)
		{
			Transform t = this.transforms[i];
			switch (t.Type)
			{
				case PredictorTransform:
					InversePredictor(t, pixels);
					break;
				case ColorTransform:
					InverseColorTransform(t, pixels);
					break;
				case SubtractGreenTransform:
					AddGreen(pixels.AsSpan(0, t.Width * t.Height));
					break;
				case ColorIndexingTransform:
					pixels = InverseColorIndexing(t, pixels);
					break;
			}
		}

		return pixels;
	}

	private uint[] DecodeEntropyCodedImage(int xsize, int ysize, bool isMain)
	{
		int cacheBits = 0;
		if (this.reader.ReadBits(1) != 0)
		{
			cacheBits = (int)this.reader.ReadBits(4);
			if (cacheBits < 1 || cacheBits > 11)
			{
				throw new InvalidDataException("The colour cache size is invalid.");
			}
		}

		int prefixBits = 0;
		uint[]? entropyImage = null;
		int groupCount = 1;
		int[]? groupMap = null;
		if (isMain && this.reader.ReadBits(1) != 0)
		{
			prefixBits = (int)this.reader.ReadBits(3) + 2;
			entropyImage = this.DecodeEntropyCodedImage(DivRoundUp(xsize, prefixBits), DivRoundUp(ysize, prefixBits), false);
			int max = 0;
			for (int i = 0; i < entropyImage.Length; i++)
			{
				int meta = (int)((entropyImage[i] >> 8) & 0xFFFF);
				entropyImage[i] = (uint)meta;
				max = Math.Max(max, meta);
			}

			groupCount = max + 1;

			// Only groups that are referenced get tables; the others are parsed and dropped. Referenced groups are
			// renumbered densely so the tables never exceed the entropy image size.
			groupMap = new int[groupCount];
			groupMap.AsSpan().Fill(-1);
			int dense = 0;
			for (int i = 0; i < entropyImage.Length; i++)
			{
				int meta = (int)entropyImage[i];
				if (groupMap[meta] < 0)
				{
					groupMap[meta] = dense++;
				}

				entropyImage[i] = (uint)groupMap[meta];
			}
		}

		int cacheSize = cacheBits > 0 ? 1 << cacheBits : 0;
		int greenAlphabet = 256 + NumLengthCodes + cacheSize;
		int usedGroups = groupMap == null ? 1 : CountUsed(groupMap);
		int[] groups = new int[usedGroups * 5];
		byte[] lengths = new byte[greenAlphabet];
		for (int g = 0; g < groupCount; g++)
		{
			int target = groupMap == null ? g : groupMap[g];
			for (int k = 0; k < 5; k++)
			{
				int alphabet = k == 0 ? greenAlphabet : k == 4 ? NumDistanceCodes : 256;
				this.ReadCodeLengths(lengths.AsSpan(0, alphabet));
				if (target >= 0)
				{
					groups[(target * 5) + k] = this.codes.Add(lengths.AsSpan(0, alphabet));
				}
				else
				{
					// Validate without keeping the table.
					ValidateLengths(lengths.AsSpan(0, alphabet));
				}
			}
		}

		long total = (long)xsize * ysize;
		uint[] pixels = new uint[total];
		this.DecodePixels(pixels, xsize, ysize, groups, entropyImage, prefixBits, cacheBits);
		return pixels;
	}

	private static int CountUsed(int[] map)
	{
		int n = 0;
		foreach (int m in map)
		{
			if (m >= 0)
			{
				n++;
			}
		}

		return n;
	}

	private static void ValidateLengths(ReadOnlySpan<byte> lengths)
	{
		int symbols = 0;
		long kraft = 0;
		foreach (byte length in lengths)
		{
			if (length != 0)
			{
				symbols++;
				kraft += 1L << (Vp8LPrefixCodes.MaxCodeLength - length);
			}
		}

		if (symbols == 0 || (symbols > 1 && kraft != 1L << Vp8LPrefixCodes.MaxCodeLength))
		{
			throw new InvalidDataException("A prefix code is invalid.");
		}
	}

	private void ReadCodeLengths(Span<byte> lengths)
	{
		lengths.Clear();
		if (this.reader.ReadBits(1) != 0)
		{
			// Simple code length code: one or two symbols of length 1.
			int count = (int)this.reader.ReadBits(1) + 1;
			int first = (int)this.reader.ReadBits(this.reader.ReadBits(1) == 0 ? 1 : 8);
			if (first >= lengths.Length)
			{
				throw new InvalidDataException("A prefix code symbol is out of range.");
			}

			lengths[first] = 1;
			if (count == 2)
			{
				int second = (int)this.reader.ReadBits(8);
				if (second >= lengths.Length)
				{
					throw new InvalidDataException("A prefix code symbol is out of range.");
				}

				lengths[second] = 1;
			}

			return;
		}

		Span<byte> codeLengthLengths = stackalloc byte[CodeLengthCodes];
		int numCodes = (int)this.reader.ReadBits(4) + 4;
		for (int i = 0; i < numCodes; i++)
		{
			codeLengthLengths[CodeLengthCodeOrder[i]] = (byte)this.reader.ReadBits(3);
		}

		int maxSymbol = lengths.Length;
		if (this.reader.ReadBits(1) != 0)
		{
			int lengthBits = 2 + (2 * (int)this.reader.ReadBits(3));
			maxSymbol = 2 + (int)this.reader.ReadBits(lengthBits);
			if (maxSymbol > lengths.Length)
			{
				throw new InvalidDataException("A prefix code has too many symbols.");
			}
		}

		Vp8LPrefixCodes lengthCodes = this.lengthCodes;
		lengthCodes.Reset();
		int handle = lengthCodes.Add(codeLengthLengths);
		int symbol = 0;
		int previous = 8;
		while (symbol < lengths.Length && maxSymbol-- > 0)
		{
			int code = lengthCodes.Read(this.reader, handle);
			if (code < 16)
			{
				lengths[symbol++] = (byte)code;
				if (code != 0)
				{
					previous = code;
				}

				continue;
			}

			int repeat;
			byte value = 0;
			if (code == 16)
			{
				repeat = 3 + (int)this.reader.ReadBits(2);
				value = (byte)previous;
			}
			else if (code == 17)
			{
				repeat = 3 + (int)this.reader.ReadBits(3);
			}
			else
			{
				repeat = 11 + (int)this.reader.ReadBits(7);
			}

			if (symbol + repeat > lengths.Length)
			{
				throw new InvalidDataException("A prefix code length run is out of range.");
			}

			lengths.Slice(symbol, repeat).Fill(value);
			symbol += repeat;
		}
	}

	private void DecodePixels(uint[] pixels, int xsize, int ysize, int[] groups, uint[]? entropyImage, int prefixBits, int cacheBits)
	{
		int[] table = this.codes.Entries;
		this.reader.Save(out ulong buf, out int count, out int pos);
		byte[] data = this.reader.Data;
		int end = this.reader.End;
		int total = pixels.Length;
		int prefixMask = entropyImage == null ? -1 : (1 << prefixBits) - 1;
		int prefixWidth = entropyImage == null ? 0 : DivRoundUp(xsize, prefixBits);
		uint[]? cache = cacheBits > 0 ? new uint[1 << cacheBits] : null;
		int cacheShift = 32 - cacheBits;
		int cached = 0;
		int pos2 = 0;
		int x = 0;
		int y = 0;
		int green = groups[0];
		int red = groups[1];
		int blue = groups[2];
		int alpha = groups[3];
		int distance = groups[4];
		bool reselect = false;
		while (pos2 < total)
		{
			if (entropyImage != null && ((x & prefixMask) == 0 || reselect))
			{
				int g = (int)entropyImage[((y >> prefixBits) * prefixWidth) + (x >> prefixBits)] * 5;
				green = groups[g];
				red = groups[g + 1];
				blue = groups[g + 2];
				alpha = groups[g + 3];
				distance = groups[g + 4];
				reselect = false;
			}

			if (count < 32)
			{
				Vp8LBitReader.Refill(ref buf, ref count, ref pos, data, end);
			}

			int symbol = Vp8LPrefixCodes.ReadSymbol(table, green, ref buf, ref count);
			if (symbol < 256)
			{
				uint r = (uint)Vp8LPrefixCodes.ReadSymbol(table, red, ref buf, ref count);
				if (count < 32)
				{
					Vp8LBitReader.Refill(ref buf, ref count, ref pos, data, end);
				}

				uint b = (uint)Vp8LPrefixCodes.ReadSymbol(table, blue, ref buf, ref count);
				uint a = (uint)Vp8LPrefixCodes.ReadSymbol(table, alpha, ref buf, ref count);
				pixels[pos2++] = (a << 24) | (r << 16) | ((uint)symbol << 8) | b;
				if (++x == xsize)
				{
					x = 0;
					y++;
				}
			}
			else if (symbol < 256 + NumLengthCodes)
			{
				this.reader.Restore(buf, count, pos);
				int length = this.ReadPrefixValue(symbol - 256);
				this.reader.Save(out buf, out count, out pos);
				if (count < 32)
				{
					Vp8LBitReader.Refill(ref buf, ref count, ref pos, data, end);
				}

				int distanceSymbol = Vp8LPrefixCodes.ReadSymbol(table, distance, ref buf, ref count);
				this.reader.Restore(buf, count, pos);
				int distanceCode = this.ReadPrefixValue(distanceSymbol);
				this.reader.Save(out buf, out count, out pos);
				int dist;
				if (distanceCode > 120)
				{
					dist = distanceCode - 120;
				}
				else
				{
					int i = (distanceCode - 1) * 2;
					dist = DistanceMap[i] + (DistanceMap[i + 1] * xsize);
					if (dist < 1)
					{
						dist = 1;
					}
				}

				if (dist > pos2 || length > total - pos2)
				{
					throw new InvalidDataException("A backward reference is out of range.");
				}

				if (dist >= length)
				{
					Array.Copy(pixels, pos2 - dist, pixels, pos2, length);
				}
				else
				{
					for (int i = 0; i < length; i++)
					{
						pixels[pos2 + i] = pixels[pos2 + i - dist];
					}
				}

				pos2 += length;
				x += length;
				while (x >= xsize)
				{
					x -= xsize;
					y++;
				}

				reselect = true;
			}
			else
			{
				int index = symbol - 256 - NumLengthCodes;
				if (cache == null || index >= cache.Length)
				{
					throw new InvalidDataException("A colour cache index is out of range.");
				}

				for (; cached < pos2; cached++)
				{
					uint c = pixels[cached];
					cache[(c * 0x1E35A7BDu) >> cacheShift] = c;
				}

				pixels[pos2++] = cache[index];
				if (++x == xsize)
				{
					x = 0;
					y++;
				}
			}
		}

		this.reader.Restore(buf, count, pos);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private int ReadPrefixValue(int prefix)
	{
		if (prefix < 4)
		{
			return prefix + 1;
		}

		int extraBits = (prefix - 2) >> 1;
		int offset = (2 + (prefix & 1)) << extraBits;
		return offset + (int)this.reader.ReadBits(extraBits) + 1;
	}

	private static void AddGreen(Span<uint> pixels)
	{
		for (int i = 0; i < pixels.Length; i++)
		{
			uint p = pixels[i];
			uint g = (p >> 8) & 0xFF;
			pixels[i] = (p & 0xFF00FF00u) | (((p & 0x00FF00FFu) + ((g << 16) | g)) & 0x00FF00FFu);
		}
	}

	private static void InverseColorTransform(Transform t, uint[] pixels)
	{
		int width = t.Width;
		int blocksPerRow = DivRoundUp(width, t.Bits);
		for (int y = 0; y < t.Height; y++)
		{
			int row = y * width;
			int blockRow = (y >> t.Bits) * blocksPerRow;
			for (int x = 0; x < width; x++)
			{
				uint element = t.Data![blockRow + (x >> t.Bits)];
				sbyte greenToRed = (sbyte)(element & 0xFF);
				sbyte greenToBlue = (sbyte)((element >> 8) & 0xFF);
				sbyte redToBlue = (sbyte)((element >> 16) & 0xFF);
				uint p = pixels[row + x];
				sbyte green = (sbyte)(p >> 8);
				int r = (int)((p >> 16) & 0xFF) + ColorTransformDelta(greenToRed, green);
				int b = (int)(p & 0xFF) + ColorTransformDelta(greenToBlue, green);
				b += ColorTransformDelta(redToBlue, (sbyte)r);
				pixels[row + x] = (p & 0xFF00FF00u) | ((uint)(r & 0xFF) << 16) | (uint)(b & 0xFF);
			}
		}
	}

	private static uint[] InverseColorIndexing(Transform t, uint[] pixels)
	{
		uint[] palette = t.Data!;
		int width = t.Width;
		int height = t.Height;
		if (t.Bits == 0)
		{
			for (int i = 0; i < pixels.Length; i++)
			{
				pixels[i] = palette[(pixels[i] >> 8) & 0xFF];
			}

			return pixels;
		}

		int packedWidth = DivRoundUp(width, t.Bits);
		int bitsPerPixel = 8 >> t.Bits;
		int perByteMask = (1 << t.Bits) - 1;
		uint valueMask = (1u << bitsPerPixel) - 1;
		uint[] output = new uint[(long)width * height];
		for (int y = 0; y < height; y++)
		{
			int source = y * packedWidth;
			int destination = y * width;
			for (int x = 0; x < width; x++)
			{
				uint packed = (pixels[source + (x >> t.Bits)] >> 8) & 0xFF;
				uint index = (packed >> ((x & perByteMask) * bitsPerPixel)) & valueMask;
				output[destination + x] = palette[index];
			}
		}

		return output;
	}

	private static void InversePredictor(Transform t, uint[] pixels)
	{
		int width = t.Width;
		int height = t.Height;
		uint[] modes = t.Data!;
		int blocksPerRow = DivRoundUp(width, t.Bits);
		int blockSize = 1 << t.Bits;

		// Top row: first pixel predicted by opaque black, the rest by L.
		pixels[0] = AddPixels(pixels[0], 0xFF000000u);
		for (int x = 1; x < width; x++)
		{
			pixels[x] = AddPixels(pixels[x], pixels[x - 1]);
		}

		for (int y = 1; y < height; y++)
		{
			int row = y * width;

			// Left column: predicted by T.
			pixels[row] = AddPixels(pixels[row], pixels[row - width]);
			int modeRow = (y >> t.Bits) * blocksPerRow;
			for (int bx = 0; bx < blocksPerRow; bx++)
			{
				int start = Math.Max(bx * blockSize, 1);
				int end = Math.Min((bx + 1) * blockSize, width);
				int mode = (int)((modes[modeRow + bx] >> 8) & 0xF);
				PredictRun(pixels, row, start, end, width, mode);
			}
		}
	}

	private static void PredictRun(uint[] p, int row, int start, int end, int width, int mode)
	{
		int up = row - width;

		// The top-right pixel of the last column is the first pixel of the current row (linear addressing).
		switch (mode)
		{
			case 1:
				for (int x = start; x < end; x++)
				{
					p[row + x] = AddPixels(p[row + x], p[row + x - 1]);
				}

				break;
			case 2:
				for (int x = start; x < end; x++)
				{
					p[row + x] = AddPixels(p[row + x], p[up + x]);
				}

				break;
			case 3:
				for (int x = start; x < end; x++)
				{
					p[row + x] = AddPixels(p[row + x], p[up + x + 1]);
				}

				break;
			case 4:
				for (int x = start; x < end; x++)
				{
					p[row + x] = AddPixels(p[row + x], p[up + x - 1]);
				}

				break;
			case 5:
				for (int x = start; x < end; x++)
				{
					p[row + x] = AddPixels(p[row + x], Average2(Average2(p[row + x - 1], p[up + x + 1]), p[up + x]));
				}

				break;
			case 6:
				for (int x = start; x < end; x++)
				{
					p[row + x] = AddPixels(p[row + x], Average2(p[row + x - 1], p[up + x - 1]));
				}

				break;
			case 7:
				for (int x = start; x < end; x++)
				{
					p[row + x] = AddPixels(p[row + x], Average2(p[row + x - 1], p[up + x]));
				}

				break;
			case 8:
				for (int x = start; x < end; x++)
				{
					p[row + x] = AddPixels(p[row + x], Average2(p[up + x - 1], p[up + x]));
				}

				break;
			case 9:
				for (int x = start; x < end; x++)
				{
					p[row + x] = AddPixels(p[row + x], Average2(p[up + x], p[up + x + 1]));
				}

				break;
			case 10:
				for (int x = start; x < end; x++)
				{
					p[row + x] = AddPixels(p[row + x], Average2(Average2(p[row + x - 1], p[up + x - 1]), Average2(p[up + x], p[up + x + 1])));
				}

				break;
			case 11:
				for (int x = start; x < end; x++)
				{
					p[row + x] = AddPixels(p[row + x], Select(p[row + x - 1], p[up + x], p[up + x - 1]));
				}

				break;
			case 12:
				for (int x = start; x < end; x++)
				{
					p[row + x] = AddPixels(p[row + x], ClampAddSubtractFull(p[row + x - 1], p[up + x], p[up + x - 1]));
				}

				break;
			case 13:
				for (int x = start; x < end; x++)
				{
					p[row + x] = AddPixels(p[row + x], ClampAddSubtractHalf(Average2(p[row + x - 1], p[up + x]), p[up + x - 1]));
				}

				break;
			default:
				// Mode 0 (and the undefined modes 14 and 15): opaque black.
				// GDI+ parity: unverified (WebP is not a GDI+ format; modes 14-15 are not defined by RFC 9649).
				for (int x = start; x < end; x++)
				{
					p[row + x] = AddPixels(p[row + x], 0xFF000000u);
				}

				break;
		}
	}

	/// <summary>One transform read from the stream and the size of the image it applies to.</summary>
	private sealed class Transform
	{
		public int Type { get; init; }

		public int Width { get; init; }

		public int Height { get; init; }

		public int Bits { get; set; }

		public uint[]? Data { get; set; }
	}
}
