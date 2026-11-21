// Copyright (c) Ice Tea Group LLC.

using System.Text;

namespace System.Drawing.Imaging.Metafiles.Wmf;

/// <summary>
/// Font support for WMF text: substitution of Windows faces by installed families, the character set to code page
/// mapping ([MS-WMF] 2.1.1.5 CharacterSet) and the Symbol encoding.
/// </summary>
internal static class WmfFonts
{
	private static readonly string[] Serif = { "Times New Roman", "Liberation Serif", "Tinos", "DejaVu Serif", "FreeSerif", "Noto Serif" };
	private static readonly string[] Sans = { "Arial", "Liberation Sans", "Arimo", "DejaVu Sans", "FreeSans", "Noto Sans" };
	private static readonly string[] Mono = { "Courier New", "Liberation Mono", "Cousine", "DejaVu Sans Mono", "FreeMono", "Noto Sans Mono" };

	// The Symbol font encoding (0x20-0xFE) to Unicode; 0 where the code is unassigned.
	private static readonly char[] SymbolMap = BuildSymbolMap();

	/// <summary>Returns the code page of a WMF character set.</summary>
	/// <param name="charSet">The CharacterSet value.</param>
	/// <returns>The Windows code page.</returns>
	public static int CodePage(int charSet) => charSet switch
	{
		77 => 10000,
		128 => 932,
		129 => 949,
		130 => 1361,
		134 => 936,
		136 => 950,
		161 => 1253,
		162 => 1254,
		163 => 1258,
		177 => 1255,
		178 => 1256,
		186 => 1257,
		204 => 1251,
		222 => 874,
		238 => 1250,
		255 => 437,
		_ => 1252,
	};

	/// <summary>Returns the encoding of a WMF character set, without registering a global provider.</summary>
	/// <param name="charSet">The CharacterSet value.</param>
	/// <returns>The encoding (Latin-1 when the code page is not available).</returns>
	public static Encoding GetEncoding(int charSet)
	{
		int codePage = CodePage(charSet);
		try
		{
			return CodePagesEncodingProvider.Instance.GetEncoding(codePage) ?? RuntimeCompat.Latin1;
		}
		catch (ArgumentException)
		{
			return RuntimeCompat.Latin1;
		}
		catch (NotSupportedException)
		{
			return RuntimeCompat.Latin1;
		}
	}

	/// <summary>Maps a byte of the Symbol font encoding to Unicode.</summary>
	/// <param name="code">The byte.</param>
	/// <returns>The character, or <c>'\0'</c> when the code is unassigned.</returns>
	public static char MapSymbol(byte code) => SymbolMap[code];

	/// <summary>Classifies a face name.</summary>
	/// <param name="face">The face name.</param>
	/// <param name="charSet">The character set.</param>
	/// <returns>The symbol kind.</returns>
	public static WmfSymbolKind GetSymbolKind(string face, int charSet)
	{
		if (face.StartsWith("Wingdings", StringComparison.OrdinalIgnoreCase)
			|| face.StartsWith("Webdings", StringComparison.OrdinalIgnoreCase)
			|| face.Equals("Marlett", StringComparison.OrdinalIgnoreCase)
			|| face.StartsWith("Zapf Dingbats", StringComparison.OrdinalIgnoreCase)
			|| face.StartsWith("ZapfDingbats", StringComparison.OrdinalIgnoreCase)
			|| face.StartsWith("MT Extra", StringComparison.OrdinalIgnoreCase))
		{
			return WmfSymbolKind.Dingbats;
		}

		// SYMBOL_CHARSET with a text face: GDI picks a symbol font, so the bytes use the Symbol encoding.
		return face.Equals("Symbol", StringComparison.OrdinalIgnoreCase) || charSet == 2 ? WmfSymbolKind.Symbol : WmfSymbolKind.None;
	}

	/// <summary>
	/// Returns the candidate family names for a face: the face itself, then installed metric-compatible or similar
	/// families chosen by name and by the PitchAndFamily byte ([MS-WMF] 2.2.2.14 PitchAndFamily).
	/// </summary>
	/// <param name="face">The face name.</param>
	/// <param name="pitchAndFamily">The PitchAndFamily byte.</param>
	/// <returns>The candidates, best first.</returns>
	public static IEnumerable<string> Candidates(string face, int pitchAndFamily)
	{
		if (face.Length > 0)
		{
			yield return face;
		}

		string[] group = Classify(face, pitchAndFamily);
		foreach (string name in group)
		{
			yield return name;
		}

		if (!ReferenceEquals(group, Sans))
		{
			foreach (string name in Sans)
			{
				yield return name;
			}
		}
	}

	private static string[] Classify(string face, int pitchAndFamily)
	{
		string f = face.ToUpperInvariant();
		if (f.Contains("COURIER") || f.Contains("MONO") || f.Contains("CONSOL") || f.Contains("FIXEDSYS") || f.Contains("TERMINAL")
			|| f.Contains("LUCIDA CONSOLE") || f is "MODERN" || f.Contains("LINE PRINTER"))
		{
			return Mono;
		}

		if (f.Contains("TIMES") || f.Contains("ROMAN") || f.Contains("TMS RMN") || (f.Contains("SERIF") && !f.Contains("SANS"))
			|| f.Contains("GEORGIA") || f.Contains("GARAMOND") || f.Contains("BOOK") || f.Contains("CENTURY") || f.Contains("CAMBRIA")
			|| f.Contains("PALATINO") || f.Contains("BOOKMAN") || f.Contains("BASKERVILLE") || f is "SYMBOL")
		{
			return f.Contains("CAMBRIA") ? new[] { "Caladea", "Liberation Serif", "DejaVu Serif" } : Serif;
		}

		if (f.Contains("CALIBRI"))
		{
			return new[] { "Carlito", "Liberation Sans", "DejaVu Sans" };
		}

		if (f.Length == 0 || !(f.Contains("ARIAL") || f.Contains("HELV") || f.Contains("SANS") || f.Contains("TAHOMA") || f.Contains("VERDANA")
			|| f.Contains("SWISS") || f.Contains("SYSTEM") || f.Contains("SEGOE")))
		{
			// Unknown face: the family bits decide (FF_ROMAN = 1, FF_MODERN = 3 in the high nibble; FIXED_PITCH = 1).
			int family = (pitchAndFamily >> 4) & 0x0F;
			if (family == 3 || (pitchAndFamily & 0x03) == 1)
			{
				return Mono;
			}

			if (family == 1)
			{
				return Serif;
			}
		}

		return Sans;
	}

	private static char[] BuildSymbolMap()
	{
		char[] map = new char[256];
		for (int c = 0x20; c < 0x7F; c++)
		{
			map[c] = (char)c;
		}

		const string Upper = "ΑΒΧΔΕΦΓΗΙϑΚΛΜΝΟΠΘΡΣΤΥςΩΞΨΖ";
		const string Lower = "αβχδεφγηιϕκλμνοπθρστυϖωξψζ";
		for (int i = 0; i < 26; i++)
		{
			map[0x41 + i] = Upper[i];
			map[0x61 + i] = Lower[i];
		}

		map[0x22] = '∀';
		map[0x24] = '∃';
		map[0x27] = '∋';
		map[0x2A] = '∗';
		map[0x2D] = '−';
		map[0x40] = '≅';
		map[0x5C] = '∴';
		map[0x5E] = '⊥';
		map[0x60] = '‾';
		map[0x7E] = '∼';
		ReadOnlySpan<(int Code, char Value)> high = new (int, char)[]
		{
			(0xA0, '€'), (0xA1, 'ϒ'), (0xA2, '′'), (0xA3, '≤'), (0xA4, '⁄'), (0xA5, '∞'), (0xA6, 'ƒ'),
			(0xA7, '♣'), (0xA8, '♦'), (0xA9, '♥'), (0xAA, '♠'), (0xAB, '↔'), (0xAC, '←'), (0xAD, '↑'),
			(0xAE, '→'), (0xAF, '↓'), (0xB0, '°'), (0xB1, '±'), (0xB2, '″'), (0xB3, '≥'), (0xB4, '×'),
			(0xB5, '∝'), (0xB6, '∂'), (0xB7, '•'), (0xB8, '÷'), (0xB9, '≠'), (0xBA, '≡'), (0xBB, '≈'),
			(0xBC, '…'), (0xBD, '⏐'), (0xBE, '⎯'), (0xBF, '↵'), (0xC0, 'ℵ'), (0xC1, 'ℑ'), (0xC2, 'ℜ'),
			(0xC3, '℘'), (0xC4, '⊗'), (0xC5, '⊕'), (0xC6, '∅'), (0xC7, '∩'), (0xC8, '∪'), (0xC9, '⊃'),
			(0xCA, '⊇'), (0xCB, '⊄'), (0xCC, '⊂'), (0xCD, '⊆'), (0xCE, '∈'), (0xCF, '∉'), (0xD0, '∠'),
			(0xD1, '∇'), (0xD2, '®'), (0xD3, '©'), (0xD4, '™'), (0xD5, '∏'), (0xD6, '√'), (0xD7, '⋅'),
			(0xD8, '¬'), (0xD9, '∧'), (0xDA, '∨'), (0xDB, '⇔'), (0xDC, '⇐'), (0xDD, '⇑'), (0xDE, '⇒'),
			(0xDF, '⇓'), (0xE0, '◊'), (0xE1, '〈'), (0xE2, '®'), (0xE3, '©'), (0xE4, '™'), (0xE5, '∑'),
			(0xF1, '〉'), (0xF2, '∫'), (0xF3, '⌠'), (0xF5, '⌡'),
		};
		foreach ((int code, char value) in high)
		{
			map[code] = value;
		}

		return map;
	}
}
