// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Concurrency;
using System.Drawing.Text;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary><see cref="TextMeasurer"/> against <c>Graphics.MeasureString</c>.</summary>
public class TextMeasurerTests
{
	private static readonly string Family = RegisterFamily();

	private static readonly string?[] Texts =
	[
		null,
		string.Empty,
		"Hello",
		"The quick brown fox jumps over the lazy dog",
		"two  spaces\tand tabs  ",
		"line\nfeeds\r\n\n&more",
		"Supercalifragilisticexpialidocious",
	];

	public static TheoryData<float, float, GraphicsUnit> Cases()
	{
		TheoryData<float, float, GraphicsUnit> data = [];
		foreach (float dpi in new[] { 72F, 96F, 120F, 144F, 300F })
		{
			data.Add(dpi, 9F, GraphicsUnit.Point);
			data.Add(dpi, 13.5F, GraphicsUnit.Pixel);
			data.Add(dpi, 13.5F, GraphicsUnit.World);
			data.Add(dpi, 5F, GraphicsUnit.Millimeter);
			data.Add(dpi, 0.2F, GraphicsUnit.Inch);
			data.Add(dpi, 50F, GraphicsUnit.Document);
		}

		return data;
	}

	[Theory]
	[MemberData(nameof(Cases))]
	public void MeasuresLikeAGraphics(float dpi, float size, GraphicsUnit unit)
	{
		using Bitmap bitmap = new(1, 1);
		bitmap.SetResolution(dpi, dpi);
		using Graphics g = Graphics.FromImage(bitmap);
		using Font font = new(Family, size, FontStyle.Bold, unit);
		using StringFormat trimmed = new(StringFormatFlags.LineLimit) { Trimming = StringTrimming.EllipsisWord, HotkeyPrefix = HotkeyPrefix.Show };
		foreach (StringFormat? format in new[] { null, StringFormat.GenericTypographic, trimmed })
		{
			foreach (string? text in Texts)
			{
				Assert.Equal(g.MeasureString(text, font, 0, format), TextMeasurer.MeasureString(text, font, format: format, dpi: dpi));
				Assert.Equal(g.MeasureString(text, font, 90, format), TextMeasurer.MeasureString(text, font, 90, format, dpi));

				SizeF area = new(90.5F, 40);
				SizeF expected = g.MeasureString(text, font, area, format, out int characters, out int lines);
				Assert.Equal(expected, TextMeasurer.MeasureString(text, font, area, format, dpi));
				Assert.Equal(expected, TextMeasurer.MeasureString(text, font, area, format, out int fitted, out int filled, dpi));
				Assert.Equal((characters, lines), (fitted, filled));
			}
		}
	}

	[Fact]
	public void DefaultsToTheResolutionOfANewBitmap()
	{
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		using Font font = new(Family, 9F);
		SizeF size = TextMeasurer.MeasureString("Hello", font);
		Assert.True(size.Width > 0 && size.Height > 0);
		Assert.Equal(g.MeasureString("Hello", font), size);
		Assert.NotEqual(size, TextMeasurer.MeasureString("Hello", font, dpi: 144));
	}

	[Fact]
	public void TheHintAndTheTransformationDoNotChangeMeasureString()
	{
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		using Font font = new(Family, 9F);
		g.ScaleTransform(1.37F, 1.37F);
		foreach (TextRenderingHint hint in Enum.GetValues<TextRenderingHint>())
		{
			g.TextRenderingHint = hint;
			Assert.Equal(g.MeasureString(Texts[3], font, 90), TextMeasurer.MeasureString(Texts[3], font, 90));
		}
	}

	[Fact]
	public void RejectsInvalidArguments()
	{
		using Font font = new(Family, 9F);
		Assert.Throws<ArgumentNullException>(() => TextMeasurer.MeasureString("a", null!));
		foreach (float dpi in new[] { 0F, -96F, float.NaN, float.PositiveInfinity })
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => TextMeasurer.MeasureString("a", font, dpi: dpi));
		}
	}

	private static string RegisterFamily()
	{
		string family = "SDM TextMeasurer Test";
		FontRegistry.AddMemoryFont(TestFontFiles.LiberationSansAs(family));
		return family;
	}
}
