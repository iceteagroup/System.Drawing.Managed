// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging.Metafiles.Wmf;

/// <summary>
/// The GDI raster operations: binary ROP2 codes ([MS-WMF] 2.1.1.4 BinaryRasterOperation) and ternary ROP codes
/// (2.1.1.31 TernaryRasterOperation). Both are truth tables: bit <c>i</c> of the table is the result for the input
/// combination <c>i</c> (pattern = 4, source = 2, destination = 1 for ternary ROPs; pen = 2, destination = 1 for ROP2),
/// applied to each bit of the 24-bit RGB values. All 16 binary and 256 ternary operations are exact.
/// </summary>
internal static class WmfRasterOps
{
	/// <summary>R2_BLACK.</summary>
	public const int R2Black = 1;

	/// <summary>R2_NOTCOPYPEN.</summary>
	public const int R2NotCopyPen = 4;

	/// <summary>R2_NOT.</summary>
	public const int R2Not = 6;

	/// <summary>R2_XORPEN.</summary>
	public const int R2XorPen = 7;

	/// <summary>R2_NOP.</summary>
	public const int R2Nop = 11;

	/// <summary>R2_COPYPEN, the default.</summary>
	public const int R2CopyPen = 13;

	/// <summary>R2_WHITE.</summary>
	public const int R2White = 16;

	/// <summary>The ternary index of SRCCOPY (0x00CC0020).</summary>
	public const int SrcCopy = 0xCC;

	/// <summary>The ternary index of PATCOPY (0x00F00021).</summary>
	public const int PatCopy = 0xF0;

	/// <summary>The ternary index of BLACKNESS (0x00000042).</summary>
	public const int Blackness = 0x00;

	/// <summary>The ternary index of WHITENESS (0x00FF0062).</summary>
	public const int Whiteness = 0xFF;

	/// <summary>The ternary index of DSTINVERT (0x00550009).</summary>
	public const int DstInvert = 0x55;

	/// <summary>The ternary index that leaves the destination unchanged (0x00AA0029).</summary>
	public const int Nop = 0xAA;

	/// <summary>Gets the ternary truth table (bits 16-23) of a 32-bit ternary raster operation.</summary>
	/// <param name="rop">The 32-bit operation.</param>
	/// <returns>The truth table.</returns>
	public static int TernaryIndex(uint rop) => (int)((rop >> 16) & 0xFF);

	/// <summary>Returns whether a ternary operation depends on the source.</summary>
	/// <param name="rop">The truth table.</param>
	/// <returns><c>true</c> when the result depends on the source.</returns>
	public static bool UsesSource(int rop) => ((rop >> 2) & 0x33) != (rop & 0x33);

	/// <summary>Returns whether a ternary operation depends on the pattern (the brush).</summary>
	/// <param name="rop">The truth table.</param>
	/// <returns><c>true</c> when the result depends on the pattern.</returns>
	public static bool UsesPattern(int rop) => ((rop >> 4) & 0x0F) != (rop & 0x0F);

	/// <summary>Returns whether a ternary operation depends on the destination.</summary>
	/// <param name="rop">The truth table.</param>
	/// <returns><c>true</c> when the result depends on the destination.</returns>
	public static bool UsesDestination(int rop) => ((rop >> 1) & 0x55) != (rop & 0x55);

	/// <summary>Returns whether a binary operation depends on the destination.</summary>
	/// <param name="rop2">The ROP2 code (1-16).</param>
	/// <returns><c>true</c> when the result depends on the destination.</returns>
	public static bool Rop2UsesDestination(int rop2)
	{
		int table = (rop2 - 1) & 0x0F;
		return ((table >> 1) & 0x05) != (table & 0x05);
	}

	/// <summary>Applies a ternary operation to RGB values (the alpha byte of the result is 0).</summary>
	/// <param name="rop">The truth table.</param>
	/// <param name="p">The pattern.</param>
	/// <param name="s">The source.</param>
	/// <param name="d">The destination.</param>
	/// <returns>The result.</returns>
	public static int Ternary(int rop, int p, int s, int d)
	{
		int result = rop switch
		{
			0x00 => 0,
			0xFF => -1,
			0xCC => s,
			0x88 => s & d,
			0xEE => s | d,
			0x66 => s ^ d,
			0x44 => s & ~d,
			0x33 => ~s,
			0x11 => ~(s | d),
			0xBB => ~s | d,
			0x22 => ~s & d,
			0x99 => ~(s ^ d),
			0xC0 => p & s,
			0xF0 => p,
			0x5A => p ^ d,
			0x55 => ~d,
			0xAA => d,
			_ => Generic(rop, p, s, d),
		};

		return result & 0xFFFFFF;

		static int Generic(int rop, int p, int s, int d)
		{
			int r = 0;
			for (int i = 0; i < 8; i++)
			{
				if (((rop >> i) & 1) != 0)
				{
					r |= ((i & 4) != 0 ? p : ~p) & ((i & 2) != 0 ? s : ~s) & ((i & 1) != 0 ? d : ~d);
				}
			}

			return r;
		}
	}

	/// <summary>Applies a binary (ROP2) operation to RGB values (the alpha byte of the result is 0).</summary>
	/// <param name="rop2">The ROP2 code (1-16).</param>
	/// <param name="p">The pen or brush colour.</param>
	/// <param name="d">The destination.</param>
	/// <returns>The result.</returns>
	public static int Binary(int rop2, int p, int d)
	{
		int table = (rop2 - 1) & 0x0F;
		int r = 0;
		for (int i = 0; i < 4; i++)
		{
			if (((table >> i) & 1) != 0)
			{
				r |= ((i & 2) != 0 ? p : ~p) & ((i & 1) != 0 ? d : ~d);
			}
		}

		return r & 0xFFFFFF;
	}
}
