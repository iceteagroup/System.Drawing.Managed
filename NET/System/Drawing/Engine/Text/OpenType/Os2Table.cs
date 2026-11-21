// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The <c>OS/2</c> table, all versions 0-5. Fields that a short (old Apple version 0) table lacks read as 0, with
/// <see cref="HasTypoAndWinMetrics"/> telling whether the metrics are present.
/// </summary>
internal sealed class Os2Table
{
	/// <summary>Gets the table version.</summary>
	public ushort Version { get; private init; }

	/// <summary>Gets the average character width.</summary>
	public short XAvgCharWidth { get; private init; }

	/// <summary>Gets the weight class (100-900).</summary>
	public ushort WeightClass { get; private init; }

	/// <summary>Gets the width class (1-9).</summary>
	public ushort WidthClass { get; private init; }

	/// <summary>Gets the embedding licensing rights.</summary>
	public ushort FsType { get; private init; }

	/// <summary>Gets the subscript x size.</summary>
	public short SubscriptXSize { get; private init; }

	/// <summary>Gets the subscript y size.</summary>
	public short SubscriptYSize { get; private init; }

	/// <summary>Gets the subscript x offset.</summary>
	public short SubscriptXOffset { get; private init; }

	/// <summary>Gets the subscript y offset.</summary>
	public short SubscriptYOffset { get; private init; }

	/// <summary>Gets the superscript x size.</summary>
	public short SuperscriptXSize { get; private init; }

	/// <summary>Gets the superscript y size.</summary>
	public short SuperscriptYSize { get; private init; }

	/// <summary>Gets the superscript x offset.</summary>
	public short SuperscriptXOffset { get; private init; }

	/// <summary>Gets the superscript y offset.</summary>
	public short SuperscriptYOffset { get; private init; }

	/// <summary>Gets the strikeout stroke thickness.</summary>
	public short StrikeoutSize { get; private set; }

	/// <summary>Gets the strikeout position above the baseline.</summary>
	public short StrikeoutPosition { get; private set; }

	/// <summary>Gets the IBM font family class.</summary>
	public short FamilyClass { get; private init; }

	/// <summary>Gets the 10 PANOSE bytes.</summary>
	public byte[] Panose { get; private init; } = new byte[10];

	/// <summary>Gets the four Unicode range bit fields.</summary>
	public uint[] UnicodeRange { get; private init; } = new uint[4];

	/// <summary>Gets the vendor tag.</summary>
	public uint VendorId { get; private init; }

	/// <summary>Gets <c>fsSelection</c> (bit 0 italic, 5 bold, 6 regular, 7 USE_TYPO_METRICS, 9 oblique).</summary>
	public ushort FsSelection { get; private init; }

	/// <summary>Gets the first character index.</summary>
	public ushort FirstCharIndex { get; private init; }

	/// <summary>Gets the last character index.</summary>
	public ushort LastCharIndex { get; private init; }

	/// <summary>Gets a value indicating whether the typographic and Windows metrics are present (table at least 78 bytes).</summary>
	public bool HasTypoAndWinMetrics { get; private init; }

	/// <summary>Gets the typographic ascender.</summary>
	public short TypoAscender { get; private set; }

	/// <summary>Gets the typographic descender (usually negative).</summary>
	public short TypoDescender { get; private set; }

	/// <summary>Gets the typographic line gap.</summary>
	public short TypoLineGap { get; private set; }

	/// <summary>Gets the Windows ascent.</summary>
	public ushort WinAscent { get; private set; }

	/// <summary>Gets the Windows descent (positive below the baseline).</summary>
	public ushort WinDescent { get; private set; }

	/// <summary>Gets code page range bits 0-31 (version 1+).</summary>
	public uint CodePageRange1 { get; private init; }

	/// <summary>Gets code page range bits 32-63 (version 1+).</summary>
	public uint CodePageRange2 { get; private init; }

	/// <summary>Gets the x-height (version 2+).</summary>
	public short XHeight { get; private set; }

	/// <summary>Gets the cap height (version 2+).</summary>
	public short CapHeight { get; private set; }

	/// <summary>Gets the default character (version 2+).</summary>
	public ushort DefaultChar { get; private init; }

	/// <summary>Gets the break character (version 2+).</summary>
	public ushort BreakChar { get; private init; }

	/// <summary>Gets the maximum context length (version 2+).</summary>
	public ushort MaxContext { get; private init; }

	/// <summary>Gets the lower optical point size in TWIPs (version 5).</summary>
	public ushort LowerOpticalPointSize { get; private init; }

	/// <summary>Gets the upper optical point size in TWIPs (version 5).</summary>
	public ushort UpperOpticalPointSize { get; private init; }

	/// <summary>Gets a value indicating whether the font declares itself italic (fsSelection bit 0).</summary>
	public bool IsItalic => (this.FsSelection & 0x0001) != 0;

	/// <summary>Gets a value indicating whether the font declares itself bold (fsSelection bit 5).</summary>
	public bool IsBold => (this.FsSelection & 0x0020) != 0;

	/// <summary>Gets a value indicating whether the font declares itself oblique (fsSelection bit 9, version 4+).</summary>
	public bool IsOblique => (this.FsSelection & 0x0200) != 0;

	/// <summary>Gets a value indicating whether USE_TYPO_METRICS is set (fsSelection bit 7).</summary>
	public bool UseTypoMetrics => (this.FsSelection & 0x0080) != 0;

	/// <summary>Parses the table.</summary>
	public static Os2Table Parse(ReadOnlySpan<byte> data)
	{
		if (data.Length < 68)
		{
			throw BigEndian.Invalid("The OS/2 table is too short.");
		}

		ushort version = BigEndian.U16(data, 0);
		bool hasWin = data.Length >= 78;
		bool v1 = version >= 1 && data.Length >= 86;
		bool v2 = version >= 2 && data.Length >= 96;
		bool v5 = version >= 5 && data.Length >= 100;
		return new Os2Table
		{
			Version = version,
			XAvgCharWidth = BigEndian.I16(data, 2),
			WeightClass = BigEndian.U16(data, 4),
			WidthClass = BigEndian.U16(data, 6),
			FsType = BigEndian.U16(data, 8),
			SubscriptXSize = BigEndian.I16(data, 10),
			SubscriptYSize = BigEndian.I16(data, 12),
			SubscriptXOffset = BigEndian.I16(data, 14),
			SubscriptYOffset = BigEndian.I16(data, 16),
			SuperscriptXSize = BigEndian.I16(data, 18),
			SuperscriptYSize = BigEndian.I16(data, 20),
			SuperscriptXOffset = BigEndian.I16(data, 22),
			SuperscriptYOffset = BigEndian.I16(data, 24),
			StrikeoutSize = BigEndian.I16(data, 26),
			StrikeoutPosition = BigEndian.I16(data, 28),
			FamilyClass = BigEndian.I16(data, 30),
			Panose = data.Slice(32, 10).ToArray(),
			UnicodeRange = [BigEndian.U32(data, 42), BigEndian.U32(data, 46), BigEndian.U32(data, 50), BigEndian.U32(data, 54)],
			VendorId = BigEndian.U32(data, 58),
			FsSelection = BigEndian.U16(data, 62),
			FirstCharIndex = BigEndian.U16(data, 64),
			LastCharIndex = BigEndian.U16(data, 66),
			HasTypoAndWinMetrics = hasWin,
			TypoAscender = hasWin ? BigEndian.I16(data, 68) : (short)0,
			TypoDescender = hasWin ? BigEndian.I16(data, 70) : (short)0,
			TypoLineGap = hasWin ? BigEndian.I16(data, 72) : (short)0,
			WinAscent = hasWin ? BigEndian.U16(data, 74) : (ushort)0,
			WinDescent = hasWin ? BigEndian.U16(data, 76) : (ushort)0,
			CodePageRange1 = v1 ? BigEndian.U32(data, 78) : 0,
			CodePageRange2 = v1 ? BigEndian.U32(data, 82) : 0,
			XHeight = v2 ? BigEndian.I16(data, 86) : (short)0,
			CapHeight = v2 ? BigEndian.I16(data, 88) : (short)0,
			DefaultChar = v2 ? BigEndian.U16(data, 90) : (ushort)0,
			BreakChar = v2 ? BigEndian.U16(data, 92) : (ushort)0,
			MaxContext = v2 ? BigEndian.U16(data, 94) : (ushort)0,
			LowerOpticalPointSize = v5 ? BigEndian.U16(data, 96) : (ushort)0,
			UpperOpticalPointSize = v5 ? BigEndian.U16(data, 98) : (ushort)0,
		};
	}

	/// <summary>
	/// Returns a copy with the deltas of a variable font instance added (MVAR hcla, hcld, xhgt, cpht, stro, strs; the
	/// typographic metrics take hasc, hdsc, hlgp, which vary both tables).
	/// </summary>
	/// <param name="delta">The delta of an MVAR value tag.</param>
	/// <returns>The varied copy.</returns>
	internal Os2Table Vary(Func<string, float> delta)
	{
		var copy = (Os2Table)this.MemberwiseClone();
		copy.TypoAscender = Add(this.TypoAscender, delta("hasc"));
		copy.TypoDescender = Add(this.TypoDescender, delta("hdsc"));
		copy.TypoLineGap = Add(this.TypoLineGap, delta("hlgp"));
		copy.WinAscent = (ushort)MathCompat.Clamp(MathF.Round(this.WinAscent + delta("hcla")), 0, ushort.MaxValue);
		copy.WinDescent = (ushort)MathCompat.Clamp(MathF.Round(this.WinDescent + delta("hcld")), 0, ushort.MaxValue);
		copy.XHeight = Add(this.XHeight, delta("xhgt"));
		copy.CapHeight = Add(this.CapHeight, delta("cpht"));
		copy.StrikeoutPosition = Add(this.StrikeoutPosition, delta("stro"));
		copy.StrikeoutSize = Add(this.StrikeoutSize, delta("strs"));
		return copy;
	}

	private static short Add(short value, float delta) => (short)MathCompat.Clamp(MathF.Round(value + delta), short.MinValue, short.MaxValue);
}
