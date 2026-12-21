// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Drawing.Text;
using Xunit;

namespace System.Drawing.Markup.Tests;

/// <summary>Compares what the cases look like with what Chromium shows (<c>Cases/make-references.js</c>).</summary>
public class ReferenceTests
{
	/// <summary>The most a pixel can differ, in levels, to be the same: text is antialiased differently.</summary>
	private const int SameLevels = 96;

	public static TheoryData<string, int> Names()
	{
		var data = new TheoryData<string, int>();
		foreach (MarkupCase item in MarkupCase.All())
		{
			data.Add(item.Name, item.Width);
		}

		return data;
	}

	[Theory]
	[MemberData(nameof(Names))]
	public void Case_LooksAsInChromium(string name, int width)
	{
		MarkupCase item = MarkupCase.All().Single(c => c.Name == name && c.Width == width);
		if (Environment.GetEnvironmentVariable("MARKUP_HTML") is { Length: > 0 } pages)
		{
			// For make-references.js.
			File.WriteAllText(Path.Combine(pages, $"{name}-{width}.html"), item.ToHtml());
			return;
		}

		using Bitmap actual = item.Draw();
		if (Environment.GetEnvironmentVariable("MARKUP_OUTPUT") is { Length: > 0 } output)
		{
			actual.Save(Path.Combine(output, $"{name}-{width}.png"));
		}

		using var expected = new Bitmap(item.Reference);
		Assert.InRange(actual.Height, expected.Height - 1, expected.Height + 1);
		double different = Compare(expected, actual);
		Assert.True(different < 0.004, $"{different:P2} of the pixels differ.");
	}

	/// <summary>Printers and files get the text where the screen has it.</summary>
	[Theory]
	[MemberData(nameof(Names))]
	public void Metafile_LooksAsInChromium(string name, int width)
	{
		MarkupCase item = MarkupCase.All().Single(c => c.Name == name && c.Width == width);
		using var expected = new Bitmap(item.Reference);
		using Metafile metafile = item.Record();
		using Bitmap actual = Show(metafile, expected.Size, name + "-emf");
		double different = Compare(expected, actual);
		Assert.True(different < 0.006, $"{different:P2} of the pixels differ.");
	}

	[Theory]
	[MemberData(nameof(Names))]
	public void Pdf_LooksAsInChromium(string name, int width)
	{
		MarkupCase item = MarkupCase.All().Single(c => c.Name == name && c.Width == width);
		using var expected = new Bitmap(item.Reference);
		using Metafile metafile = item.Record();
		using var stream = new MemoryStream();
		metafile.Save(stream, ImageFormat.Pdf);
		stream.Position = 0;
		using Image pdf = Image.FromStream(stream);
		using Bitmap actual = Show(pdf, expected.Size, name + "-pdf");
		double different = Compare(expected, actual);
		Assert.True(different < 0.006, $"{different:P2} of the pixels differ.");
	}

	private static Bitmap Show(Image image, Size size, string name)
	{
		var bitmap = new Bitmap(size.Width, size.Height);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		g.TextRenderingHint = TextRenderingHint.AntiAlias;
		g.DrawImage(image, new Rectangle(Point.Empty, size));
		if (Environment.GetEnvironmentVariable("MARKUP_OUTPUT") is { Length: > 0 } output)
		{
			bitmap.Save(Path.Combine(output, $"{name}-{size.Width}.png"));
		}

		return bitmap;
	}

	// The share of the pixels that are not like any of the pixels around them in the other image.
	private static double Compare(Bitmap expected, Bitmap actual)
	{
		int height = Math.Min(expected.Height, actual.Height), count = 0;
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < expected.Width; x++)
			{
				if (!IsNear(expected, actual, x, y, height) || !IsNear(actual, expected, x, y, height))
				{
					count++;
				}
			}
		}

		return (double)count / (expected.Width * height);
	}

	private static bool IsNear(Bitmap first, Bitmap second, int x, int y, int height)
	{
		Color color = first.GetPixel(x, y);
		for (int dy = -1; dy <= 1; dy++)
		{
			for (int dx = -1; dx <= 1; dx++)
			{
				if (x + dx < 0 || x + dx >= first.Width || y + dy < 0 || y + dy >= height)
				{
					continue;
				}

				Color other = second.GetPixel(x + dx, y + dy);
				if (Math.Abs(color.R - other.R) <= SameLevels && Math.Abs(color.G - other.G) <= SameLevels && Math.Abs(color.B - other.B) <= SameLevels)
				{
					return true;
				}
			}
		}

		return false;
	}
}
