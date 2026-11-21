// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Drawing.Text;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// Thai text has no spaces between words: the CSS layout (like Chromium) and the GDI+ layout (like GDI+) wrap it at the
/// word boundaries of the dictionary-based segmentation, not inside words.
/// </summary>
public class ComplexScriptLineBreakTests
{
	/// <summary>ภาษา|ไทย|เป็น|ภาษา|ที่|ไม่มี|การ|เว้น|วรรค ("Thai is a language without spaces between words").</summary>
	private const string Thai = "ภาษาไทยเป็นภาษาที่ไม่มีการเว้นวรรค";

	private static readonly int[] WordStarts = [0, 4, 7, 11, 15, 18, 23, 26, 30];

	[Fact]
	public void CssLayoutWrapsThaiAtWordBoundaries()
	{
		using Font font = new(FontFamily.GenericSansSerif, 16, GraphicsUnit.Pixel);
		var nowrap = new CssTextOptions { WhiteSpace = CssWhiteSpace.Pre };
		float twoWords = CssTextMeasurer.Measure(Thai.Substring(0, 7), font, 0, nowrap).Width;
		CssTextMetrics m = CssTextMeasurer.Measure(Thai, font, twoWords + 0.5F);
		Assert.True(m.Lines.Count >= 3);
		Assert.Equal(0, m.Lines[0].Start);
		Assert.Equal(7, m.Lines[0].Length);
		Assert.All(m.Lines, line => Assert.Contains(line.Start, WordStarts));

		// In a width of nothing, every word is a line of its own.
		CssTextMetrics words = CssTextMeasurer.Measure(Thai, font, 0.01F);
		Assert.Equal(WordStarts, words.Lines.Select(l => l.Start).ToArray());
	}

	[Fact]
	public void GdiLayoutWrapsThaiAtWordBoundaries()
	{
		using Font font = new(FontFamily.GenericSansSerif, 16, GraphicsUnit.Pixel);
		using Bitmap bitmap = new(1, 1, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TextRenderingHint = TextRenderingHint.AntiAlias;
		using StringFormat format = new(StringFormat.GenericTypographic);

		// Room for two words and the first syllable of the third: the line ends after the second word (a break
		// between characters would fit more).
		SizeF room = g.MeasureString(Thai.Substring(0, 9), font, PointF.Empty, format);
		g.MeasureString(Thai, font, new SizeF(room.Width + 0.5F, room.Height * 1.5F), format, out int fitted, out int lines);
		Assert.Equal(1, lines);
		Assert.Equal(7, fitted);

		g.MeasureString(Thai, font, new SizeF(room.Width + 0.5F, 1000), format, out fitted, out lines);
		Assert.Equal(Thai.Length, fitted);
		Assert.True(lines >= 3);
	}
}
