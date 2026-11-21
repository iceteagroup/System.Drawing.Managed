// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Printing;

/// <summary>
/// The standard paper sizes, one per <see cref="PaperKind"/> (except <see cref="PaperKind.Custom"/>), in hundredths of
/// an inch.
/// </summary>
/// <remarks>
/// The dimensions are those of the <see cref="PaperKind"/> documentation, converted from millimetres or inches and
/// rounded to the nearest hundredth of an inch (A4 is 827 x 1169). The documentation gives 9.275 in. for the extra
/// letter and legal sizes and 8.275 in. for <see cref="PaperKind.LetterTransverse"/>: these are the Windows paper
/// names "9 1/2" and "8 1/2" with the "1/2" character lost, so the table uses 9.5 in. and 8.5 in.
/// </remarks>
internal static class StandardPaperSizes
{
	/// <summary>The sizes in the order of the <see cref="PaperKind"/> values.</summary>
	private static readonly Entry[] Entries =
		[
			new(PaperKind.Letter, "Letter", 850, 1100),
			new(PaperKind.LetterSmall, "Letter Small", 850, 1100),
			new(PaperKind.Tabloid, "Tabloid", 1100, 1700),
			new(PaperKind.Ledger, "Ledger", 1700, 1100),
			new(PaperKind.Legal, "Legal", 850, 1400),
			new(PaperKind.Statement, "Statement", 550, 850),
			new(PaperKind.Executive, "Executive", 725, 1050),
			new(PaperKind.A3, "A3", 1169, 1654),
			new(PaperKind.A4, "A4", 827, 1169),
			new(PaperKind.A4Small, "A4 Small", 827, 1169),
			new(PaperKind.A5, "A5", 583, 827),
			new(PaperKind.B4, "B4", 984, 1390),
			new(PaperKind.B5, "B5", 693, 984),
			new(PaperKind.Folio, "Folio", 850, 1300),
			new(PaperKind.Quarto, "Quarto", 846, 1083),
			new(PaperKind.Standard10x14, "10x14", 1000, 1400),
			new(PaperKind.Standard11x17, "11x17", 1100, 1700),
			new(PaperKind.Note, "Note", 850, 1100),
			new(PaperKind.Number9Envelope, "Envelope #9", 388, 888),
			new(PaperKind.Number10Envelope, "Envelope #10", 413, 950),
			new(PaperKind.Number11Envelope, "Envelope #11", 450, 1038),
			new(PaperKind.Number12Envelope, "Envelope #12", 475, 1100),
			new(PaperKind.Number14Envelope, "Envelope #14", 500, 1150),
			new(PaperKind.CSheet, "C Size Sheet", 1700, 2200),
			new(PaperKind.DSheet, "D Size Sheet", 2200, 3400),
			new(PaperKind.ESheet, "E Size Sheet", 3400, 4400),
			new(PaperKind.DLEnvelope, "Envelope DL", 433, 866),
			new(PaperKind.C5Envelope, "Envelope C5", 638, 902),
			new(PaperKind.C3Envelope, "Envelope C3", 1276, 1803),
			new(PaperKind.C4Envelope, "Envelope C4", 902, 1276),
			new(PaperKind.C6Envelope, "Envelope C6", 449, 638),
			new(PaperKind.C65Envelope, "Envelope C65", 449, 902),
			new(PaperKind.B4Envelope, "Envelope B4", 984, 1390),
			new(PaperKind.B5Envelope, "Envelope B5", 693, 984),
			new(PaperKind.B6Envelope, "Envelope B6", 693, 492),
			new(PaperKind.ItalyEnvelope, "Envelope Italy", 433, 906),
			new(PaperKind.MonarchEnvelope, "Envelope Monarch", 388, 750),
			new(PaperKind.PersonalEnvelope, "6 3/4 Envelope", 363, 650),
			new(PaperKind.USStandardFanfold, "US Std Fanfold", 1488, 1100),
			new(PaperKind.GermanStandardFanfold, "German Std Fanfold", 850, 1200),
			new(PaperKind.GermanLegalFanfold, "German Legal Fanfold", 850, 1300),
			new(PaperKind.IsoB4, "B4 (ISO)", 984, 1390),
			new(PaperKind.JapanesePostcard, "Japanese Postcard", 394, 583),
			new(PaperKind.Standard9x11, "9x11", 900, 1100),
			new(PaperKind.Standard10x11, "10x11", 1000, 1100),
			new(PaperKind.Standard15x11, "15x11", 1500, 1100),
			new(PaperKind.InviteEnvelope, "Envelope Invite", 866, 866),
			new(PaperKind.LetterExtra, "Letter Extra", 950, 1200),
			new(PaperKind.LegalExtra, "Legal Extra", 950, 1500),
			new(PaperKind.TabloidExtra, "Tabloid Extra", 1169, 1800),
			new(PaperKind.A4Extra, "A4 Extra", 929, 1268),
			new(PaperKind.LetterTransverse, "Letter Transverse", 850, 1100),
			new(PaperKind.A4Transverse, "A4 Transverse", 827, 1169),
			new(PaperKind.LetterExtraTransverse, "Letter Extra Transverse", 950, 1200),
			new(PaperKind.APlus, "Super A", 894, 1402),
			new(PaperKind.BPlus, "Super B", 1201, 1917),
			new(PaperKind.LetterPlus, "Letter Plus", 850, 1269),
			new(PaperKind.A4Plus, "A4 Plus", 827, 1299),
			new(PaperKind.A5Transverse, "A5 Transverse", 583, 827),
			new(PaperKind.B5Transverse, "B5 (JIS) Transverse", 717, 1012),
			new(PaperKind.A3Extra, "A3 Extra", 1268, 1752),
			new(PaperKind.A5Extra, "A5 Extra", 685, 925),
			new(PaperKind.B5Extra, "B5 (ISO) Extra", 791, 1087),
			new(PaperKind.A2, "A2", 1654, 2339),
			new(PaperKind.A3Transverse, "A3 Transverse", 1169, 1654),
			new(PaperKind.A3ExtraTransverse, "A3 Extra Transverse", 1268, 1752),
			new(PaperKind.JapaneseDoublePostcard, "Japanese Double Postcard", 787, 583),
			new(PaperKind.A6, "A6", 413, 583),
			new(PaperKind.JapaneseEnvelopeKakuNumber2, "Japanese Envelope Kaku #2", 945, 1307),
			new(PaperKind.JapaneseEnvelopeKakuNumber3, "Japanese Envelope Kaku #3", 850, 1091),
			new(PaperKind.JapaneseEnvelopeChouNumber3, "Japanese Envelope Chou #3", 472, 925),
			new(PaperKind.JapaneseEnvelopeChouNumber4, "Japanese Envelope Chou #4", 354, 807),
			new(PaperKind.LetterRotated, "Letter Rotated", 1100, 850),
			new(PaperKind.A3Rotated, "A3 Rotated", 1654, 1169),
			new(PaperKind.A4Rotated, "A4 Rotated", 1169, 827),
			new(PaperKind.A5Rotated, "A5 Rotated", 827, 583),
			new(PaperKind.B4JisRotated, "B4 (JIS) Rotated", 1433, 1012),
			new(PaperKind.B5JisRotated, "B5 (JIS) Rotated", 1012, 717),
			new(PaperKind.JapanesePostcardRotated, "Japanese Postcard Rotated", 583, 394),
			new(PaperKind.JapaneseDoublePostcardRotated, "Double Japan Postcard Rotated", 583, 787),
			new(PaperKind.A6Rotated, "A6 Rotated", 583, 413),
			new(PaperKind.JapaneseEnvelopeKakuNumber2Rotated, "Japan Envelope Kaku #2 Rotated", 1307, 945),
			new(PaperKind.JapaneseEnvelopeKakuNumber3Rotated, "Japan Envelope Kaku #3 Rotated", 1091, 850),
			new(PaperKind.JapaneseEnvelopeChouNumber3Rotated, "Japan Envelope Chou #3 Rotated", 925, 472),
			new(PaperKind.JapaneseEnvelopeChouNumber4Rotated, "Japan Envelope Chou #4 Rotated", 807, 354),
			new(PaperKind.B6Jis, "B6 (JIS)", 504, 717),
			new(PaperKind.B6JisRotated, "B6 (JIS) Rotated", 717, 504),
			new(PaperKind.Standard12x11, "12x11", 1200, 1100),
			new(PaperKind.JapaneseEnvelopeYouNumber4, "Japan Envelope You #4", 413, 925),
			new(PaperKind.JapaneseEnvelopeYouNumber4Rotated, "Japan Envelope You #4 Rotated", 925, 413),
			new(PaperKind.Prc16K, "PRC 16K", 575, 846),
			new(PaperKind.Prc32K, "PRC 32K", 382, 594),
			new(PaperKind.Prc32KBig, "PRC 32K(Big)", 382, 594),
			new(PaperKind.PrcEnvelopeNumber1, "PRC Envelope #1", 402, 650),
			new(PaperKind.PrcEnvelopeNumber2, "PRC Envelope #2", 402, 693),
			new(PaperKind.PrcEnvelopeNumber3, "PRC Envelope #3", 492, 693),
			new(PaperKind.PrcEnvelopeNumber4, "PRC Envelope #4", 433, 819),
			new(PaperKind.PrcEnvelopeNumber5, "PRC Envelope #5", 433, 866),
			new(PaperKind.PrcEnvelopeNumber6, "PRC Envelope #6", 472, 906),
			new(PaperKind.PrcEnvelopeNumber7, "PRC Envelope #7", 630, 906),
			new(PaperKind.PrcEnvelopeNumber8, "PRC Envelope #8", 472, 1217),
			new(PaperKind.PrcEnvelopeNumber9, "PRC Envelope #9", 902, 1276),
			new(PaperKind.PrcEnvelopeNumber10, "PRC Envelope #10", 1276, 1803),
			new(PaperKind.Prc16KRotated, "PRC 16K Rotated", 846, 575),
			new(PaperKind.Prc32KRotated, "PRC 32K Rotated", 594, 382),
			new(PaperKind.Prc32KBigRotated, "PRC 32K(Big) Rotated", 594, 382),
			new(PaperKind.PrcEnvelopeNumber1Rotated, "PRC Envelope #1 Rotated", 650, 402),
			new(PaperKind.PrcEnvelopeNumber2Rotated, "PRC Envelope #2 Rotated", 693, 402),
			new(PaperKind.PrcEnvelopeNumber3Rotated, "PRC Envelope #3 Rotated", 693, 492),
			new(PaperKind.PrcEnvelopeNumber4Rotated, "PRC Envelope #4 Rotated", 819, 433),
			new(PaperKind.PrcEnvelopeNumber5Rotated, "PRC Envelope #5 Rotated", 866, 433),
			new(PaperKind.PrcEnvelopeNumber6Rotated, "PRC Envelope #6 Rotated", 906, 472),
			new(PaperKind.PrcEnvelopeNumber7Rotated, "PRC Envelope #7 Rotated", 906, 630),
			new(PaperKind.PrcEnvelopeNumber8Rotated, "PRC Envelope #8 Rotated", 1217, 472),
			new(PaperKind.PrcEnvelopeNumber9Rotated, "PRC Envelope #9 Rotated", 1276, 902),
			new(PaperKind.PrcEnvelopeNumber10Rotated, "PRC Envelope #10 Rotated", 1803, 1276),
		];

	/// <summary>Gets the number of standard sizes.</summary>
	public static int Count => Entries.Length;

	/// <summary>Returns new <see cref="PaperSize"/> objects for all standard sizes, in the order of the kinds.</summary>
	/// <returns>The paper sizes.</returns>
	public static PaperSize[] CreateAll()
	{
		PaperSize[] sizes = new PaperSize[Entries.Length];
		for (int i = 0; i < sizes.Length; i++)
		{
			Entry e = Entries[i];
			sizes[i] = new PaperSize(e.Kind, e.Name, e.Width, e.Height);
		}

		return sizes;
	}

	/// <summary>Returns a new <see cref="PaperSize"/> of a standard kind.</summary>
	/// <param name="kind">The kind.</param>
	/// <returns>The paper size, or <see langword="null"/> for <see cref="PaperKind.Custom"/> or an unknown kind.</returns>
	public static PaperSize? Create(PaperKind kind)
	{
		foreach (Entry e in Entries)
		{
			if (e.Kind == kind)
			{
				return new PaperSize(e.Kind, e.Name, e.Width, e.Height);
			}
		}

		return null;
	}

	/// <summary>A standard size.</summary>
	/// <param name="Kind">The kind.</param>
	/// <param name="Name">The display name.</param>
	/// <param name="Width">The width, in hundredths of an inch.</param>
	/// <param name="Height">The height, in hundredths of an inch.</param>
	private readonly record struct Entry(PaperKind Kind, string Name, int Width, int Height);
}
