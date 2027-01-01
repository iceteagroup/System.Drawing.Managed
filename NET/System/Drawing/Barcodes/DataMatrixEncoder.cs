// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;

namespace System.Drawing.Barcodes;

/// <summary>
/// Makes Data Matrix symbols (ISO/IEC 16022, ECC 200).
/// </summary>
/// <remarks>
/// The data are encoded in ASCII, C40, Text and Base 256, divided for the fewest codewords by dynamic programming. X12 and
/// EDIFACT are not used: they save little, for few kinds of data. Text beyond Latin-1 is UTF-8, announced with an ECI.
/// </remarks>
internal static class DataMatrixEncoder
{
	private const int Ascii = 0;
	private const int C40 = 1;
	private const int Text = 2;
	private const int Base256 = 3;

	/// <summary>
	/// The symbols (table 7), the smallest first: rows, columns, those of a data region with its finder pattern, data codewords,
	/// error correction codewords, blocks.
	/// </summary>
	internal static readonly short[][] Sizes =
	{
		new short[] { 10, 10, 10, 10, 3, 5, 1 },
		new short[] { 12, 12, 12, 12, 5, 7, 1 },
		new short[] { 8, 18, 8, 18, 5, 7, 1 },
		new short[] { 14, 14, 14, 14, 8, 10, 1 },
		new short[] { 8, 32, 8, 16, 10, 11, 1 },
		new short[] { 16, 16, 16, 16, 12, 12, 1 },
		new short[] { 12, 26, 12, 26, 16, 14, 1 },
		new short[] { 18, 18, 18, 18, 18, 14, 1 },
		new short[] { 20, 20, 20, 20, 22, 18, 1 },
		new short[] { 12, 36, 12, 18, 22, 18, 1 },
		new short[] { 22, 22, 22, 22, 30, 20, 1 },
		new short[] { 24, 24, 24, 24, 36, 24, 1 },
		new short[] { 16, 36, 16, 18, 32, 24, 1 },
		new short[] { 26, 26, 26, 26, 44, 28, 1 },
		new short[] { 16, 48, 16, 24, 49, 28, 1 },
		new short[] { 32, 32, 16, 16, 62, 36, 1 },
		new short[] { 36, 36, 18, 18, 86, 42, 1 },
		new short[] { 40, 40, 20, 20, 114, 48, 1 },
		new short[] { 44, 44, 22, 22, 144, 56, 1 },
		new short[] { 48, 48, 24, 24, 174, 68, 1 },
		new short[] { 52, 52, 26, 26, 204, 84, 2 },
		new short[] { 64, 64, 16, 16, 280, 112, 2 },
		new short[] { 72, 72, 18, 18, 368, 144, 4 },
		new short[] { 80, 80, 20, 20, 456, 192, 4 },
		new short[] { 88, 88, 22, 22, 576, 224, 4 },
		new short[] { 96, 96, 24, 24, 696, 272, 4 },
		new short[] { 104, 104, 26, 26, 816, 336, 6 },
		new short[] { 120, 120, 20, 20, 1050, 408, 6 },
		new short[] { 132, 132, 22, 22, 1304, 496, 8 },
		new short[] { 144, 144, 24, 24, 1558, 620, 10 },
	};

	/// <summary>
	/// The places of the bits of a codeword, the highest bit first, relative to its last module (figure F.1); then those of the
	/// four corner cases (figures F.3 to F.6), where a negative row or column counts from the end.
	/// </summary>
	private static readonly sbyte[][] Shapes =
	{
		new sbyte[] { -2, -2, -2, -1, -1, -2, -1, -1, -1, 0, 0, -2, 0, -1, 0, 0 },
		new sbyte[] { -1, 0, -1, 1, -1, 2, 0, -2, 0, -1, 1, -1, 2, -1, 3, -1 },
		new sbyte[] { -3, 0, -2, 0, -1, 0, 0, -4, 0, -3, 0, -2, 0, -1, 1, -1 },
		new sbyte[] { -3, 0, -2, 0, -1, 0, 0, -2, 0, -1, 1, -1, 2, -1, 3, -1 },
		new sbyte[] { -1, 0, -1, -1, 0, -3, 0, -2, 0, -1, 1, -3, 1, -2, 1, -1 },
	};

	/// <summary>The error correction of Data Matrix.</summary>
	internal static readonly ReedSolomon Correction = new(0x12D, 1);

	/// <summary>Encodes data.</summary>
	/// <param name="data">The bytes: Latin-1, UTF-8 or binary; for GS1 data with <see cref="Gs1Data.Separator"/> for FNC1.</param>
	/// <param name="utf8">Whether the bytes are text in UTF-8 that needs an ECI.</param>
	/// <param name="gs1">Whether the data are GS1 element strings.</param>
	/// <param name="rectangle">Whether the symbol is a rectangle when the data fit the largest one.</param>
	/// <returns>The symbol.</returns>
	public static BarcodeSymbol Encode(byte[] data, bool utf8, bool gs1, bool rectangle)
	{
		if (data.Length <= 3116)
		{
			List<byte> codewords = new();
			if (utf8)
			{
				codewords.Add(241);
				codewords.Add(27);    // assignment 26
			}

			if (gs1)
			{
				codewords.Add(232);
			}

			int unlatch = Encode(data, gs1, codewords);
			short[]? size = Find(codewords.Count, unlatch, rectangle) ?? Find(codewords.Count, unlatch, false);
			if (size is not null)
			{
				// Data that fill the symbol need no return to ASCII at the end.
				if (codewords.Count > size[4])
				{
					codewords.RemoveAt(codewords.Count - 1);
				}

				return Build(codewords, size);
			}
		}

		throw new ArgumentException("The data are too long for a Data Matrix.", "text");
	}

	private static short[]? Find(int codewords, int unlatch, bool rectangle)
	{
		foreach (short[] size in Sizes)
		{
			if (size[0] != size[1] == rectangle && (codewords <= size[4] || codewords - unlatch == size[4]))
			{
				return size;
			}
		}

		return null;
	}

	/// <summary>Encodes data into codewords.</summary>
	/// <returns>1 when the last codeword only returns to ASCII, otherwise 0.</returns>
	private static int Encode(byte[] data, bool gs1, List<byte> codewords)
	{
		int unlatch = 0;
		int position = 0;
		foreach ((int mode, int end) in Divide(data, gs1))
		{
			unlatch = 0;
			switch (mode)
			{
				case Ascii:
					codewords.AddRange(AsciiCodewords(data, position, end, gs1));
					break;

				case Base256:
					codewords.Add(231);
					int length = end - position;
					if (length > 249)
					{
						codewords.Add(Randomize((length / 250) + 249, codewords.Count + 1));
					}

					codewords.Add(Randomize(length % 250, codewords.Count + 1));
					for (int i = position; i < end; i++)
					{
						codewords.Add(Randomize(data[i], codewords.Count + 1));
					}

					break;

				default:
					codewords.Add(mode == C40 ? (byte)230 : (byte)239);
					List<int> values = new();
					for (int i = position; i < end; i++)
					{
						AddValues(values, data[i], mode == Text, gs1);
					}

					for (int i = 0; i < values.Count; i += 3)
					{
						int value = (1600 * values[i]) + (40 * values[i + 1]) + values[i + 2] + 1;
						codewords.Add((byte)(value >> 8));
						codewords.Add((byte)value);
					}

					codewords.Add(254);
					unlatch = 1;
					break;
			}

			position = end;
		}

		return unlatch;
	}

	private static IEnumerable<byte> AsciiCodewords(byte[] data, int start, int end, bool gs1)
	{
		for (int i = start; i < end; i++)
		{
			if (i + 1 < end && IsDigit(data[i]) && IsDigit(data[i + 1]))
			{
				yield return (byte)(130 + ((data[i] - '0') * 10) + data[i + 1] - '0');
				i++;
			}
			else if (gs1 && data[i] == Gs1Data.Separator)
			{
				yield return 232;
			}
			else if (data[i] < 128)
			{
				yield return (byte)(data[i] + 1);
			}
			else
			{
				yield return 235;
				yield return (byte)(data[i] - 127);
			}
		}
	}

	private static bool IsDigit(byte value) => value is >= (byte)'0' and <= (byte)'9';

	/// <summary>Hides a codeword of Base 256 from repeating (annex B.2).</summary>
	private static byte Randomize(int value, int position) => (byte)(value + ((149 * position) % 255) + 1);

	/// <summary>Adds the C40 or Text values of a character (tables C.1 and C.2).</summary>
	private static void AddValues(List<int> values, byte character, bool text, bool gs1)
	{
		if (gs1 && character == Gs1Data.Separator)
		{
			values.Add(1);
			values.Add(27);
			return;
		}

		int c = character;
		if (c >= 128)
		{
			values.Add(1);
			values.Add(30);
			c -= 128;
		}

		// Text is C40 with the cases of the letters exchanged.
		if (text && c is >= 'A' and <= 'Z')
		{
			c += 32;
		}
		else if (text && c is >= 'a' and <= 'z')
		{
			c -= 32;
		}

		(int set, int value) = c switch
		{
			' ' => (3, 3),
			>= '0' and <= '9' => (3, c - '0' + 4),
			>= 'A' and <= 'Z' => (3, c - 'A' + 14),
			< 32 => (0, c),
			< 48 => (1, c - 33),
			< 65 => (1, c - 58 + 15),
			< 96 => (1, c - 91 + 22),
			_ => (2, c - 96),
		};
		if (set < 3)
		{
			values.Add(set);
		}

		values.Add(value);
	}

	/// <summary>Divides the data into runs of one encodation with the fewest codewords.</summary>
	private static List<(int Mode, int End)> Divide(byte[] data, bool gs1)
	{
		// The states: ASCII, C40 and Text with 0, 1 or 2 values that wait for a triple, Base 256. The costs are thirds of a
		// codeword. Every run ends in ASCII, so a change goes through state 0.
		const int States = 8;
		const int Never = int.MaxValue / 2;
		int count = data.Length;
		int[] cost = new int[(count + 1) * States];
		int[] previous = new int[(count + 1) * States];
		for (int i = 0; i < cost.Length; i++)
		{
			cost[i] = Never;
		}

		cost[0] = 0;
		previous[0] = -1;
		void Relax(int from, int to, int price)
		{
			if (cost[from] + price < cost[to])
			{
				cost[to] = cost[from] + price;
				previous[to] = from;
			}
		}

		List<int> values = new();
		for (int i = 0; i <= count; i++)
		{
			int here = i * States;
			Relax(here + 1, here, 3);
			Relax(here + 4, here, 3);
			Relax(here + 7, here, 0);
			if (i == count)
			{
				break;
			}

			Relax(here, here + 1, 3);
			Relax(here, here + 4, 3);
			bool separator = gs1 && data[i] == Gs1Data.Separator;
			Relax(here, here + States, data[i] >= 128 ? 6 : 3);
			if (i + 1 < count && IsDigit(data[i]) && IsDigit(data[i + 1]))
			{
				Relax(here, here + (2 * States), 3);
			}

			for (int set = 0; set < 2; set++)
			{
				values.Clear();
				AddValues(values, data[i], set == 1, gs1);
				for (int waiting = 0; waiting < 3; waiting++)
				{
					Relax(here + 1 + (set * 3) + waiting, here + States + 1 + (set * 3) + ((waiting + values.Count) % 3), values.Count * 2);
				}
			}

			if (!separator)
			{
				Relax(here, here + States + 7, 9);
				Relax(here + 7, here + States + 7, 3);
			}
		}

		// Back from the end, over the steps that take a character.
		List<(int Mode, int End)> runs = new();
		int state = count * States;
		int mode = -1;
		while (state > 0)
		{
			int from = previous[state];
			if (from / States != state / States)
			{
				int next = (state % States) switch { 0 => Ascii, < 4 => C40, < 7 => Text, _ => Base256 };
				if (next != mode)
				{
					runs.Insert(0, (next, state / States));
				}

				mode = next;
			}

			state = from;
		}

		return runs;
	}

	private static BarcodeSymbol Build(List<byte> codewords, short[] size)
	{
		int rows = size[0], columns = size[1], regionRows = size[2], regionColumns = size[3], capacity = size[4];
		int blocks = size[6];
		int correction = size[5] / blocks;

		// The pad codewords (5.2.3 and annex B.1).
		for (bool first = true; codewords.Count < capacity; first = false)
		{
			int pad = 129 + (first ? 0 : ((149 * (codewords.Count + 1)) % 253) + 1);
			codewords.Add((byte)(pad > 254 ? pad - 254 : pad));
		}

		byte[] all = new byte[capacity + size[5]];
		codewords.CopyTo(all);
		for (int block = 0; block < blocks; block++)
		{
			byte[] data = new byte[(capacity - block + blocks - 1) / blocks];
			for (int i = 0; i < data.Length; i++)
			{
				data[i] = all[block + (i * blocks)];
			}

			byte[] remainder = Correction.Encode(data, correction);

			// The last two blocks of the largest symbol are shorter. The standard goes on with the next block after the data, but
			// the encoders in use start again with the first one, and readers expect that.
			for (int i = 0; i < correction; i++)
			{
				all[capacity + block + (i * blocks)] = remainder[i];
			}
		}

		int dataRows = rows - (2 * (rows / regionRows));
		int dataColumns = columns - (2 * (columns / regionColumns));
		bool[] modules = Place(all, dataRows, dataColumns);
		bool[] dark = new bool[rows * columns];
		for (int y = 0; y < rows; y++)
		{
			for (int x = 0; x < columns; x++)
			{
				int inX = x % regionColumns;
				int inY = y % regionRows;
				bool value;
				if (inX == 0 || inY == regionRows - 1)
				{
					value = true;
				}
				else if (inY == 0)
				{
					value = inX % 2 == 0;
				}
				else if (inX == regionColumns - 1)
				{
					value = inY % 2 == 1;
				}
				else
				{
					int row = y - 1 - (2 * (y / regionRows));
					int column = x - 1 - (2 * (x / regionColumns));
					value = modules[(row * dataColumns) + column];
				}

				dark[(y * columns) + x] = value;
			}
		}

		return new BarcodeSymbol(columns, rows, dark);
	}

	private static bool[] Place(byte[] codewords, int rows, int columns)
	{
		bool[] dark = new bool[rows * columns];
		int[] places = GetPlaces(rows, columns);
		for (int bit = 0; bit < places.Length; bit++)
		{
			dark[places[bit]] = ((codewords[bit >> 3] >> (7 - (bit & 7))) & 1) != 0;
		}

		// Two modules in the lower right corner stay free in some sizes, and get a fixed pattern.
		if (places.Length < dark.Length)
		{
			dark[dark.Length - 1] = true;
			dark[dark.Length - columns - 2] = true;
		}

		return dark;
	}

	/// <summary>Returns the module of each bit of the codewords, the highest bit of the first one first: along diagonals (annex F).</summary>
	/// <param name="rows">The rows of all data regions, without the finder patterns.</param>
	/// <param name="columns">The columns, likewise.</param>
	/// <returns>The modules.</returns>
	internal static int[] GetPlaces(int rows, int columns)
	{
		int[] modules = new int[rows * columns / 8 * 8];
		bool[] used = new bool[rows * columns];
		int next = 0;
		void Put(int shape, int row, int column)
		{
			int codeword = next++;
			sbyte[] places = Shapes[shape];
			for (int bit = 0; bit < 8; bit++)
			{
				int y = row + places[bit * 2];
				int x = column + places[(bit * 2) + 1];
				if (y < 0)
				{
					y += rows;
					x += shape == 0 ? 4 - ((rows + 4) % 8) : 0;
				}

				if (x < 0)
				{
					x += columns;
					y += shape == 0 ? 4 - ((columns + 4) % 8) : 0;
				}

				int module = (y * columns) + x;
				used[module] = true;
				modules[(codeword * 8) + bit] = module;
			}
		}

		void PutIfFree(int row, int column)
		{
			if (row >= 0 && row < rows && column >= 0 && column < columns && !used[(row * columns) + column])
			{
				Put(0, row, column);
			}
		}

		int r = 4;
		int c = 0;
		while (r < rows || c < columns)
		{
			if (r == rows && c == 0)
			{
				Put(1, 0, 0);
			}

			if (r == rows - 2 && c == 0 && columns % 4 != 0)
			{
				Put(2, 0, 0);
			}

			if (r == rows - 2 && c == 0 && columns % 8 == 4)
			{
				Put(3, 0, 0);
			}

			if (r == rows + 4 && c == 2 && columns % 8 == 0)
			{
				Put(4, 0, 0);
			}

			for (; r >= 0 && c < columns; r -= 2, c += 2)
			{
				PutIfFree(r, c);
			}

			r += 1;
			c += 3;
			for (; r < rows && c >= 0; r += 2, c -= 2)
			{
				PutIfFree(r, c);
			}

			r += 3;
			c += 1;
		}

		return modules;
	}
}
