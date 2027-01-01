// Copyright (c) Ice Tea Group LLC.

using System.Collections.Concurrent;

namespace System.Drawing.Barcodes;

/// <summary>
/// Reads the modules of a QR Code (ISO/IEC 18004, 7 and the decode algorithm of 12).
/// </summary>
internal static class QrDecoder
{
	private static readonly ConcurrentDictionary<int, (bool[] Reserved, int[] Places)> Layouts = new();

	/// <summary>Reads a symbol.</summary>
	/// <param name="modules">The modules, row by row.</param>
	/// <param name="size">The number of modules of a side.</param>
	/// <param name="corners">Its corners in the picture.</param>
	/// <returns>The code, or <see langword="null"/> when it has too many errors or is none.</returns>
	public static FoundCode? Decode(bool[] modules, int size, Numerics.Vector2[] corners)
	{
		int version = (size - 17) / 4;
		if (!TryReadFormat(modules, size, out BarcodeErrorCorrection level, out int mask))
		{
			return null;
		}

		(bool[] reserved, int[] places) = Layouts.GetOrAdd(version, static v =>
		{
			int side = (v * 4) + 17;
			bool[] marked = new bool[side * side];
			QrEncoder.DrawPatterns(new bool[side * side], marked, side, v);
			return (marked, QrEncoder.GetPlaces(marked, side));
		});
		bool[] dark = (bool[])modules.Clone();
		QrEncoder.ApplyMask(dark, reserved, size, mask);
		byte[] codewords = new byte[places.Length / 8];
		for (int bit = 0; bit < codewords.Length * 8; bit++)
		{
			codewords[bit >> 3] |= (byte)(dark[places[bit]] ? 0x80 >> (bit & 7) : 0);
		}

		byte[]? data = Correct(codewords, version, level, out int corrected);
		if (data is null)
		{
			return null;
		}

		CodeText text = new(guess: true);
		if (!TryParse(data, version, text, out bool gs1))
		{
			return null;
		}

		return new FoundCode(gs1 ? BarcodeFormat.Gs1QrCode : BarcodeFormat.QrCode, text.GetText(gs1), text.GetBytes(), corners) { Level = level, Corrected = corrected };
	}

	/// <summary>Finds the version that is nearest to 18 bits of version information, with up to 3 wrong ones.</summary>
	/// <param name="bits">The bits.</param>
	/// <returns>The version, 7 to 40, or 0.</returns>
	public static int FindVersion(int bits)
	{
		for (int version = 7; version <= 40; version++)
		{
			if (CountBits(QrEncoder.Checked(version, 12, 0x1F25) ^ bits) <= 3)
			{
				return version;
			}
		}

		return 0;
	}

	private static bool TryReadFormat(bool[] modules, int size, out BarcodeErrorCorrection level, out int mask)
	{
		int first = 0, second = 0;
		for (int i = 0; i < 15; i++)
		{
			(int x, int y) = i switch { < 6 => (8, i), < 8 => (8, i + 1), 8 => (7, 8), _ => (14 - i, 8) };
			first |= modules[(y * size) + x] ? 1 << i : 0;
			(x, y) = i < 8 ? (size - 1 - i, 8) : (8, size - 15 + i);
			second |= modules[(y * size) + x] ? 1 << i : 0;
		}

		int best = 4, value = 0;
		for (int i = 0; i < 32; i++)
		{
			int expected = QrEncoder.Checked(i, 10, 0x537) ^ 0x5412;
			int distance = Math.Min(CountBits(expected ^ first), CountBits(expected ^ second));
			if (distance < best)
			{
				best = distance;
				value = i;
			}
		}

		level = (value >> 3) switch
		{
			0 => BarcodeErrorCorrection.Medium,
			1 => BarcodeErrorCorrection.Low,
			2 => BarcodeErrorCorrection.High,
			_ => BarcodeErrorCorrection.Quartile,
		};
		mask = value & 7;
		return best < 4;
	}

	private static int CountBits(int value)
	{
		int count = 0;
		for (; value != 0; value &= value - 1)
		{
			count++;
		}

		return count;
	}

	private static byte[]? Correct(byte[] codewords, int version, BarcodeErrorCorrection level, out int corrected)
	{
		corrected = 0;
		int count = QrEncoder.BlockCount[(int)level][version - 1];
		int correction = QrEncoder.BlockCorrection[(int)level][version - 1];
		int capacity = QrEncoder.DataCodewords(version, level);
		int shortLength = capacity / count;
		int shortBlocks = count - (capacity % count);

		// The smallest symbols keep a few codewords to notice a wrong correction (table 9, note b).
		int kept = (version, level) switch
		{
			(1, BarcodeErrorCorrection.Low) => 3,
			(1, BarcodeErrorCorrection.Medium) or (2, BarcodeErrorCorrection.Low) => 2,
			(1, _) or (3, BarcodeErrorCorrection.Low) => 1,
			_ => 0,
		};
		byte[] data = new byte[capacity];
		int target = 0;
		for (int block = 0; block < count; block++)
		{
			int length = shortLength + (block < shortBlocks ? 0 : 1);
			byte[] all = new byte[length + correction];
			for (int i = 0; i < length; i++)
			{
				// The longer blocks are the last ones, and only they have a last data codeword.
				all[i] = codewords[i < shortLength ? (i * count) + block : (shortLength * count) + block - shortBlocks];
			}

			for (int i = 0; i < correction; i++)
			{
				all[length + i] = codewords[capacity + (i * count) + block];
			}

			int errors = QrEncoder.Correction.Correct(all, correction, (correction - kept) / 2);
			if (errors < 0)
			{
				return null;
			}

			corrected += errors;
			Array.Copy(all, 0, data, target, length);
			target += length;
		}

		return data;
	}

	/// <summary>Reads the segments (7.4). Data that end too early or have no such segments are no QR Code.</summary>
	private static bool TryParse(byte[] data, int version, CodeText text, out bool gs1)
	{
		gs1 = false;
		bool fnc1 = false;
		int group = version < 10 ? 0 : version < 27 ? 1 : 2;
		BitReader bits = new(data);
		while (bits.Left >= 4)
		{
			int mode = bits.Read(4);
			switch (mode)
			{
				case 0:
					return true;

				case 1:
					int count = bits.Read(QrEncoder.CountBits[0][group]);
					for (; count > 0; count -= 3)
					{
						int digits = Math.Min(3, count);
						int value = bits.Read((digits * 3) + 1);
						if (value >= (digits == 3 ? 1000 : digits == 2 ? 100 : 10))
						{
							return false;
						}

						for (int power = digits == 3 ? 100 : digits == 2 ? 10 : 1; power > 0; power /= 10)
						{
							text.Add((byte)('0' + ((value / power) % 10)));
						}
					}

					break;

				case 2:
					count = bits.Read(QrEncoder.CountBits[1][group]);
					bool percent = false;
					for (int i = 0; i < count; i += 2)
					{
						bool pair = i + 1 < count;
						int value = bits.Read(pair ? 11 : 6);
						if (value >= (pair ? 45 * 45 : 45))
						{
							return false;
						}

						if (pair)
						{
							AddLetter(value / 45);
						}

						AddLetter(value % 45);
					}

					if (percent)
					{
						text.Add((byte)Gs1Data.Separator);
					}

					break;

					void AddLetter(int value)
					{
						// With FNC1, a percent sign is a separator, and two are a percent sign (7.4.8.3).
						bool sign = fnc1 && QrEncoder.Alphanumeric[value] == '%';
						if (percent)
						{
							text.Add((byte)(sign ? '%' : Gs1Data.Separator));
							percent = false;
							if (sign)
							{
								return;
							}
						}

						if (sign)
						{
							percent = true;
							return;
						}

						text.Add((byte)QrEncoder.Alphanumeric[value]);
					}

				case 3:
					// One of several symbols with parts of a text: its number, the count and the parity. Each part is read alone.
					bits.Read(16);
					break;

				case 4:
					count = bits.Read(QrEncoder.CountBits[2][group]);
					if (count * 8 > bits.Left)
					{
						return false;
					}

					for (; count > 0; count--)
					{
						text.Add((byte)bits.Read(8));
					}

					break;

				case 5:
					gs1 = fnc1 = true;
					break;

				case 7:
					// 1 to 3 bytes: the ones at the start tell how many follow.
					int assignment = bits.Read(8);
					assignment = assignment < 0x80 ? assignment
						: assignment < 0xC0 ? ((assignment & 0x3F) << 8) | bits.Read(8)
						: ((assignment & 0x1F) << 16) | bits.Read(16);
					text.SetCharacterSet(assignment);
					break;

				case 8:
					count = bits.Read(version < 10 ? 8 : version < 27 ? 10 : 12);
					if (count * 13 > bits.Left)
					{
						return false;
					}

					for (; count > 0; count--)
					{
						int value = bits.Read(13);
						value = ((value / 0xC0) << 8) | (value % 0xC0);
						text.AddKanji(value + (value < 0x1F00 ? 0x8140 : 0xC140));
					}

					break;

				case 9:
					// FNC1 in the second position: an application indicator comes first.
					fnc1 = true;
					bits.Read(8);
					break;

				default:
					return false;
			}

			if (bits.Left < 0)
			{
				return false;
			}
		}

		return true;
	}

	private sealed class BitReader
	{
		private readonly byte[] data;
		private int position;

		public BitReader(byte[] data) => this.data = data;

		/// <summary>Gets the number of bits that are left: negative after reading beyond the end.</summary>
		public int Left => (this.data.Length * 8) - this.position;

		public int Read(int count)
		{
			int value = 0;
			for (; count > 0; count--, this.position++)
			{
				int index = this.position >> 3;
				value = (value << 1) | (index < this.data.Length ? (this.data[index] >> (7 - (this.position & 7))) & 1 : 0);
			}

			return value;
		}
	}
}
