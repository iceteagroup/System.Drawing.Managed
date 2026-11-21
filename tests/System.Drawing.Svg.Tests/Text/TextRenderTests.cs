// Copyright (c) Ice Tea Group LLC.

using Xunit;

namespace System.Drawing.Svg.Tests.Text;

/// <summary>End-to-end text rendering checks (loader, cascade, layout and painter together).</summary>
public class TextRenderTests
{
	private const string Ns = "xmlns='http://www.w3.org/2000/svg'";

	internal static Bitmap Render(string body, int width = 200, int height = 100)
	{
		SvgDocument doc = SvgDocument.Parse($"<svg {Ns} width='{width}' height='{height}'>{body}</svg>");
		return doc.ToBitmap(width, height, new SvgRenderOptions { Background = Color.White });
	}

	private static bool IsRed(Color c) => c.R > 200 && c.G < 60 && c.B < 60;

	private static bool IsBlue(Color c) => c.B > 200 && c.R < 60 && c.G < 60;

	/// <summary>Counts the red and blue pixels of a row between two columns.</summary>
	private static (int Red, int Blue) CountRow(Bitmap bitmap, int y, int x0, int x1)
	{
		int red = 0, blue = 0;
		for (int x = x0; x < x1; x++)
		{
			Color c = bitmap.GetPixel(x, y);
			red += IsRed(c) ? 1 : 0;
			blue += IsBlue(c) ? 1 : 0;
		}

		return (red, blue);
	}

	/// <summary>The row with the most red pixels (the decoration line).</summary>
	private static int FindRedRow(Bitmap bitmap)
	{
		int best = -1, bestCount = 0;
		for (int y = 0; y < bitmap.Height; y++)
		{
			int count = CountRow(bitmap, y, 0, bitmap.Width).Red;
			if (count > bestCount)
			{
				best = y;
				bestCount = count;
			}
		}

		return best;
	}

	[Fact]
	public void LineThroughPaintsOverTheGlyphs()
	{
		using Bitmap b = Render(
			"<text x='10' y='70' font-family='DejaVu Sans' font-size='60' fill='red' text-decoration='line-through'>" +
			"<tspan fill='blue'>HHH</tspan></text>");

		int row = FindRedRow(b);
		Assert.True(row > 0);

		// The H stems cross the line: line-through covers them.
		(int red, int blue) = CountRow(b, row, 12, 120);
		Assert.True(red > 100, "red " + red);
		Assert.Equal(0, blue);
	}

	[Fact]
	public void UnderlinePaintsUnderTheGlyphs()
	{
		using Bitmap b = Render(
			"<text x='10' y='50' font-family='DejaVu Sans' font-size='60' fill='red' text-decoration='underline'>" +
			"<tspan fill='blue'>ppp</tspan></text>");

		int row = FindRedRow(b);
		Assert.True(row > 50);

		// The p descenders cross the underline and stay on top of it.
		(int red, int blue) = CountRow(b, row, 12, 120);
		Assert.True(red > 30, "red " + red);
		Assert.True(blue > 6, "blue " + blue);
	}
}
