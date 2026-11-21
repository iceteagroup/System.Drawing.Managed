// Copyright (c) Ice Tea Group LLC.

using Xunit;

namespace System.Drawing.Printing.Tests;

/// <summary>The standard paper sizes and <see cref="PrinterUnitConvert"/>.</summary>
public class PaperKindAndUnitTests
{
	public static TheoryData<PaperKind, int, int> KnownSizes => new()
	{
		{ PaperKind.Letter, 850, 1100 },
		{ PaperKind.Legal, 850, 1400 },
		{ PaperKind.Tabloid, 1100, 1700 },
		{ PaperKind.Ledger, 1700, 1100 },
		{ PaperKind.Executive, 725, 1050 },
		{ PaperKind.A3, 1169, 1654 },
		{ PaperKind.A4, 827, 1169 },
		{ PaperKind.A5, 583, 827 },
		{ PaperKind.A6, 413, 583 },
		{ PaperKind.A2, 1654, 2339 },
		{ PaperKind.B5, 693, 984 },
		{ PaperKind.Number10Envelope, 413, 950 },
		{ PaperKind.DLEnvelope, 433, 866 },
		{ PaperKind.C5Envelope, 638, 902 },
		{ PaperKind.ESheet, 3400, 4400 },
		{ PaperKind.LetterExtra, 950, 1200 },
		{ PaperKind.A4Rotated, 1169, 827 },
		{ PaperKind.JapanesePostcard, 394, 583 },
	};

	[Theory]
	[MemberData(nameof(KnownSizes))]
	public void StandardSize_HasTheDocumentedDimensions(PaperKind kind, int width, int height)
	{
		PaperSize size = new PrinterSettings().PaperSizes.Cast<PaperSize>().Single(p => p.Kind == kind);
		Assert.Equal((width, height), (size.Width, size.Height));
		Assert.Equal((int)kind, size.RawKind);
		Assert.False(string.IsNullOrEmpty(size.PaperName));
	}

	[Fact]
	public void PaperSizes_WithoutAPrinter_AreOnePerKind()
	{
		PrinterSettings.PaperSizeCollection sizes = new PrinterSettings().PaperSizes;
		PaperKind[] kinds = Enum.GetValues<PaperKind>().Where(k => k != PaperKind.Custom).ToArray();
		Assert.Equal(kinds.Length, sizes.Count);
		Assert.Equal(kinds.OrderBy(k => k), sizes.Cast<PaperSize>().Select(p => p.Kind));
		Assert.All(sizes.Cast<PaperSize>(), p => Assert.True(p.Width > 0 && p.Height > 0));

		// Standard sizes cannot be changed; each call returns new objects.
		Assert.Throws<ArgumentException>(() => sizes[0].Width = 1);
		Assert.NotSame(sizes[0], new PrinterSettings().PaperSizes[0]);
	}

	[Fact]
	public void PaperSizes_RotatedKindsAreTheSwappedSizes()
	{
		Dictionary<PaperKind, PaperSize> sizes = new PrinterSettings().PaperSizes.Cast<PaperSize>().ToDictionary(p => p.Kind);
		int checkedPairs = 0;
		foreach (PaperKind rotated in sizes.Keys.Where(k => k.ToString().EndsWith("Rotated", StringComparison.Ordinal)))
		{
			// B4JisRotated and B5JisRotated have no upright JIS kind (B4 and B5 are other sizes).
			if (Enum.TryParse(rotated.ToString()[..^"Rotated".Length], out PaperKind upright))
			{
				Assert.Equal((sizes[upright].Height, sizes[upright].Width), (sizes[rotated].Width, sizes[rotated].Height));
				checkedPairs++;
			}
		}

		Assert.Equal(26, checkedPairs);
		Assert.Equal((sizes[PaperKind.A4].Height, sizes[PaperKind.A4].Width), (sizes[PaperKind.A4Rotated].Width, sizes[PaperKind.A4Rotated].Height));
		Assert.Equal((sizes[PaperKind.Letter].Height, sizes[PaperKind.Letter].Width), (sizes[PaperKind.LetterRotated].Width, sizes[PaperKind.LetterRotated].Height));
	}

	[Theory]
	[InlineData(100, PrinterUnit.Display, PrinterUnit.ThousandthsOfAnInch, 1000)]
	[InlineData(100, PrinterUnit.Display, PrinterUnit.HundredthsOfAMillimeter, 2540)]
	[InlineData(100, PrinterUnit.Display, PrinterUnit.TenthsOfAMillimeter, 254)]
	[InlineData(2540, PrinterUnit.HundredthsOfAMillimeter, PrinterUnit.Display, 100)]
	[InlineData(254, PrinterUnit.TenthsOfAMillimeter, PrinterUnit.ThousandthsOfAnInch, 1000)]
	[InlineData(1, PrinterUnit.ThousandthsOfAnInch, PrinterUnit.HundredthsOfAMillimeter, 3)]
	[InlineData(21000, PrinterUnit.HundredthsOfAMillimeter, PrinterUnit.Display, 827)]
	[InlineData(-50, PrinterUnit.Display, PrinterUnit.ThousandthsOfAnInch, -500)]
	[InlineData(5, PrinterUnit.ThousandthsOfAnInch, PrinterUnit.Display, 1)]
	[InlineData(-5, PrinterUnit.ThousandthsOfAnInch, PrinterUnit.Display, -1)]
	[InlineData(7, PrinterUnit.Display, PrinterUnit.Display, 7)]
	public void PrinterUnitConvert_Int(int value, PrinterUnit from, PrinterUnit to, int expected)
		=> Assert.Equal(expected, PrinterUnitConvert.Convert(value, from, to));

	[Fact]
	public void PrinterUnitConvert_IsExact()
	{
		Assert.Equal(25.4, PrinterUnitConvert.Convert(1.0, PrinterUnit.Display, PrinterUnit.HundredthsOfAMillimeter), 12);
		Assert.Equal(1.0, PrinterUnitConvert.Convert(25.4, PrinterUnit.HundredthsOfAMillimeter, PrinterUnit.Display), 12);
		Assert.Equal(0.1, PrinterUnitConvert.Convert(1.0, PrinterUnit.ThousandthsOfAnInch, PrinterUnit.Display), 12);
		Assert.Equal(2.54, PrinterUnitConvert.Convert(1.0, PrinterUnit.Display, PrinterUnit.TenthsOfAMillimeter), 12);

		// Round trips through every unit pair.
		foreach (PrinterUnit a in Enum.GetValues<PrinterUnit>())
		{
			foreach (PrinterUnit b in Enum.GetValues<PrinterUnit>())
			{
				double there = PrinterUnitConvert.Convert(123.456, a, b);
				Assert.Equal(123.456, PrinterUnitConvert.Convert(there, b, a), 9);
			}
		}

		Assert.Equal(new Point(1000, -2000), PrinterUnitConvert.Convert(new Point(100, -200), PrinterUnit.Display, PrinterUnit.ThousandthsOfAnInch));
		Assert.Equal(new Size(2159, 2794), PrinterUnitConvert.Convert(new Size(850, 1100), PrinterUnit.Display, PrinterUnit.TenthsOfAMillimeter));
		Assert.Equal(new Rectangle(254, 508, 762, 1016), PrinterUnitConvert.Convert(new Rectangle(100, 200, 300, 400), PrinterUnit.Display, PrinterUnit.TenthsOfAMillimeter));
		Assert.Equal(new Rectangle(25, 51, 76, 102), PrinterUnitConvert.Convert(new Rectangle(10, 20, 30, 40), PrinterUnit.Display, PrinterUnit.TenthsOfAMillimeter));
		Margins m = PrinterUnitConvert.Convert(new Margins(100, 50, 25, 0), PrinterUnit.Display, PrinterUnit.HundredthsOfAMillimeter);
		Assert.Equal(new Margins(2540, 1270, 635, 0), m);
		Assert.Throws<ArgumentNullException>(() => PrinterUnitConvert.Convert((Margins)null!, PrinterUnit.Display, PrinterUnit.Display));
	}
}
