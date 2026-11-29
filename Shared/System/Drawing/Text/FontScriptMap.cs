// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Text;

/// <summary>
/// A mapping of script classes to a list of font family names that are suitable for rendering text in those scripts.
/// Windows font families sourced from
/// <see href="https://chromium.googlesource.com/chromium/blink/%2B/refs/heads/main/Source/platform/fonts/win/FontFallbackWin.cpp"/>
/// with additional fonts added for other platforms.
/// </summary>
public static class FontScriptMap
{
	private static readonly string[] GenericSans =
	{
		"Segoe UI", "SF Pro Text", "Helvetica Neue", "Roboto",
		"Cantarell", "Ubuntu", "Noto Sans", "DejaVu Sans", "Times New Roman"
	};

	/// <summary>
	/// Fonts with a wide Unicode coverage, tried after the fonts for the scripts in the text, so that a
	/// character is drawn with an installed font that has it rather than as a missing-glyph box.
	/// Ordered from the most common Windows and macOS fonts to Linux fonts and the last-resort Unifont.
	/// </summary>
	/// <remarks>
	/// The Linux fonts with Latin and symbol coverage (Noto Sans, DejaVu Sans, Noto Sans Symbols and Symbols2, FreeSans,
	/// FreeSerif) come before the CJK collections and the last-resort fonts (Droid Sans Fallback, Unifont): those map
	/// many symbols too (arrows, geometric shapes, check marks), and a symbol drawn with them loaded a 19 MB collection
	/// where a font of a few hundred kilobytes has it. Han, Kana and Hangul take the CJK fonts from their script lists
	/// (<see cref="Map"/>) before this list.
	/// </remarks>
	internal static readonly string[] LastResort =
	{
		"Segoe UI", "Arial", "Tahoma", "Segoe UI Symbol", "Segoe UI Emoji", "Microsoft YaHei", "SimSun",
		"Malgun Gothic", "Yu Gothic", "Nirmala UI", "Ebrima", "Arial Unicode MS",
		"Helvetica Neue", "PingFang SC", "Hiragino Sans", "Apple SD Gothic Neo", "Apple Symbols",
		"Noto Sans", "DejaVu Sans", "Noto Sans Symbols", "Noto Sans Symbols2", "FreeSans", "FreeSerif",
		"Noto Sans CJK SC", "Noto Sans CJK JP", "WenQuanYi Zen Hei", "WenQuanYi Micro Hei", "Droid Sans Fallback",
		"Unifont", "Unifont Upper"
	};

	/// <summary>
	/// The fonts Chromium on Windows falls back to for each script (DirectWrite's system fallback as Chromium 153 uses it
	/// on Windows Server 2025, from the fonts it reported per text: Wisej QA #3106 probe), tried first by the CSS layout
	/// with the Windows platform.
	/// </summary>
	private static readonly Dictionary<ScriptClass, string[]> ChromiumWindows = new()
	{
		[ScriptClass.Georgian] = new[] { "Sylfaen" },
		[ScriptClass.Thai] = new[] { "Tahoma", "Leelawadee UI" },
		[ScriptClass.Lao] = new[] { "Leelawadee UI" },
		[ScriptClass.Khmer] = new[] { "Leelawadee UI" },
		[ScriptClass.Devanagari] = new[] { "Nirmala UI" },
		[ScriptClass.Bengali] = new[] { "Nirmala UI" },
		[ScriptClass.Gurmukhi] = new[] { "Nirmala UI" },
		[ScriptClass.Gujarati] = new[] { "Nirmala UI" },
		[ScriptClass.Oriya] = new[] { "Nirmala UI" },
		[ScriptClass.Tamil] = new[] { "Nirmala UI" },
		[ScriptClass.Telugu] = new[] { "Nirmala UI" },
		[ScriptClass.Kannada] = new[] { "Nirmala UI" },
		[ScriptClass.Malayalam] = new[] { "Nirmala UI" },
		[ScriptClass.Sinhala] = new[] { "Nirmala UI" },
		[ScriptClass.Myanmar] = new[] { "Myanmar Text" },
		[ScriptClass.Ethiopic] = new[] { "Ebrima" },
		[ScriptClass.Nko] = new[] { "Ebrima" },
		[ScriptClass.Cherokee] = new[] { "Gadugi" },
		[ScriptClass.CanadianAboriginal] = new[] { "Gadugi" },
		[ScriptClass.Mongolian] = new[] { "Mongolian Baiti" },
		[ScriptClass.Tibetan] = new[] { "Microsoft Himalaya" },
		[ScriptClass.Syriac] = new[] { "Segoe UI Historic" },
		[ScriptClass.Thaana] = new[] { "MV Boli" },
		[ScriptClass.Javanese] = new[] { "Javanese Text" },
		[ScriptClass.Han] = new[] { "Microsoft YaHei", "Yu Gothic", "Malgun Gothic" },
		[ScriptClass.Hiragana] = new[] { "Yu Gothic", "Microsoft YaHei" },
		[ScriptClass.Katakana] = new[] { "Yu Gothic", "Microsoft YaHei" },
		[ScriptClass.KatakanaOrHiragana] = new[] { "Yu Gothic", "Microsoft YaHei" },
		[ScriptClass.Hangul] = new[] { "Malgun Gothic" },
		[ScriptClass.Braille] = new[] { "Segoe UI Symbol" },
		[ScriptClass.Gothic] = new[] { "Segoe UI Historic" },
	};

	// The fonts Chromium on Windows takes for common characters, by kind (GetChromiumWindowsCommonKind): 1 CJK symbols,
	// 2 superscripts, 3 arrows and math, 4 other symbols, 5 supplementary ideographs (Wisej QA #3111: U+20000 U+2A6D6
	// U+20BB7 are 36 px at 12 px, SimSun-ExtB, after Segoe UI and SimSun, without growing a SimSun line), 6 C0 control
	// characters (Gulim: 6 px each at 12 px), 7 C1 control characters (PMingLiU), 8 the replacement character (Tahoma,
	// after Consolas). Chromium 153, Windows Server 2025.
	private static readonly string[][] ChromiumWindowsCommon =
	[
		[],
		["Microsoft YaHei", "Yu Gothic", "Malgun Gothic"],
		["Times New Roman", "Cambria Math"],
		["Cambria Math", "Segoe UI Symbol"],
		["Segoe UI Symbol", "Segoe UI"],
		["SimSun-ExtB", "SimSun-ExtG", "MingLiU-ExtB"],
		["Gulim"],
		["PMingLiU"],
		["Tahoma"],
	];

	/// <summary>
	/// The color emoji fonts of Windows, macOS and Linux, which the CSS text layout tries first for emoji presentation
	/// sequences the font of the text does not have (as the browser's font fallback does).
	/// </summary>
	internal static readonly string[] Emoji =
	{
		"Segoe UI Emoji", "Apple Color Emoji", "Noto Color Emoji", "Twemoji", "Twitter Color Emoji", "JoyPixels",
		"EmojiOne Color"
	};

	/// <summary>
	/// A dictionary mapping each script class to a list of fallback fonts.
	/// The fonts are ordered by preference, with the most suitable font for the script listed first.
	/// </summary>
	/// <remarks>
	/// Configure the map at application startup, before any text is drawn or measured. Once configured it may be
	/// read by any number of threads at the same time; changing it (or an array stored in it) while other threads
	/// draw, measure or add text to a path is not supported. Arrays stored in the map are used as given;
	/// <see cref="GetFallbackList"/> returns copies.
	/// </remarks>
	public static readonly Dictionary<ScriptClass, string[]> Map = new()
	{
		[ScriptClass.Thaana] = new[] { "Mv Boli" },
		[ScriptClass.Mongolian] = new[] { "Mongolian Balti" },
		[ScriptClass.Malayalam] = new[] { "AnjaliOldLipi", "Lohit Malayalam", "Kartika", "Rachana", "Nirmala UI" },
		[ScriptClass.Khmer] = new[] { "Leelawadee UI", "Khmer OS", "MoolBoran", "DaunPenh", "Code2000" },
		[ScriptClass.Ethiopic] = new[] { "Nyala", "Abyssinica SIL", "Ethiopia Jiret", "Visual Geez Unicode", "GF Zemen Unicode", "Ebrima", "Noto Sans Ethiopic" },
		[ScriptClass.Oriya] = new[] { "Kalinga", "Ori1Uni", "Lohit Oriya", "Nirmala UI", "Noto Sans Oriya" },
		[ScriptClass.Lao] = new[] { "Leelawadee UI", "DokChampa", "Saysettha OT", "Phetsarath OT", "Code2000", "Noto Sans Lao" },
		[ScriptClass.Tibetan] = new[] { "Microsoft Himalaya", "Jomolhari", "Tibetan Machine Uni", "Noto Sans Tibetan" },
		[ScriptClass.Sinhala] = new[] { "Iskoola Pota", "AksharUnicode", "Nirmala UI", "Noto Sans Sinhala" },
		[ScriptClass.Yi] = new[] { "Microsoft Yi Baiti", "Nuosu SIL", "Code2000", "Noto Sans Yi" },
		[ScriptClass.Syriac] = new[] { "Estrangelo Edessa", "Estrangelo Nisibin", "Code2000", "Noto Sans Syriac" },
		[ScriptClass.Myanmar] = new[] { "Myanmar Text", "Padauk", "Parabaik", "Myanmar3", "Code2000", "Noto Sans Myanmar" },
		[ScriptClass.Gothic] = new[] { "Segoe UI Symbol", "Noto Sans Gothic" },
		[ScriptClass.Hangul] = new[] { "Gulim", "Malgun Gothic", "Noto Sans CJK KR", "Apple SD Gothic Neo", "NanumGothic", "UnDotum", "WenQuanYi Zen Hei", "WenQuanYi Micro Hei", "Droid Sans Fallback" },
		[ScriptClass.Devanagari] = new[] { "Mangal", "Nirmala UI", "Noto Sans Devanagari" },
		[ScriptClass.Gujarati] = new[] { "Shruti", "Nirmala UI", "Noto Sans Gujarati" },
		[ScriptClass.Bengali] = new[] { "Vrinda", "Nirmala UI", "Noto Sans Bengali" },
		[ScriptClass.Telugu] = new[] { "Gautami", "Nirmala UI", "Noto Sans Telugu" },
		[ScriptClass.Tamil] = new[] { "Latha", "Nirmala UI", "Noto Sans Tamil" },
		[ScriptClass.Kannada] = new[] { "Tunga", "Nirmala UI", "Noto Sans Kannada" },
		[ScriptClass.Gurmukhi] = new[] { "Raavi", "Nirmala UI", "Noto Sans Gurmukhi" },
		[ScriptClass.Thai] = new[] { "Tahoma", "Leelawadee UI", "Leelawadee", "Noto Sans Thai", "Loma", "Garuda", "Norasi", "Waree" },
		[ScriptClass.Hebrew] = new[] { "David", "Segoe UI", "Noto Sans Hebrew", "DejaVu Sans", "FreeSans", "FreeSerif" },
		[ScriptClass.Arabic] = new[] { "Tahoma", "Segoe UI", "Noto Sans Arabic", "Noto Naskh Arabic", "DejaVu Sans", "FreeSerif", "FreeSans" },
		// GDI+ parity: Georgian and Armenian in a font without them are drawn with Segoe UI, not Sylfaen (the 16 Georgian
		// letters of Wisej QA #3106 measure 170.95 px at 12 pt after Arial, Tahoma, SimSun, Gulim, Segoe UI Symbol and
		// every other base font without them, as in Segoe UI itself; Sylfaen's are 153.13; Windows Server 2025).
		[ScriptClass.Georgian] = new[] { "Segoe UI", "Sylfaen", "Noto Sans Georgian", "DejaVu Sans", "FreeSerif" },
		[ScriptClass.Armenian] = new[] { "Segoe UI", "Sylfaen", "Noto Sans Armenian", "DejaVu Sans", "FreeSerif" },
		[ScriptClass.CanadianAboriginal] = new[] { "Euphemia", "Gadugi", "Noto Sans Canadian Aboriginal" },
		[ScriptClass.Cherokee] = new[] { "Plantagenet Cherokee", "Gadugi", "Noto Sans Cherokee" },
		[ScriptClass.Han] = new[] { "SimSun", "Microsoft YaHei", "PMingLiU", "Microsoft JhengHei", "Noto Sans CJK SC", "Noto Sans CJK TC", "Noto Sans CJK JP", "Source Han Sans SC", "PingFang SC", "WenQuanYi Zen Hei", "WenQuanYi Micro Hei", "Droid Sans Fallback", "AR PL UMing CN", "IPAGothic" },
		[ScriptClass.Hiragana] = new[] { "Yu Gothic", "Microsoft YaHei", "Noto Sans CJK JP", "Hiragino Sans", "IPAGothic", "IPAPGothic", "TakaoGothic", "VL Gothic", "WenQuanYi Zen Hei", "Droid Sans Fallback" },
		[ScriptClass.Katakana] = new[] { "Yu Gothic", "Microsoft YaHei", "Noto Sans CJK JP", "Hiragino Sans", "IPAGothic", "IPAPGothic", "TakaoGothic", "VL Gothic", "WenQuanYi Zen Hei", "Droid Sans Fallback" },
		[ScriptClass.KatakanaOrHiragana] = new[] { "Yu Gothic", "Microsoft YaHei", "Noto Sans CJK JP", "Hiragino Sans", "IPAGothic", "IPAPGothic", "TakaoGothic", "VL Gothic", "WenQuanYi Zen Hei", "Droid Sans Fallback" }
	};

	/// <summary>
	/// Retrieves the fallback list of font names for the specified script.
	/// </summary>
	/// <param name="script">The script for which to retrieve the fallback font list.</param>
	/// <returns>An array of font names representing the fallback list for the specified script.  If the script is not found,
	/// returns a default generic fallback list. The array is a copy: changing it does not change the map.</returns>
	public static string[] GetFallbackList(ScriptClass script) =>
		(string[])(Map.TryGetValue(script, out string[]? names) && names is not null ? names : GenericSans).Clone();

	/// <summary>
	/// Returns the fallback list of <paramref name="script"/> for the text layout, without copying it.
	/// The caller must not modify the returned array.
	/// </summary>
	/// <remarks>
	/// Changing <see cref="Map"/> while text is laid out is not supported, but it must not break the layout:
	/// if the dictionary is caught in an inconsistent state (it detects concurrent changes and throws
	/// <see cref="InvalidOperationException"/>), the lookup is retried and, if it still fails, the generic list
	/// is used. A <see langword="null"/> entry also falls back to the generic list.
	/// </remarks>
	/// <param name="script">The script.</param>
	/// <returns>The font names, never <see langword="null"/>.</returns>
	/// <summary>Returns the fonts Chromium on Windows falls back to for <paramref name="script"/> (empty when unknown).</summary>
	internal static string[] GetChromiumWindowsList(ScriptClass script)
		=> ChromiumWindows.TryGetValue(script, out string[]? names) ? names : [];

	/// <summary>
	/// Returns the fonts Chromium on Windows falls back to for a common character by its range (CJK symbols and
	/// punctuation, U+3000 included: Microsoft YaHei; arrows and mathematical operators: Cambria Math; superscripts and
	/// subscripts: Times New Roman; other symbols: Segoe UI Symbol), or null.
	/// </summary>
	internal static string[]? GetChromiumWindowsCommonList(int cp) => GetChromiumWindowsCommonKind(cp) is var kind and not 0 ? ChromiumWindowsCommon[kind] : null;

	/// <summary>Returns the fonts of a kind of common characters (see <see cref="GetChromiumWindowsCommonKind"/>).</summary>
	internal static string[] GetChromiumWindowsCommonFonts(byte kind) => ChromiumWindowsCommon[kind];

	/// <summary>Returns the kind (1 to 8) of a common character Chromium on Windows has fonts for, or 0.</summary>
	internal static byte GetChromiumWindowsCommonKind(int cp) => cp switch
	{
		< 0x20 => (byte)(cp is '\t' or '\n' or '\f' or '\r' or 0 ? 0 : 6),
		>= 0x80 and <= 0x9F => 7,
		0xFFFD => 8,
		>= 0x3000 and <= 0x303F or >= 0xFF00 and <= 0xFFEF => 1,
		>= 0x2070 and <= 0x209F => 2,
		>= 0x2190 and <= 0x22FF or >= 0x27F0 and <= 0x27FF or >= 0x2900 and <= 0x2AFF => 3,
		>= 0x2000 and <= 0x2BFF => 4,
		>= 0x20000 and <= 0x3FFFF => 5,
		_ => 0,
	};

	internal static string[] GetSharedFallbackList(ScriptClass script)
	{
		for (int attempt = 0; attempt < 2; attempt++)
		{
			try
			{
				return Map.TryGetValue(script, out string[]? names) && names is not null ? names : GenericSans;
			}
			catch (Exception ex) when (ex is InvalidOperationException or IndexOutOfRangeException or NullReferenceException)
			{
				// The map was changed during the lookup (unsupported); retry once, then use the generic list.
			}
		}

		return GenericSans;
	}
}
