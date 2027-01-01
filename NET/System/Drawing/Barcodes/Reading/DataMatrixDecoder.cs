// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;

namespace System.Drawing.Barcodes;

/// <summary>
/// Reads the modules of a Data Matrix (ISO/IEC 16022, ECC 200).
/// </summary>
internal static class DataMatrixDecoder
{
	/// <summary>Reads a symbol.</summary>
	/// <param name="modules">The modules, row by row, with the finder patterns.</param>
	/// <param name="size">The line of <see cref="DataMatrixEncoder.Sizes"/>.</param>
	/// <param name="corners">Its corners in the picture.</param>
	/// <returns>The code, or <see langword="null"/> when it has too many errors or is none.</returns>
	public static FoundCode? Decode(bool[] modules, short[] size, Numerics.Vector2[] corners)
	{
		int rows = size[0], columns = size[1], regionRows = size[2], regionColumns = size[3], capacity = size[4], blocks = size[6];
		int correction = size[5] / blocks;
		int dataRows = rows - (2 * (rows / regionRows)), dataColumns = columns - (2 * (columns / regionColumns));
		int[] places = DataMatrixEncoder.GetPlaces(dataRows, dataColumns);
		byte[] all = new byte[places.Length / 8];
		for (int bit = 0; bit < places.Length; bit++)
		{
			int row = places[bit] / dataColumns, column = places[bit] % dataColumns;
			row += 1 + (2 * (row / (regionRows - 2)));
			column += 1 + (2 * (column / (regionColumns - 2)));
			all[bit >> 3] |= (byte)(modules[(row * columns) + column] ? 0x80 >> (bit & 7) : 0);
		}

		byte[] data = new byte[capacity];
		int corrected = 0;
		for (int block = 0; block < blocks; block++)
		{
			int length = (capacity - block + blocks - 1) / blocks;
			byte[] codewords = new byte[length + correction];
			for (int i = 0; i < length; i++)
			{
				codewords[i] = all[block + (i * blocks)];
			}

			for (int i = 0; i < correction; i++)
			{
				codewords[length + i] = all[capacity + block + (i * blocks)];
			}

			int errors = DataMatrixEncoder.Correction.Correct(codewords, correction, correction / 2);
			if (errors < 0)
			{
				return null;
			}

			corrected += errors;
			for (int i = 0; i < length; i++)
			{
				data[block + (i * blocks)] = codewords[i];
			}
		}

		CodeText text = new(guess: false);
		if (!TryParse(data, text, out bool gs1))
		{
			return null;
		}

		return new FoundCode(gs1 ? BarcodeFormat.Gs1DataMatrix : BarcodeFormat.DataMatrix, text.GetText(gs1), text.GetBytes(), corners) { Corrected = corrected };
	}

	private static bool TryParse(byte[] data, CodeText text, out bool gs1)
	{
		gs1 = false;
		string end = string.Empty;
		bool upper = false;
		int position = 0;
		while (position < data.Length)
		{
			int codeword = data[position++];
			switch (codeword)
			{
				case 0:
					return false;

				case <= 128:
					text.Add((byte)(codeword - 1 + (upper ? 128 : 0)));
					upper = false;
					break;

				case 129:
					// The rest is padding.
					position = data.Length;
					break;

				case <= 229:
					text.Add((byte)('0' + ((codeword - 130) / 10)));
					text.Add((byte)('0' + ((codeword - 130) % 10)));
					break;

				case 230 or 238 or 239:
					if (!TryReadTriples(data, ref position, codeword, text))
					{
						return false;
					}

					break;

				case 231:
					if (!TryReadBytes(data, ref position, text))
					{
						return false;
					}

					break;

				case 232:
					// FNC1 comes first in GS1 data, or after the header of a part of them.
					if (position == 1 || (position == 5 && data[0] == 233))
					{
						gs1 = true;
					}
					else
					{
						text.Add((byte)Gs1Data.Separator);
					}

					break;

				case 233:
					// One of several symbols with parts of a text: its number and the file. Each part is read alone.
					position += 3;
					break;

				case 234:
					break;

				case 235:
					upper = true;
					break;

				case 236 or 237:
					// The headers and the end of ISO/IEC 15434 messages.
					foreach (char c in codeword == 236 ? "[)>\u001E05\u001D" : "[)>\u001E06\u001D")
					{
						text.Add((byte)c);
					}

					end = "\u001E\u0004";
					break;

				case 240:
					ReadEdifact(data, ref position, text);
					break;

				case 241:
					// One to three codewords (5.4.1).
					int first = position < data.Length ? data[position++] : 0;
					int second = first > 127 && position < data.Length ? data[position++] : 1;
					int third = first > 191 && position < data.Length ? data[position++] : 1;
					text.SetCharacterSet(first <= 127 ? first - 1
						: first <= 191 ? ((first - 128) * 254) + second - 1 + 127
						: ((first - 192) * 64516) + ((second - 1) * 254) + third - 1 + 16383);
					break;

				default:
					return false;
			}
		}

		foreach (char c in end)
		{
			text.Add((byte)c);
		}

		return true;
	}

	/// <summary>Reads three values in every two codewords: C40 (230), ANSI X12 (238) or Text (239).</summary>
	private static bool TryReadTriples(byte[] data, ref int position, int mode, CodeText text)
	{
		int set = 0;
		bool upper = false;

		// A single codeword at the end is ASCII.
		while (position + 1 < data.Length)
		{
			if (data[position] == 254)
			{
				position++;
				return true;
			}

			int value = (data[position] << 8) + data[position + 1] - 1;
			position += 2;
			if (value >= 64000 || value < 0)
			{
				return false;
			}

			foreach (int v in new[] { value / 1600, (value / 40) % 40, value % 40 })
			{
				if (mode == 238)
				{
					text.Add((byte)(v switch { 0 => 13, 1 => '*', 2 => '>', 3 => ' ', < 14 => '0' + v - 4, _ => 'A' + v - 14 }));
					continue;
				}

				int c;
				switch (set)
				{
					case 0 when v < 3:
						set = v + 1;
						continue;

					case 0:
						c = v switch { 3 => ' ', < 14 => '0' + v - 4, _ => (mode == 239 ? 'a' : 'A') + v - 14 };
						break;

					case 1:
						c = v;
						break;

					case 2 when v == 27:
						text.Add((byte)Gs1Data.Separator);
						set = 0;
						continue;

					case 2 when v == 30:
						upper = true;
						set = 0;
						continue;

					case 2 when v > 30:
						return false;

					case 2:
						c = v < 15 ? v + 33 : v < 22 ? v - 15 + 58 : v - 22 + 91;
						break;

					default:
						c = v + 96;
						if (mode == 239 && v is >= 1 and <= 26)
						{
							c -= 32;
						}

						break;
				}

				if (c > 127)
				{
					return false;
				}

				text.Add((byte)(c + (upper ? 128 : 0)));
				upper = false;
				set = 0;
			}
		}

		if (position < data.Length && data[position] == 254)
		{
			position++;
		}

		return true;
	}

	/// <summary>Reads four values of six bits in every three codewords.</summary>
	private static void ReadEdifact(byte[] data, ref int position, CodeText text)
	{
		// One or two codewords at the end are ASCII.
		while (position + 2 < data.Length)
		{
			int value = (data[position] << 16) | (data[position + 1] << 8) | data[position + 2];
			for (int i = 0; i < 4; i++)
			{
				int v = (value >> (18 - (6 * i))) & 0x3F;
				if (v == 0x1F)
				{
					// Back to ASCII with the next whole codeword.
					position += Math.Min(3, i + 1);
					return;
				}

				text.Add((byte)((v & 0x20) != 0 ? v : v | 0x40));
			}

			position += 3;
		}
	}

	private static bool TryReadBytes(byte[] data, ref int position, CodeText text)
	{
		// Annex B.2: each codeword has a number added that depends on its place.
		int Next(ref int place)
		{
			int value = data[place] - (((149 * (place + 1)) % 255) + 1);
			place++;
			return value < 0 ? value + 256 : value;
		}

		if (position >= data.Length)
		{
			return false;
		}

		int length = Next(ref position);
		if (length == 0)
		{
			length = data.Length - position;
		}
		else if (length > 249)
		{
			if (position >= data.Length)
			{
				return false;
			}

			length = ((length - 249) * 250) + Next(ref position);
		}

		if (position + length > data.Length)
		{
			return false;
		}

		for (; length > 0; length--)
		{
			text.Add((byte)Next(ref position));
		}

		return true;
	}
}
