// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Tiff;

/// <summary>
/// The modified Huffman run-length codes of ITU-T T.4 (tables 2 and 3: terminating and make-up codes, and the extended
/// make-up codes shared by both colours) and the two-dimensional mode codes of T.4 table 4 / T.6 table 1, plus the
/// decoding tables built from them.
/// </summary>
internal static class TiffFaxCodes
{
	/// <summary>The number of bits looked at to decode one run-length code (the longest code has 13 bits).</summary>
	public const int RunPeekBits = 13;

	/// <summary>The number of bits looked at to decode one mode code (the longest has 7 bits).</summary>
	public const int ModePeekBits = 7;

	/// <summary>The run value of an EOL entry in the run tables.</summary>
	public const int EolRun = 4095;

	/// <summary>Pass mode.</summary>
	public const int ModePass = 1;

	/// <summary>Horizontal mode.</summary>
	public const int ModeHorizontal = 2;

	/// <summary>Vertical mode, a1 = b1 (VR1..VR3 are 4..6, VL1..VL3 are 2..0 when offset by 3).</summary>
	public const int ModeVertical0 = 6;

	/// <summary>The extension code (uncompressed mode).</summary>
	public const int ModeExtension = 10;

	/// <summary>White terminating codes, run lengths 0-63.</summary>
	public static readonly string[] WhiteTerminating =
	{
		"00110101", "000111", "0111", "1000", "1011", "1100", "1110", "1111",
		"10011", "10100", "00111", "01000", "001000", "000011", "110100", "110101",
		"101010", "101011", "0100111", "0001100", "0001000", "0010111", "0000011", "0000100",
		"0101000", "0101011", "0010011", "0100100", "0011000", "00000010", "00000011", "00011010",
		"00011011", "00010010", "00010011", "00010100", "00010101", "00010110", "00010111", "00101000",
		"00101001", "00101010", "00101011", "00101100", "00101101", "00000100", "00000101", "00001010",
		"00001011", "01010010", "01010011", "01010100", "01010101", "00100100", "00100101", "01011000",
		"01011001", "01011010", "01011011", "01001010", "01001011", "00110010", "00110011", "00110100",
	};

	/// <summary>Black terminating codes, run lengths 0-63.</summary>
	public static readonly string[] BlackTerminating =
	{
		"0000110111", "010", "11", "10", "011", "0011", "0010", "00011",
		"000101", "000100", "0000100", "0000101", "0000111", "00000100", "00000111", "000011000",
		"0000010111", "0000011000", "0000001000", "00001100111", "00001101000", "00001101100", "00000110111", "00000101000",
		"00000010111", "00000011000", "000011001010", "000011001011", "000011001100", "000011001101", "000001101000", "000001101001",
		"000001101010", "000001101011", "000011010010", "000011010011", "000011010100", "000011010101", "000011010110", "000011010111",
		"000001101100", "000001101101", "000011011010", "000011011011", "000001010100", "000001010101", "000001010110", "000001010111",
		"000001100100", "000001100101", "000001010010", "000001010011", "000000100100", "000000110111", "000000111000", "000000100111",
		"000000101000", "000001011000", "000001011001", "000000101011", "000000101100", "000001011010", "000001100110", "000001100111",
	};

	/// <summary>White make-up codes, run lengths 64, 128, ..., 1728.</summary>
	public static readonly string[] WhiteMakeup =
	{
		"11011", "10010", "010111", "0110111", "00110110", "00110111", "01100100", "01100101",
		"01101000", "01100111", "011001100", "011001101", "011010010", "011010011", "011010100", "011010101",
		"011010110", "011010111", "011011000", "011011001", "011011010", "011011011", "010011000", "010011001",
		"010011010", "011000", "010011011",
	};

	/// <summary>Black make-up codes, run lengths 64, 128, ..., 1728.</summary>
	public static readonly string[] BlackMakeup =
	{
		"0000001111", "000011001000", "000011001001", "000001011011", "000000110011", "000000110100", "000000110101", "0000001101100",
		"0000001101101", "0000001001010", "0000001001011", "0000001001100", "0000001001101", "0000001110010", "0000001110011", "0000001110100",
		"0000001110101", "0000001110110", "0000001110111", "0000001010010", "0000001010011", "0000001010100", "0000001010101", "0000001011010",
		"0000001011011", "0000001100100", "0000001100101",
	};

	/// <summary>Extended make-up codes for both colours, run lengths 1792, 1856, ..., 2560.</summary>
	public static readonly string[] ExtendedMakeup =
	{
		"00000001000", "00000001100", "00000001101", "000000010010", "000000010011", "000000010100", "000000010101",
		"000000010110", "000000010111", "000000011100", "000000011101", "000000011110", "000000011111",
	};

	/// <summary>The run-length codes of each colour as (run, code bits, length), white first.</summary>
	private static readonly (int Code, int Length)[][] EncodeTerminating = { Parse(WhiteTerminating), Parse(BlackTerminating) };

	private static readonly (int Code, int Length)[][] EncodeMakeup = { Parse(WhiteMakeup), Parse(BlackMakeup) };

	private static readonly (int Code, int Length)[] EncodeExtended = Parse(ExtendedMakeup);

	/// <summary>Gets the decoding tables of each colour: <see cref="RunPeekBits"/>-bit index → (run &lt;&lt; 4) | length, 0 when invalid.</summary>
	public static readonly int[][] RunTables = { BuildRunTable(0), BuildRunTable(1) };

	/// <summary>Gets the mode decoding table: <see cref="ModePeekBits"/>-bit index → (mode &lt;&lt; 4) | length, 0 when invalid.</summary>
	public static readonly byte[] ModeTable = BuildModeTable();

	/// <summary>Gets the terminating code for a run of 0-63 pixels.</summary>
	/// <param name="colour">0 white, 1 black.</param>
	/// <param name="run">The run length (0-63).</param>
	/// <returns>The code and its length.</returns>
	public static (int Code, int Length) Terminating(int colour, int run) => EncodeTerminating[colour][run];

	/// <summary>Gets the make-up code for a multiple of 64 from 64 to 2560.</summary>
	/// <param name="colour">0 white, 1 black.</param>
	/// <param name="run">The run length (a multiple of 64, 64-2560).</param>
	/// <returns>The code and its length.</returns>
	public static (int Code, int Length) Makeup(int colour, int run) =>
		run <= 1728 ? EncodeMakeup[colour][(run / 64) - 1] : EncodeExtended[(run - 1792) / 64];

	private static (int Code, int Length)[] Parse(string[] codes)
	{
		var result = new (int, int)[codes.Length];
		for (int i = 0; i < codes.Length; i++)
		{
			result[i] = (Convert.ToInt32(codes[i], 2), codes[i].Length);
		}

		return result;
	}

	private static int[] BuildRunTable(int colour)
	{
		int[] table = new int[1 << RunPeekBits];
		void Add(string code, int run)
		{
			int length = code.Length;
			int first = Convert.ToInt32(code, 2) << (RunPeekBits - length);
			int count = 1 << (RunPeekBits - length);
			for (int i = 0; i < count; i++)
			{
				table[first + i] = (run << 4) | length;
			}
		}

		string[] terminating = colour == 0 ? WhiteTerminating : BlackTerminating;
		string[] makeup = colour == 0 ? WhiteMakeup : BlackMakeup;
		for (int i = 0; i < terminating.Length; i++)
		{
			Add(terminating[i], i);
		}

		for (int i = 0; i < makeup.Length; i++)
		{
			Add(makeup[i], (i + 1) * 64);
		}

		for (int i = 0; i < ExtendedMakeup.Length; i++)
		{
			Add(ExtendedMakeup[i], 1792 + (i * 64));
		}

		Add("000000000001", EolRun);
		return table;
	}

	private static byte[] BuildModeTable()
	{
		byte[] table = new byte[1 << ModePeekBits];
		void Add(string code, int mode)
		{
			int length = code.Length;
			int first = Convert.ToInt32(code, 2) << (ModePeekBits - length);
			int count = 1 << (ModePeekBits - length);
			for (int i = 0; i < count; i++)
			{
				table[first + i] = (byte)((mode << 4) | length);
			}
		}

		Add("0001", ModePass);
		Add("001", ModeHorizontal);
		Add("1", ModeVertical0);
		Add("011", ModeVertical0 + 1);
		Add("000011", ModeVertical0 + 2);
		Add("0000011", ModeVertical0 + 3);
		Add("010", ModeVertical0 - 1);
		Add("000010", ModeVertical0 - 2);
		Add("0000010", ModeVertical0 - 3);
		Add("0000001", ModeExtension);
		return table;
	}
}
