// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;

namespace System.Drawing.Barcodes;

/// <summary>
/// Makes the linear codes: Code 128, Code 39, EAN and UPC, Interleaved 2 of 5 and Codabar.
/// </summary>
internal static class LinearEncoder
{
	/// <summary>The widths of the bars and spaces of the Code 128 characters (ISO/IEC 15417, table 1). The last is the stop.</summary>
	internal const string Code128Widths =
		"212222222122222221121223121322131222122213122312132212221213221312231212112232122132122231113222123122123221223211221132" +
		"221231213212223112312131311222321122321221312212322112322211212123212321232121111323131123131321112313132113132311211313" +
		"231113231311112133112331132131113123113321133121313121211331231131213113213311213131311123311321331121312113312311332111" +
		"314111221411431111111224111422121124121421141122141221112214112412122114122411142112142211241211221114413111241112134111" +
		"111242121142121241114212124112124211411212421112421211212141214121412121111143111341131141114113114311411113411311113141" +
		"114131311141411131211412211214211232233111";

	/// <summary>The characters of Code 39, in the order of their values.</summary>
	internal const string Code39Characters = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-. $/+%*";

	/// <summary>The characters of Codabar.</summary>
	internal const string CodabarCharacters = "0123456789-$:/.+ABCD";

	/// <summary>The three wide elements of nine of each character (ISO/IEC 16388, table 1), as bits, the first one the highest.</summary>
	internal static readonly short[] Code39Patterns =
	{
		0x034, 0x121, 0x061, 0x160, 0x031, 0x130, 0x070, 0x025, 0x124, 0x064, 0x109, 0x049, 0x148, 0x019, 0x118, 0x058, 0x00D, 0x10C, 0x04C, 0x01C, 0x103, 0x043,
		0x142, 0x013, 0x112, 0x052, 0x007, 0x106, 0x046, 0x016, 0x181, 0x0C1, 0x1C0, 0x091, 0x190, 0x0D0, 0x085, 0x184, 0x0C4, 0x0A8, 0x0A2, 0x08A, 0x02A, 0x094,
	};

	/// <summary>The wide elements of seven of each character, likewise.</summary>
	internal static readonly byte[] CodabarPatterns =
	{
		0x03, 0x06, 0x09, 0x60, 0x12, 0x42, 0x21, 0x24, 0x30, 0x48, 0x0C, 0x18, 0x45, 0x51, 0x54, 0x15, 0x1A, 0x29, 0x0B, 0x0E,
	};

	/// <summary>The two wide elements of five of the digits (ISO/IEC 16390, table 1).</summary>
	internal static readonly byte[] InterleavedPatterns = { 0x06, 0x11, 0x09, 0x18, 0x05, 0x14, 0x0C, 0x03, 0x12, 0x0A };

	/// <summary>The modules of the digits of EAN and UPC (ISO/IEC 15420, table 1), number set A.</summary>
	internal static readonly byte[] EanPatterns = { 0x0D, 0x19, 0x13, 0x3D, 0x23, 0x31, 0x2F, 0x3B, 0x37, 0x0B };

	/// <summary>Which of the digits 2 to 7 of an EAN-13 are of number set B (table 3), for each first digit.</summary>
	internal static readonly byte[] EanParity = { 0x00, 0x0B, 0x0D, 0x0E, 0x13, 0x19, 0x1C, 0x15, 0x16, 0x1A };

	/// <summary>Encodes Code 128.</summary>
	/// <param name="text">ASCII text; for GS1 data with <see cref="Gs1Data.Separator"/> for FNC1.</param>
	/// <param name="gs1">Whether the data are GS1 element strings.</param>
	/// <returns>The symbol.</returns>
	public static BarcodeSymbol EncodeCode128(string text, bool gs1)
	{
		List<int> characters = DivideCode128(text, gs1);
		int check = characters[0];
		for (int i = 1; i < characters.Count; i++)
		{
			check += characters[i] * i;
		}

		characters.Add(check % 103);
		characters.Add(106);

		ModuleWriter modules = new();
		foreach (int character in characters)
		{
			for (int i = 0; i < 6; i++)
			{
				modules.Add(i % 2 == 0, Code128Widths[(character * 6) + i] - '0');
			}
		}

		modules.Add(true, 2);
		return modules.ToSymbol();
	}

	/// <summary>Encodes Code 39.</summary>
	/// <param name="text">The text, with a check character already.</param>
	/// <returns>The symbol.</returns>
	public static BarcodeSymbol EncodeCode39(string text)
	{
		ModuleWriter modules = new();
		string all = "*" + text + "*";
		for (int i = 0; i < all.Length; i++)
		{
			if (i > 0)
			{
				modules.Add(false, 1);
			}

			AddWideAndNarrow(modules, Code39Patterns[Code39Characters.IndexOf(all[i])], 9);
		}

		return modules.ToSymbol();
	}

	/// <summary>Returns the value of a Code 39 character, or -1.</summary>
	/// <param name="character">The character.</param>
	/// <returns>The value, 0 to 42.</returns>
	public static int Code39Value(char character) => character == '*' ? -1 : Code39Characters.IndexOf(character);

	/// <summary>Returns the modulo 43 check character of Code 39 (annex A.1).</summary>
	/// <param name="text">The text.</param>
	/// <returns>The character.</returns>
	public static char Code39Check(string text)
	{
		int sum = 0;
		foreach (char c in text)
		{
			sum += Code39Value(c);
		}

		return Code39Characters[sum % 43];
	}

	/// <summary>Encodes Codabar.</summary>
	/// <param name="text">The text with its start and stop characters.</param>
	/// <returns>The symbol.</returns>
	public static BarcodeSymbol EncodeCodabar(string text)
	{
		ModuleWriter modules = new();
		for (int i = 0; i < text.Length; i++)
		{
			int value = CodabarCharacters.IndexOf(text[i]);
			bool end = i == 0 || i == text.Length - 1;
			if (value < 0 || value >= 16 != end || text.Length < 3)
			{
				throw new ArgumentException($"Codabar has digits and -$:/.+ between a start and a stop character from A to D, not '{text}'.", nameof(text));
			}

			if (i > 0)
			{
				modules.Add(false, 1);
			}

			AddWideAndNarrow(modules, CodabarPatterns[value], 7);
		}

		return modules.ToSymbol();
	}

	/// <summary>Encodes Interleaved 2 of 5.</summary>
	/// <param name="digits">An even number of digits.</param>
	/// <returns>The symbol.</returns>
	public static BarcodeSymbol EncodeInterleaved(string digits)
	{
		ModuleWriter modules = new();
		AddWideAndNarrow(modules, 0, 4);
		for (int i = 0; i < digits.Length; i += 2)
		{
			int bars = InterleavedPatterns[digits[i] - '0'];
			int spaces = InterleavedPatterns[digits[i + 1] - '0'];
			for (int bit = 4; bit >= 0; bit--)
			{
				modules.Add(true, ((bars >> bit) & 1) != 0 ? 3 : 1);
				modules.Add(false, ((spaces >> bit) & 1) != 0 ? 3 : 1);
			}
		}

		AddWideAndNarrow(modules, 4, 3);
		return modules.ToSymbol();
	}

	/// <summary>Encodes EAN-13, and UPC-A as an EAN-13 that starts with 0.</summary>
	/// <param name="digits">13 digits.</param>
	/// <returns>The symbol: 95 modules.</returns>
	public static BarcodeSymbol EncodeEan13(string digits)
	{
		ModuleWriter modules = new();
		int parity = EanParity[digits[0] - '0'];
		modules.AddBits(5, 3);
		for (int i = 1; i <= 6; i++)
		{
			AddEanDigit(modules, digits[i], ((parity >> (6 - i)) & 1) != 0 ? 'B' : 'A');
		}

		modules.AddBits(10, 5);
		for (int i = 7; i <= 12; i++)
		{
			AddEanDigit(modules, digits[i], 'C');
		}

		modules.AddBits(5, 3);
		return modules.ToSymbol();
	}

	/// <summary>Encodes EAN-8.</summary>
	/// <param name="digits">8 digits.</param>
	/// <returns>The symbol: 67 modules.</returns>
	public static BarcodeSymbol EncodeEan8(string digits)
	{
		ModuleWriter modules = new();
		modules.AddBits(5, 3);
		for (int i = 0; i < 8; i++)
		{
			if (i == 4)
			{
				modules.AddBits(10, 5);
			}

			AddEanDigit(modules, digits[i], i < 4 ? 'A' : 'C');
		}

		modules.AddBits(5, 3);
		return modules.ToSymbol();
	}

	/// <summary>Encodes UPC-E.</summary>
	/// <param name="digits">The number system, 6 digits and the check digit.</param>
	/// <returns>The symbol: 51 modules.</returns>
	public static BarcodeSymbol EncodeUpcE(string digits)
	{
		int parity = GetUpcEParity(digits[0], digits[7]);
		ModuleWriter modules = new();
		modules.AddBits(5, 3);
		for (int i = 1; i <= 6; i++)
		{
			AddEanDigit(modules, digits[i], ((parity >> (6 - i)) & 1) != 0 ? 'B' : 'A');
		}

		modules.AddBits(0x15, 6);
		return modules.ToSymbol();
	}

	/// <summary>Returns which of the six digits of a UPC-E are of number set B, as bits, the first one the highest.</summary>
	/// <param name="system">The number system, 0 or 1.</param>
	/// <param name="check">The check digit.</param>
	/// <returns>The bits.</returns>
	public static int GetUpcEParity(char system, char check)
	{
		// The number sets tell the check digit (table 4). For the number system 1 they are those that tell the first digit of an
		// EAN-13, but for 0, and for the number system 0 A and B change places.
		int parity = check == '0' ? 0x07 : EanParity[check - '0'];
		return parity ^ (system == '0' ? 0x3F : 0);
	}

	/// <summary>Returns the UPC-A number, without its check digit, of a UPC-E number (section 4.3.4).</summary>
	/// <param name="digits">The number system and 6 digits.</param>
	/// <returns>11 digits.</returns>
	public static string ExpandUpcE(string digits)
	{
		string body = digits.Substring(1);
		return digits[0] + body[5] switch
		{
			<= '2' => body.Substring(0, 2) + body[5] + "0000" + body.Substring(2, 3),
			'3' => body.Substring(0, 3) + "00000" + body.Substring(3, 2),
			'4' => body.Substring(0, 4) + "00000" + body[4],
			_ => body.Substring(0, 5) + "0000" + body[5],
		};
	}

	private static void AddEanDigit(ModuleWriter modules, char digit, char set)
	{
		// Set C is A with dark and light exchanged, and B is C backwards.
		int pattern = EanPatterns[digit - '0'];
		if (set != 'A')
		{
			pattern ^= 0x7F;
		}

		if (set == 'B')
		{
			int reversed = 0;
			for (int i = 0; i < 7; i++)
			{
				reversed |= ((pattern >> i) & 1) << (6 - i);
			}

			pattern = reversed;
		}

		modules.AddBits(pattern, 7);
	}

	private static void AddWideAndNarrow(ModuleWriter modules, int wide, int count)
	{
		for (int i = 0; i < count; i++)
		{
			modules.Add(i % 2 == 0, ((wide >> (count - 1 - i)) & 1) != 0 ? 3 : 1);
		}
	}

	/// <summary>Finds the fewest characters for a text, with the start character, by dynamic programming from the end.</summary>
	private static List<int> DivideCode128(string text, bool gs1)
	{
		const int Never = int.MaxValue / 2;
		int count = text.Length;
		int[,] cost = new int[count + 1, 3];       // the characters from here on, when code set A, B or C is active
		int[,] choice = new int[count + 1, 3];     // the code set of the next character; 3 for one character of the other set
		for (int i = count - 1; i >= 0; i--)
		{
			int[] direct = { Never, Never, Never };
			bool separator = gs1 && text[i] == Gs1Data.Separator;
			if (separator || text[i] < 96)
			{
				direct[0] = 1 + cost[i + 1, 0];
			}

			if (separator || text[i] >= 32)
			{
				direct[1] = 1 + cost[i + 1, 1];
			}

			if (separator)
			{
				direct[2] = 1 + cost[i + 1, 2];
			}
			else if (i + 1 < count && text[i] is >= '0' and <= '9' && text[i + 1] is >= '0' and <= '9')
			{
				direct[2] = 1 + cost[i + 2, 2];
			}

			for (int set = 0; set < 3; set++)
			{
				cost[i, set] = direct[set];
				choice[i, set] = set;
				for (int other = 0; other < 3; other++)
				{
					if (direct[other] + 1 < cost[i, set])
					{
						cost[i, set] = direct[other] + 1;
						choice[i, set] = other;
					}
				}

				if (set < 2 && direct[1 - set] < Never && cost[i + 1, set] + 2 < cost[i, set])
				{
					cost[i, set] = cost[i + 1, set] + 2;
					choice[i, set] = 3;
				}
			}
		}

		// Set B at first when there is a choice, then C, then A.
		int active = 1;
		foreach (int set in new[] { 2, 0 })
		{
			if (cost[0, set] < cost[0, active])
			{
				active = set;
			}
		}

		List<int> characters = new() { 103 + active };
		if (gs1)
		{
			characters.Add(102);
		}

		for (int i = 0; i < count;)
		{
			int next = choice[i, active];
			int set = next == 3 ? 1 - active : next;
			if (next == 3)
			{
				characters.Add(98);
			}
			else if (next != active)
			{
				characters.Add(101 - next);
				active = next;
			}

			if (gs1 && text[i] == Gs1Data.Separator)
			{
				characters.Add(102);
				i++;
			}
			else if (set == 2)
			{
				characters.Add(((text[i] - '0') * 10) + text[i + 1] - '0');
				i += 2;
			}
			else
			{
				characters.Add(text[i] < 32 ? text[i] + 64 : text[i] - 32);
				i++;
			}
		}

		return characters;
	}

	/// <summary>Collects the modules of a linear code.</summary>
	private sealed class ModuleWriter
	{
		private readonly List<bool> modules = new();

		public void Add(bool dark, int count)
		{
			for (int i = 0; i < count; i++)
			{
				this.modules.Add(dark);
			}
		}

		public void AddBits(int value, int count)
		{
			for (int i = count - 1; i >= 0; i--)
			{
				this.modules.Add(((value >> i) & 1) != 0);
			}
		}

		public BarcodeSymbol ToSymbol() => new(this.modules.Count, 1, this.modules.ToArray());
	}
}
