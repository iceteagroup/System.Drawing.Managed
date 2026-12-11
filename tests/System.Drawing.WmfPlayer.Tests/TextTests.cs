// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging.Metafiles.Wmf;
using System.Text;
using Xunit;
using static System.Drawing.WmfPlayer.Tests.TestUtil;

namespace System.Drawing.WmfPlayer.Tests;

/// <summary>TEXTOUT and EXTTEXTOUT. The frame is 0..200 logical units on 200 pixels.</summary>
public class TextTests
{
	private static readonly Rectangle Frame = new(0, 0, 200, 200);

	private static Bitmap Draw(Action<WmfWriter> build, out WmfPlaybackReport report)
	{
		WmfWriter w = new();
		w.SetBkMode(1);
		build(w);
		return Render(w, Frame, 200, 200, out report);
	}

	private static Rectangle Ink(Action<WmfWriter> build, out WmfPlaybackReport report)
	{
		using Bitmap b = Draw(build, out report);
		return InkBounds(b);
	}

	[Fact]
	public void TextOut_DrawsInTheTextColourBelowTheReferencePoint()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreateFont(-40, "Arial"));
				w.SetTextColor(Rgb(200, 0, 0));
				w.TextOut(20, 50, "HHHH");
			},
			out WmfPlaybackReport report);
		Rectangle ink = InkBounds(b);
		Assert.Null(report.StopReason);
		Assert.InRange(ink.Left, 20, 26);
		Assert.InRange(ink.Top, 50, 60);
		Assert.True(Count(b, ink, c => c.R > 150 && c.G < 60 && c.B < 60) > 50);
	}

	[Theory]
	[InlineData(0, 100, 100)]
	[InlineData(2, 100, 100)]
	[InlineData(6, 100, 100)]
	public void HorizontalAlignment(int align, int x, int y)
	{
		Rectangle ink = Ink(
			w =>
			{
				w.Select(w.CreateFont(-30, "Arial"));
				w.SetTextAlign(align);
				w.TextOut(x, y, "MMMM");
			},
			out _);
		switch (align)
		{
			case 0:
				Assert.InRange(ink.Left, x, x + 6);
				break;
			case 2:
				Assert.InRange(ink.Right, x - 6, x + 1);
				break;
			default:
				Assert.InRange((ink.Left + ink.Right) / 2, x - 4, x + 4);
				break;
		}
	}

	[Fact]
	public void VerticalAlignment_TopBaselineBottom()
	{
		Rectangle top = Ink(w => { w.Select(w.CreateFont(-40, "Arial")); w.SetTextAlign(0); w.TextOut(20, 100, "HH"); }, out _);
		Rectangle baseline = Ink(w => { w.Select(w.CreateFont(-40, "Arial")); w.SetTextAlign(24); w.TextOut(20, 100, "HH"); }, out _);
		Rectangle bottom = Ink(w => { w.Select(w.CreateFont(-40, "Arial")); w.SetTextAlign(8); w.TextOut(20, 100, "HH"); }, out _);
		Assert.InRange(top.Top, 100, 110);
		Assert.InRange(baseline.Bottom, 98, 102);
		Assert.InRange(bottom.Bottom, 88, 97);
	}

	[Fact]
	public void FontHeight_NegativeIsTheEmSize_PositiveTheCellHeight()
	{
		Rectangle em = Ink(w => { w.Select(w.CreateFont(-100, "Arial")); w.TextOut(10, 10, "H"); }, out _);
		Rectangle cell = Ink(w => { w.Select(w.CreateFont(100, "Arial")); w.TextOut(10, 10, "H"); }, out _);

		// Arial's capital height is 0.716 em; the cell is 1.117 em.
		Assert.InRange(em.Height, 68, 75);
		Assert.InRange(cell.Height, 60, 67);
	}

	[Fact]
	public void ExtTextOut_OpaqueRectangleUsesTheBackgroundColour_ClippedCutsTheText()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreateFont(-40, "Arial"));
				w.SetBkColor(Rgb(0, 0, 255));
				w.ExtTextOut(10, 10, 0x0006, Rectangle.FromLTRB(10, 10, 60, 50), Encoding.ASCII.GetBytes("WWWWWWWWWW"));
				w.ExtTextOut(10, 100, 0x0002, Rectangle.FromLTRB(10, 150, 60, 190), Array.Empty<byte>());
			},
			out _);
		AssertColor(b, 12, 48, 0, 0, 255);
		Assert.Equal(Rectangle.FromLTRB(10, 10, 60, 50), InkBounds(b, new Rectangle(0, 0, 200, 90)));
		AssertColor(b, 30, 170, 0, 0, 255);
	}

	[Fact]
	public void OpaqueBackgroundMode_FillsTheTextBox()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.SetBkMode(2);
				w.SetBkColor(Rgb(0, 255, 0));
				w.Select(w.CreateFont(-40, "Arial"));
				w.TextOut(20, 20, "i i");
			},
			out _);
		Rectangle ink = InkBounds(b);
		Assert.InRange(ink.Height, 42, 48);
		Assert.True(Count(b, ink, c => c.G > 200 && c.R < 60) > ink.Width * ink.Height / 2);
	}

	[Fact]
	public void Dx_CharExtraAndJustification_SpaceTheCharacters()
	{
		Rectangle plain = Ink(w => { w.Select(w.CreateFont(-20, "Arial")); w.TextOut(10, 10, "IIII"); }, out _);
		Rectangle dx = Ink(w => { w.Select(w.CreateFont(-20, "Arial")); w.ExtTextOut(10, 10, 0, null, Encoding.ASCII.GetBytes("IIII"), new[] { 40, 40, 40, 40 }); }, out _);
		Rectangle extra = Ink(w => { w.Select(w.CreateFont(-20, "Arial")); w.SetTextCharExtra(30); w.TextOut(10, 10, "IIII"); }, out _);
		Rectangle justified = Ink(w => { w.Select(w.CreateFont(-20, "Arial")); w.SetTextJustification(100, 1); w.TextOut(10, 10, "I I"); }, out _);
		Assert.True(plain.Width < 30);
		Assert.InRange(dx.Width, 120, 128);
		Assert.InRange(extra.Width, plain.Width + 85, plain.Width + 95);
		Assert.True(justified.Width > 100);
	}

	[Fact]
	public void UpdateCP_ContinuesFromTheCurrentPosition()
	{
		Rectangle one = Ink(w => { w.Select(w.CreateFont(-30, "Arial")); w.TextOut(10, 10, "HHHH"); w.TextOut(10, 10, "HHHH"); }, out _);
		Rectangle two = Ink(
			w =>
			{
				w.Select(w.CreateFont(-30, "Arial"));
				w.SetTextAlign(1);
				w.MoveTo(10, 10);
				w.TextOut(0, 0, "HHHH");
				w.TextOut(0, 0, "HHHH");
			},
			out _);
		Assert.InRange(two.Width, (one.Width * 2) - 2, (one.Width * 2) + 12);
		Assert.InRange(two.Top, 10, 20);
	}

	[Fact]
	public void Escapement_RotatesCounterclockwise()
	{
		Rectangle ink = Ink(w => { w.Select(w.CreateFont(-30, "Arial", escapement: 900)); w.TextOut(50, 150, "HHHHH"); }, out _);
		Assert.True(ink.Height > ink.Width * 2);
		Assert.True(ink.Bottom <= 152);
		Assert.InRange(ink.Left, 50, 90);
	}

	[Fact]
	public void YUpWindow_TextStaysUpright()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.SetWindowOrg(0, 200);
				w.SetWindowExt(200, -200);
				w.Select(w.CreateFont(-60, "Arial"));
				w.SetTextAlign(24);
				w.TextOut(20, 100, "T");
			},
			out _);
		Rectangle ink = InkBounds(b);

		// "T": the bar is at the top, the stem below it; the baseline at y = 100 (device 100).
		Assert.InRange(ink.Bottom, 98, 102);
		int barWidth = Count(b, new Rectangle(ink.Left, ink.Top + 2, ink.Width, 1), c => !IsWhite(c));
		int stemWidth = Count(b, new Rectangle(ink.Left, ink.Bottom - 3, ink.Width, 1), c => !IsWhite(c));
		Assert.True(barWidth > stemWidth * 3);
	}

	[Fact]
	public void Charset_SelectsTheCodePage()
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		byte[] cyrillic = Encoding.GetEncoding(1251).GetBytes("ЖЖЖ");
		Rectangle latin = Ink(w => { w.Select(w.CreateFont(-40, "Arial")); w.TextOut(10, 10, cyrillic); }, out _);
		Rectangle russian = Ink(w => { w.Select(w.CreateFont(-40, "Arial", charset: 204)); w.TextOut(10, 10, cyrillic); }, out _);

		// cp1252 decodes 0xC6 as "Æ"; cp1251 as "Ж", which is wider.
		Assert.NotEqual(latin.Width, russian.Width);
	}

	[Fact]
	public void SymbolFont_MapsToGreek()
	{
		Rectangle symbol = Ink(w => { w.Select(w.CreateFont(-40, "Symbol", charset: 2)); w.TextOut(10, 10, "W"); }, out WmfPlaybackReport report);
		Rectangle symbolCharset = Ink(w => { w.Select(w.CreateFont(-40, "Times New Roman", charset: 2)); w.TextOut(10, 10, "W"); }, out _);
		Rectangle omega = Ink(w => { w.Select(w.CreateFont(-40, "Times New Roman", charset: 161)); w.TextOut(10, 10, new byte[] { 0xD9 }); }, out _);
		Assert.Equal(1, report.Count(WmfRecordType.TextOut, WmfRecordStatus.Played));
		Assert.False(symbol.IsEmpty);
		Assert.InRange(symbol.Width, omega.Width - 2, omega.Width + 2);
		Assert.InRange(symbolCharset.Width, omega.Width - 2, omega.Width + 2);
	}

	[Fact]
	public void MissingDingbatFont_DrawsNothingAndContinues()
	{
		// A dingbat face (the player knows Wingdings, Webdings, Marlett, Zapf Dingbats and MT Extra) that is not installed:
		// Wingdings on Linux; Windows has all of its own dingbat faces, but no Zapf Dingbats.
		string face = OperatingSystem.IsWindows() ? "Zapf Dingbats" : "Wingdings";
		Assert.DoesNotContain(FontFamily.Families, f => string.Equals(f.Name, face, StringComparison.OrdinalIgnoreCase));
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreateFont(-40, face, charset: 2));
				w.TextOut(10, 10, "JJJ");
				w.Select(w.CreateBrush(0, Rgb(255, 0, 0)));
				w.Rectangle(100, 100, 150, 150);
			},
			out WmfPlaybackReport report);
		Assert.True(InkBounds(b, new Rectangle(0, 0, 100, 100)).IsEmpty);
		AssertColor(b, 125, 125, 255, 0, 0);
		Assert.Equal(1, report.Count(WmfRecordType.TextOut, WmfRecordStatus.Approximated));
	}

	[Fact]
	public void FontSubstitution_FindsAnInstalledFamily()
	{
		foreach (string face in new[] { "Times New Roman", "Courier New", "MS Sans Serif", "Tahoma", "Unknown Face 123" })
		{
			Rectangle ink = Ink(w => { w.Select(w.CreateFont(-30, face)); w.TextOut(10, 10, "Hello"); }, out _);
			Assert.False(ink.IsEmpty, face);
		}
	}

	[Fact]
	public void FontWidth_StretchesTheText()
	{
		Rectangle natural = Ink(w => { w.Select(w.CreateFont(-30, "Arial")); w.TextOut(10, 10, "HHHH"); }, out _);
		Rectangle wide = Ink(w => { w.Select(w.CreateFont(-30, "Arial", width: 30)); w.TextOut(10, 10, "HHHH"); }, out _);
		Assert.True(wide.Width > natural.Width * 1.5);
		Assert.InRange(wide.Height, natural.Height - 1, natural.Height + 1);
	}

	[Fact]
	public void Dx_DoubleByteCharactersSumTheirBytes()
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		byte[] text = Encoding.GetEncoding(932).GetBytes("日本");
		Assert.Equal(4, text.Length);
		using Bitmap b = Draw(w => { w.Select(w.CreateFont(-30, "IPAGothic", charset: 128)); w.ExtTextOut(10, 10, 0, null, text, new[] { 40, 40, 40, 40 }); }, out WmfPlaybackReport report);
		Rectangle ink = InkBounds(b);
		Assert.Equal(1, report.Count(WmfRecordType.ExtTextOut, WmfRecordStatus.Played));

		// Two characters, the second one 80 units after the first.
		Assert.InRange(ink.Width, 100, 115);
	}

	[Fact]
	public void Dx_PdyPairsMoveVertically()
	{
		byte[] text = Encoding.ASCII.GetBytes("II");
		Rectangle ink = Ink(w => { w.Select(w.CreateFont(-20, "Arial")); w.ExtTextOut(10, 100, 0x2000, null, text, new[] { 50, 40, 50, 0 }); }, out _);

		// The second character is 50 units right and 40 units up (dy is measured upwards).
		Assert.InRange(ink.Height, 50, 62);
		Assert.InRange(ink.Width, 50, 60);
	}
}
