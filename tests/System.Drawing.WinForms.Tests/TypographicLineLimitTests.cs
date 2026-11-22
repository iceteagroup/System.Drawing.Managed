// Copyright (c) Ice Tea Group LLC.

using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// Text measured with <see cref="StringFormat.GenericTypographic"/> fits the size measured for it, rounded up, although
/// that is less than the line spacing (WinForms-NT docs/sdm-issues/typographic-line-limit.md: OxyPlot's plot titles).
/// </summary>
public class TypographicLineLimitTests
{
	[Theory]
	[InlineData(9.6F)]
	[InlineData(12F)]
	[InlineData(14.4F)]
	[InlineData(18F)]
	public void TextFitsTheSizeMeasuredForIt(float points)
	{
		const string Text = "Normal distribution";
		using Font font = new("Liberation Sans", points, FontStyle.Bold);
		using Bitmap bitmap = new(400, 100);
		using Graphics g = Graphics.FromImage(bitmap);
		StringFormat format = StringFormat.GenericTypographic;
		SizeF size = g.MeasureString(Text, font, int.MaxValue, format);
		Size box = Size.Ceiling(size);
		Assert.True(box.Height < font.GetHeight(g) + 1, "the case of the issue: about the line spacing or less");

		g.MeasureString(Text, font, box, format, out int characters, out int lines);
		Assert.Equal(Text.Length, characters);
		Assert.Equal(1, lines);

		g.Clear(Color.White);
		g.DrawString(Text, font, Brushes.Black, new RectangleF(0, 0, box.Width, box.Height), format);
		int ink = 0;
		for (int y = 0; y < box.Height; y++)
		{
			for (int x = 0; x < box.Width; x++)
			{
				ink += bitmap.GetPixel(x, y).R < 128 ? 1 : 0;
			}
		}

		Assert.True(ink > 50, $"{ink} dark pixels");
	}

	[Fact]
	public void LineLimitStillLaysOutWholeLinesAfterTheFirst()
	{
		// Two lines need two line spacings: ascent + descent is enough for the first line only.
		using Font font = new("Liberation Sans", 12F);
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		StringFormat format = StringFormat.GenericTypographic;
		float line = font.GetHeight(g);
		g.MeasureString("first\nsecond", font, new SizeF(1000, (line * 2) - 0.5F), format, out _, out int lines);
		Assert.Equal(1, lines);
		g.MeasureString("first\nsecond", font, new SizeF(1000, line * 2), format, out _, out lines);
		Assert.Equal(2, lines);

		// Less than ascent + descent: no line.
		g.MeasureString("first", font, new SizeF(1000, line * 0.8F), format, out _, out lines);
		Assert.Equal(0, lines);
	}
}
