// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Text;

namespace System.Drawing.Barcodes;

/// <summary>
/// Makes QR Codes (ISO/IEC 18004), model 2, versions 1 to 40.
/// </summary>
/// <remarks>
/// The data are divided into numeric, alphanumeric and byte segments with the fewest bits, by dynamic programming. Text
/// beyond ASCII is UTF-8, announced with an ECI (assignment 26), as the standard asks for.
/// </remarks>
internal static class QrEncoder
{
	/// <summary>The characters of the alphanumeric mode, in the order of their values (table 5).</summary>
	internal const string Alphanumeric = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";

	private const int Numeric = 0;
	private const int Letters = 1;
	private const int Bytes = 2;

	/// <summary>The bits of a character in each mode, in sixths: 10 for 3 digits, 11 for 2 letters, 8 for a byte.</summary>
	private static readonly int[] CharacterCost = { 20, 33, 48 };

	/// <summary>The bits of the character count: for each mode those of versions 1 to 9, 10 to 26 and 27 to 40 (table 3).</summary>
	internal static readonly int[][] CountBits = { new[] { 10, 12, 14 }, new[] { 9, 11, 13 }, new[] { 8, 16, 16 } };

	private static readonly int[] ModeIndicator = { 1, 2, 4 };

	/// <summary>The error correction codewords of a block (table 9), for each level those of versions 1 to 40.</summary>
	internal static readonly byte[][] BlockCorrection =
	{
		new byte[] { 7, 10, 15, 20, 26, 18, 20, 24, 30, 18, 20, 24, 26, 30, 22, 24, 28, 30, 28, 28, 28, 28, 30, 30, 26, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 },
		new byte[] { 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28 },
		new byte[] { 13, 22, 18, 26, 18, 24, 18, 22, 20, 24, 28, 26, 24, 20, 30, 24, 28, 28, 26, 30, 28, 30, 30, 30, 30, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 },
		new byte[] { 17, 28, 22, 16, 22, 28, 26, 26, 24, 28, 24, 28, 22, 24, 24, 30, 28, 28, 26, 28, 30, 24, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 },
	};

	/// <summary>The number of blocks (table 9), likewise.</summary>
	internal static readonly byte[][] BlockCount =
	{
		new byte[] { 1, 1, 1, 1, 1, 2, 2, 2, 2, 4, 4, 4, 4, 4, 6, 6, 6, 6, 7, 8, 8, 9, 9, 10, 12, 12, 12, 13, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 24, 25 },
		new byte[] { 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49 },
		new byte[] { 1, 1, 2, 2, 4, 4, 6, 6, 8, 8, 8, 10, 12, 16, 12, 17, 16, 18, 21, 20, 23, 23, 25, 27, 29, 34, 34, 35, 38, 40, 43, 45, 48, 51, 53, 56, 59, 62, 65, 68 },
		new byte[] { 1, 1, 2, 4, 4, 4, 5, 6, 8, 8, 11, 11, 16, 16, 18, 16, 19, 21, 25, 25, 25, 34, 30, 32, 35, 37, 40, 42, 45, 48, 51, 54, 57, 60, 63, 66, 70, 74, 77, 81 },
	};

	/// <summary>
	/// The second coordinate of the alignment patterns of versions 7 to 40 (annex E). The first is 6, the last 7 modules from
	/// the end, and those between are evenly spaced.
	/// </summary>
	private static readonly byte[] SecondAlignment =
	{
		22, 24, 26, 28, 30, 32, 34, 26, 26, 26, 30, 30, 30, 34, 28, 26, 30, 28, 32, 30, 34, 26, 30, 26, 30, 34, 30, 34, 30, 24, 28, 32, 26, 30,
	};

	/// <summary>The error correction of QR Codes.</summary>
	internal static readonly ReedSolomon Correction = new(0x11D, 0);

	/// <summary>Encodes data.</summary>
	/// <param name="data">The bytes; for GS1 data with <see cref="Gs1Data.Separator"/> for FNC1.</param>
	/// <param name="utf8">Whether the bytes are text in UTF-8 that needs an ECI.</param>
	/// <param name="gs1">Whether the data are GS1 element strings.</param>
	/// <param name="level">The least error correction.</param>
	/// <returns>The symbol.</returns>
	public static BarcodeSymbol Encode(byte[] data, bool utf8, bool gs1, BarcodeErrorCorrection level)
	{
		for (int group = 0; group < 3; group++)
		{
			(int first, int last) = group switch { 0 => (1, 9), 1 => (10, 26), _ => (27, 40) };
			if (data.Length > 7089)
			{
				break;
			}

			List<(int Mode, int Start, int End)> segments = Divide(data, group, gs1);
			BitWriter bits = new();
			if (utf8)
			{
				bits.Write(7, 4);
				bits.Write(26, 8);
			}

			if (gs1)
			{
				bits.Write(5, 4);
			}

			foreach ((int mode, int start, int end) in segments)
			{
				Write(bits, data, mode, start, end, CountBits[mode][group], gs1);
			}

			for (int version = first; version <= last; version++)
			{
				if (bits.Count > DataCodewords(version, level) * 8)
				{
					continue;
				}

				// A higher level that fits the same size is free.
				BarcodeErrorCorrection best = level;
				while (best < BarcodeErrorCorrection.High && bits.Count <= DataCodewords(version, best + 1) * 8)
				{
					best++;
				}

				return Build(bits, version, best);
			}
		}

		throw new ArgumentException($"The data are too long for a QR Code with the error correction {level}.", "text");
	}

	/// <summary>Returns the number of modules that hold codewords and remainder bits.</summary>
	private static int DataModules(int version)
	{
		int size = (version * 4) + 17;
		int modules = size * size;
		modules -= 3 * 64;                  // finder patterns with their separators
		modules -= 2 * (size - 16);         // timing patterns
		modules -= 31;                      // format information, and the dark module
		if (version >= 2)
		{
			int side = (version / 7) + 2;
			modules -= ((side * side) - 3) * 25;
			modules += (side - 2) * 2 * 5;  // those on the timing patterns were counted twice
		}

		return version >= 7 ? modules - 36 : modules;
	}

	/// <summary>Returns the number of data codewords.</summary>
	/// <param name="version">The version.</param>
	/// <param name="level">The error correction.</param>
	/// <returns>The number, without those of the error correction.</returns>
	internal static int DataCodewords(int version, BarcodeErrorCorrection level) =>
		(DataModules(version) / 8) - (BlockCorrection[(int)level][version - 1] * BlockCount[(int)level][version - 1]);

	private static bool Fits(int mode, byte value) => mode switch
	{
		Numeric => value is >= (byte)'0' and <= (byte)'9',
		Letters => value < 128 && Alphanumeric.IndexOf((char)value) >= 0,
		_ => true,
	};

	/// <summary>Divides the data into segments with the fewest bits for a group of versions.</summary>
	private static List<(int Mode, int Start, int End)> Divide(byte[] data, int group, bool gs1)
	{
		const int Never = int.MaxValue / 2;
		int[] cost = { Never, Never, Never };
		sbyte[] previous = new sbyte[data.Length * 3];
		for (int i = 0; i < data.Length; i++)
		{
			int[] next = { Never, Never, Never };
			for (int mode = 0; mode < 3; mode++)
			{
				bool separator = gs1 && data[i] == Gs1Data.Separator;
				if (!Fits(mode, data[i]) && !(separator && mode == Letters))
				{
					continue;
				}

				// In alphanumeric mode, FNC1 is a percent sign and a percent sign is two (7.4.8.3).
				int character = gs1 && mode == Letters && data[i] == '%' ? 2 * CharacterCost[mode] : CharacterCost[mode];
				int header = (4 + CountBits[mode][group]) * 6;
				int best = i == 0 ? header : Never;
				int from = -1;
				for (int old = 0; old < 3 && i > 0; old++)
				{
					int start = old == mode ? cost[old] : (((cost[old] + 5) / 6) * 6) + header;
					if (start < best)
					{
						best = start;
						from = old;
					}
				}

				next[mode] = best + character;
				previous[(i * 3) + mode] = (sbyte)from;
			}

			cost = next;
		}

		List<(int Mode, int Start, int End)> segments = new();
		int current = 0;
		for (int mode = 1; mode < 3; mode++)
		{
			if ((cost[mode] + 5) / 6 < (cost[current] + 5) / 6)
			{
				current = mode;
			}
		}

		int stop = data.Length;
		for (int i = data.Length - 1; i >= 0; i--)
		{
			int old = previous[(i * 3) + current];
			if (old != current)
			{
				segments.Insert(0, (current, i, stop));
				stop = i;
				current = old;
			}
		}

		return segments;
	}

	private static void Write(BitWriter bits, byte[] data, int mode, int start, int end, int countBits, bool gs1)
	{
		List<int> values = new(end - start);
		for (int i = start; i < end; i++)
		{
			if (mode == Letters)
			{
				bool separator = gs1 && data[i] == Gs1Data.Separator;
				int value = Alphanumeric.IndexOf(separator ? '%' : (char)data[i]);
				values.Add(value);
				if (gs1 && data[i] == '%')
				{
					values.Add(value);
				}
			}
			else
			{
				values.Add(mode == Numeric ? data[i] - '0' : data[i]);
			}
		}

		bits.Write(ModeIndicator[mode], 4);
		bits.Write(values.Count, countBits);
		int group = 3 - mode;
		int radix = mode == Numeric ? 10 : 45;
		for (int i = 0; i < values.Count; i += group)
		{
			int count = Math.Min(group, values.Count - i);
			int value = 0;
			for (int j = 0; j < count; j++)
			{
				value = (value * radix) + values[i + j];
			}

			bits.Write(value, mode switch { Numeric => (count * 3) + 1, Letters => (count * 5) + 1, _ => 8 });
		}
	}

	private static BarcodeSymbol Build(BitWriter bits, int version, BarcodeErrorCorrection level)
	{
		// The terminator, the rest of the last byte, and the pad codewords (7.4.9, 7.4.10).
		int capacity = DataCodewords(version, level);
		bits.Write(0, Math.Min(4, (capacity * 8) - bits.Count));
		bits.Write(0, (8 - (bits.Count % 8)) % 8);
		for (int pad = 0xEC; bits.Count < capacity * 8; pad ^= 0xEC ^ 0x11)
		{
			bits.Write(pad, 8);
		}

		byte[] codewords = Interleave(bits.ToArray(), version, level, out int[] blocks);
		int size = (version * 4) + 17;
		bool[] dark = new bool[size * size];
		bool[] reserved = new bool[size * size];
		DrawPatterns(dark, reserved, size, version);
		int[] map = Place(codewords, dark, reserved, size);

		int bestMask = 0;
		int bestPenalty = int.MaxValue;
		for (int mask = 0; mask < 8; mask++)
		{
			ApplyMask(dark, reserved, size, mask);
			DrawFormat(dark, size, level, mask);
			int penalty = Penalty(dark, size);
			if (penalty < bestPenalty)
			{
				bestPenalty = penalty;
				bestMask = mask;
			}

			ApplyMask(dark, reserved, size, mask);
		}

		ApplyMask(dark, reserved, size, bestMask);
		DrawFormat(dark, size, level, bestMask);
		return new BarcodeSymbol(size, size, dark)
		{
			Level = level,
			CodewordOfModule = map,
			BlockOfCodeword = blocks,
			CorrectionOfBlock = BlockCorrection[(int)level][version - 1],
		};
	}

	/// <summary>Adds the error correction, and orders the codewords of the blocks as they are placed (7.6).</summary>
	private static byte[] Interleave(byte[] data, int version, BarcodeErrorCorrection level, out int[] blocks)
	{
		int count = BlockCount[(int)level][version - 1];
		int correction = BlockCorrection[(int)level][version - 1];
		int shortLength = data.Length / count;
		int shortBlocks = count - (data.Length % count);
		byte[][] parts = new byte[count][];
		byte[][] corrections = new byte[count][];
		int position = 0;
		for (int i = 0; i < count; i++)
		{
			parts[i] = new byte[shortLength + (i < shortBlocks ? 0 : 1)];
			Array.Copy(data, position, parts[i], 0, parts[i].Length);
			position += parts[i].Length;
			corrections[i] = Correction.Encode(parts[i], correction);
		}

		byte[] result = new byte[data.Length + (count * correction)];
		blocks = new int[result.Length];
		int target = 0;
		foreach (byte[][] source in new[] { parts, corrections })
		{
			int longest = source[count - 1].Length;
			for (int j = 0; j < longest; j++)
			{
				for (int i = 0; i < count; i++)
				{
					if (j < source[i].Length)
					{
						blocks[target] = i;
						result[target++] = source[i][j];
					}
				}
			}
		}

		return result;
	}

	/// <summary>Draws the function patterns, and marks them and the places of the format and version information.</summary>
	/// <param name="dark">The modules.</param>
	/// <param name="reserved">The modules that hold no data.</param>
	/// <param name="size">The number of modules of a side.</param>
	/// <param name="version">The version.</param>
	internal static void DrawPatterns(bool[] dark, bool[] reserved, int size, int version)
	{
		void Set(int x, int y, bool value)
		{
			if (x >= 0 && y >= 0 && x < size && y < size)
			{
				dark[(y * size) + x] = value;
				reserved[(y * size) + x] = true;
			}
		}

		for (int i = 0; i < size; i++)
		{
			Set(6, i, i % 2 == 0);
			Set(i, 6, i % 2 == 0);
		}

		foreach ((int cx, int cy) in new[] { (3, 3), (size - 4, 3), (3, size - 4) })
		{
			for (int y = -4; y <= 4; y++)
			{
				for (int x = -4; x <= 4; x++)
				{
					int ring = Math.Max(Math.Abs(x), Math.Abs(y));
					Set(cx + x, cy + y, ring is not (2 or 4));
				}
			}
		}

		int[] centers = AlignmentCenters(version);
		for (int i = 0; i < centers.Length; i++)
		{
			for (int j = 0; j < centers.Length; j++)
			{
				if ((i == 0 && (j == 0 || j == centers.Length - 1)) || (j == 0 && i == centers.Length - 1))
				{
					continue;
				}

				for (int y = -2; y <= 2; y++)
				{
					for (int x = -2; x <= 2; x++)
					{
						Set(centers[i] + x, centers[j] + y, Math.Max(Math.Abs(x), Math.Abs(y)) != 1);
					}
				}
			}
		}

		// The places of the format information. The dark module is one of them.
		for (int i = 0; i < 9; i++)
		{
			reserved[(8 * size) + i] = true;
			reserved[(i * size) + 8] = true;
			if (i < 8)
			{
				reserved[(8 * size) + size - 1 - i] = true;
				reserved[((size - 1 - i) * size) + 8] = true;
			}
		}

		if (version >= 7)
		{
			int value = Checked(version, 12, 0x1F25);
			for (int i = 0; i < 18; i++)
			{
				Set(size - 11 + (i % 3), i / 3, ((value >> i) & 1) != 0);
				Set(i / 3, size - 11 + (i % 3), ((value >> i) & 1) != 0);
			}
		}
	}

	/// <summary>Returns the rows and columns of the centers of the alignment patterns (annex E).</summary>
	/// <param name="version">The version.</param>
	/// <returns>The coordinates.</returns>
	internal static int[] AlignmentCenters(int version)
	{
		int last = (version * 4) + 10;
		if (version == 1)
		{
			return Array.Empty<int>();
		}

		if (version < 7)
		{
			return new[] { 6, last };
		}

		int[] centers = new int[(version / 7) + 2];
		int second = SecondAlignment[version - 7];
		int step = (last - second) / (centers.Length - 2);
		centers[0] = 6;
		for (int i = 1; i < centers.Length; i++)
		{
			centers[i] = second + ((i - 1) * step);
		}

		return centers;
	}

	/// <summary>Returns a value followed by the remainder of its division, as the BCH codes of annexes C and D.</summary>
	/// <param name="value">The value.</param>
	/// <param name="bits">The number of bits of the remainder.</param>
	/// <param name="generator">The generator polynomial.</param>
	/// <returns>The value with its check bits.</returns>
	internal static int Checked(int value, int bits, int generator)
	{
		int remainder = value << bits;
		for (int i = 30; i >= bits; i--)
		{
			if (((remainder >> i) & 1) != 0)
			{
				remainder ^= generator << (i - bits);
			}
		}

		return (value << bits) | remainder;
	}

	private static void DrawFormat(bool[] dark, int size, BarcodeErrorCorrection level, int mask)
	{
		int indicator = level switch
		{
			BarcodeErrorCorrection.Low => 1,
			BarcodeErrorCorrection.Medium => 0,
			BarcodeErrorCorrection.Quartile => 3,
			_ => 2,
		};
		int value = Checked((indicator << 3) | mask, 10, 0x537) ^ 0x5412;
		for (int i = 0; i < 15; i++)
		{
			bool bit = ((value >> i) & 1) != 0;

			// Around the upper left finder pattern: down column 8, then along row 8, without the timing patterns.
			(int x, int y) = i switch { < 6 => (8, i), < 8 => (8, i + 1), 8 => (7, 8), _ => (14 - i, 8) };
			dark[(y * size) + x] = bit;

			// The second copy: beside the upper right one, and below the lower left one.
			(x, y) = i < 8 ? (size - 1 - i, 8) : (8, size - 15 + i);
			dark[(y * size) + x] = bit;
		}

		dark[((size - 8) * size) + 8] = true;
	}

	/// <summary>Places the codewords.</summary>
	/// <returns>The codeword of each module, or -1.</returns>
	private static int[] Place(byte[] codewords, bool[] dark, bool[] reserved, int size)
	{
		int[] map = new int[size * size];
		for (int i = 0; i < map.Length; i++)
		{
			map[i] = -1;
		}

		int[] places = GetPlaces(reserved, size);
		for (int bit = 0; bit < codewords.Length * 8; bit++)
		{
			dark[places[bit]] = ((codewords[bit >> 3] >> (7 - (bit & 7))) & 1) != 0;
			map[places[bit]] = bit >> 3;
		}

		return map;
	}

	/// <summary>
	/// Returns the module of each bit of the codewords, the highest bit of the first one first: in columns of two modules, from
	/// the lower right corner up and down (7.7.3).
	/// </summary>
	/// <param name="reserved">The modules that hold no data.</param>
	/// <param name="size">The number of modules of a side.</param>
	/// <returns>The modules, those of the remainder bits at the end.</returns>
	internal static int[] GetPlaces(bool[] reserved, int size)
	{
		List<int> places = new(size * size);
		bool up = true;
		for (int right = size - 1; right > 0; right -= 2)
		{
			if (right == 6)
			{
				right = 5;
			}

			for (int i = 0; i < size; i++)
			{
				int y = up ? size - 1 - i : i;
				for (int x = right; x >= right - 1; x--)
				{
					int module = (y * size) + x;
					if (!reserved[module])
					{
						places.Add(module);
					}
				}
			}

			up = !up;
		}

		return places.ToArray();
	}

	/// <summary>Inverts the modules of a mask pattern (table 10). A second call takes it off again.</summary>
	/// <param name="dark">The modules.</param>
	/// <param name="reserved">The modules that hold no data.</param>
	/// <param name="size">The number of modules of a side.</param>
	/// <param name="mask">The mask, 0 to 7.</param>
	internal static void ApplyMask(bool[] dark, bool[] reserved, int size, int mask)
	{
		for (int i = 0; i < size; i++)
		{
			for (int j = 0; j < size; j++)
			{
				bool invert = mask switch
				{
					0 => (i + j) % 2 == 0,
					1 => i % 2 == 0,
					2 => j % 3 == 0,
					3 => (i + j) % 3 == 0,
					4 => ((i / 2) + (j / 3)) % 2 == 0,
					5 => ((i * j) % 2) + ((i * j) % 3) == 0,
					6 => (((i * j) % 2) + ((i * j) % 3)) % 2 == 0,
					_ => (((i + j) % 2) + ((i * j) % 3)) % 2 == 0,
				};
				int module = (i * size) + j;
				dark[module] ^= invert && !reserved[module];
			}
		}
	}

	/// <summary>Judges how hard a masked symbol is to read (7.8.3).</summary>
	private static int Penalty(bool[] dark, int size)
	{
		int penalty = 0;
		int count = 0;
		for (int direction = 0; direction < 2; direction++)
		{
			int along = direction == 0 ? 1 : size;
			int across = direction == 0 ? size : 1;
			for (int line = 0; line < size; line++)
			{
				int start = line * across;
				int run = 0;
				int last = 0;
				bool color = false;
				for (int i = 0; i < size; i++)
				{
					bool value = dark[start + (i * along)];
					if (i > 0 && value == color)
					{
						run++;
					}
					else
					{
						run = 1;
						color = value;
					}

					// Five of a color in a row cost 3 points, each further one 1.
					penalty += run == 5 ? 3 : run > 5 ? 1 : 0;

					// The last 11 modules: a pattern like that of a finder, 1011101, with four light ones before or after it.
					last = ((last << 1) | (value ? 1 : 0)) & 0x7FF;
					if (i >= 10 && last is 0x5D0 or 0x05D)
					{
						penalty += 40;
					}
				}
			}
		}

		for (int y = 0; y < size; y++)
		{
			for (int x = 0; x < size; x++)
			{
				int module = (y * size) + x;
				count += dark[module] ? 1 : 0;
				if (x > 0 && y > 0 && dark[module] == dark[module - 1] && dark[module] == dark[module - size] && dark[module] == dark[module - size - 1])
				{
					penalty += 3;
				}
			}
		}

		// 10 points for each 5 % away from as many dark as light modules.
		return penalty + (Math.Abs((count * 20) - (size * size * 10)) / (size * size) * 10);
	}

	/// <summary>Collects bits, the highest first.</summary>
	private sealed class BitWriter
	{
		private readonly List<byte> bytes = new();

		public int Count { get; private set; }

		public void Write(int value, int bits)
		{
			for (int i = bits - 1; i >= 0; i--)
			{
				if (this.Count % 8 == 0)
				{
					this.bytes.Add(0);
				}

				if (((value >> i) & 1) != 0)
				{
					this.bytes[this.bytes.Count - 1] |= (byte)(0x80 >> (this.Count % 8));
				}

				this.Count++;
			}
		}

		public byte[] ToArray() => this.bytes.ToArray();
	}
}
