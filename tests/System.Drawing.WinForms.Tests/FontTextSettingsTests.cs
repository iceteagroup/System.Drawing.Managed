// Copyright (c) Ice Tea Group LLC.

using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>Font.Weight, Font.LetterSpacing and Font.LineHeight.</summary>
public sealed class FontTextSettingsTests
{
	private const string Text = "Hamburgefonts AV 123";

	private static readonly string Sans = Concurrency.TestFamilies.Sans;

	private static StringFormat Typographic => new(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.MeasureTrailingSpaces };

	[Fact]
	public void UnsetValuesComeFromTheFont()
	{
		using Font regular = new(Sans, 12F), bold = new(Sans, 12F, FontStyle.Bold);
		Assert.Equal((400, 700), (regular.Weight, bold.Weight));
		Assert.Equal(0F, regular.LetterSpacing);
		Assert.Equal(regular.GetHeight(96F) / 16F, regular.LineHeight, 4);
		Assert.Equal(new Font(Sans, 12F), regular);
	}

	[Fact]
	public void ValuesAreValidated()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new Font(Sans, 12F) { Weight = 0 });
		Assert.Throws<ArgumentOutOfRangeException>(() => new Font(Sans, 12F) { Weight = 1001 });
		Assert.Throws<ArgumentOutOfRangeException>(() => new Font(Sans, 12F) { LetterSpacing = float.NaN });
		Assert.Throws<ArgumentOutOfRangeException>(() => new Font(Sans, 12F) { LineHeight = 0F });
	}

	[Fact]
	public void EqualityCloneAndPrototype()
	{
		using Font plain = new(Sans, 12F);
		using Font set = new(Sans, 12F) { Weight = 600, LetterSpacing = 1F, LineHeight = 1.5F };
		using Font clone = (Font)set.Clone();
		Assert.NotEqual(plain, set);
		Assert.NotEqual(plain, new Font(Sans, 12F) { Weight = 400 });
		Assert.NotEqual(plain, new Font(Sans, 12F) { LetterSpacing = 1F });
		Assert.NotEqual(plain, new Font(Sans, 12F) { LineHeight = 1.5F });
		Assert.Equal(set, clone);
		Assert.Equal(set.GetHashCode(), clone.GetHashCode());

		using Font underlined = new(set, FontStyle.Underline), bold = new(set, FontStyle.Bold);
		Assert.Equal((600, 1F, 1.5F), (underlined.Weight, underlined.LetterSpacing, underlined.LineHeight));
		Assert.Equal((700, 1F, 1.5F), (bold.Weight, bold.LetterSpacing, bold.LineHeight));

		using Font larger = new Font(set.FontFamily, 24F).CopyTextSettings(set);
		Assert.Equal((600, 2F, 1.5F), (larger.Weight, larger.LetterSpacing, larger.LineHeight));
	}

	[Theory]
	[InlineData(TextLayoutMode.Gdi)]
	[InlineData(TextLayoutMode.Css)]
	public void LetterSpacingWidensTheText(TextLayoutMode mode)
	{
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TextLayoutMode = mode;
		using Font plain = new(Sans, 12F), spaced = new(Sans, 12F) { LetterSpacing = 1.5F };
		using StringFormat format = Typographic;
		float width = g.MeasureString(Text, plain, 0, format).Width;

		// 1.5 pt are 2 px after each of the characters.
		Assert.Equal(width + (2F * Text.Length), g.MeasureString(Text, spaced, 0, format).Width, 1F);
		if (mode == TextLayoutMode.Gdi)
		{
			// The default format pads and tracks the text; the spacing is added as it is.
			Assert.Equal(g.MeasureString(Text, plain).Width + (2F * Text.Length), g.MeasureString(Text, spaced).Width, 0.05F);
		}
	}

	[Theory]
	[InlineData(TextRenderingHint.SystemDefault)]
	[InlineData(TextRenderingHint.AntiAlias)]
	[InlineData(TextRenderingHint.ClearTypeGridFit)]
	[InlineData(TextRenderingHint.SingleBitPerPixelGridFit)]
	public void TextIsDrawnAsWideAsMeasured(TextRenderingHint hint)
	{
		using Font plain = new(Sans, 12F), spaced = new(Sans, 12F) { LetterSpacing = 1.875F };
		int extra = InkWidth(spaced, hint) - InkWidth(plain, hint);

		// 2.5 px after each character; that of the last one has no ink.
		Assert.InRange(extra, (2.5 * (Text.Length - 1)) - 2, (2.5 * (Text.Length - 1)) + 2);
	}

	[Fact]
	public void CharacterRangesFollowTheSpacing()
	{
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TextRenderingHint = TextRenderingHint.AntiAlias;
		using Font plain = new(Sans, 16F, GraphicsUnit.Pixel), spaced = new(Sans, 16F, GraphicsUnit.Pixel) { LetterSpacing = 3F };
		using StringFormat format = Typographic;
		format.SetMeasurableCharacterRanges([new CharacterRange(4, 1)]);
		RectangleF a = g.MeasureCharacterRanges(Text, plain, new RectangleF(0, 0, 1000, 100), format)[0].GetBounds(g);
		RectangleF b = g.MeasureCharacterRanges(Text, spaced, new RectangleF(0, 0, 1000, 100), format)[0].GetBounds(g);
		Assert.Equal(a.X + 12F, b.X, 0.05F);
		Assert.Equal(a.Width + 3F, b.Width, 0.05F);
	}

	[Theory]
	[InlineData(TextLayoutMode.Gdi)]
	[InlineData(TextLayoutMode.Css)]
	public void LineHeightIsAMultipleOfTheSize(TextLayoutMode mode)
	{
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TextLayoutMode = mode;
		using Font font = new(Sans, 12F) { LineHeight = 2F };
		using StringFormat format = Typographic;
		Assert.Equal(32F, font.GetHeight(96F));
		Assert.Equal(64F, font.GetHeight(192F));
		Assert.Equal(32F, g.MeasureString("Hx", font, 0, format).Height, 0.01F);
		Assert.Equal(96F, g.MeasureString("Hx\nHx\nHx", font, 0, format).Height, 0.01F);
	}

	[Fact]
	public void TextIsCenteredInTheLine()
	{
		using Font plain = new(Sans, 20F, GraphicsUnit.Pixel), tall = new(Sans, 20F, GraphicsUnit.Pixel) { LineHeight = 3F };
		Rectangle a = Ink("H\nH", plain, TextRenderingHint.AntiAlias), b = Ink("H\nH", tall, TextRenderingHint.AntiAlias);
		int cell = (int)TextMeasurer.MeasureString("H", plain, 0, StringFormat.GenericTypographic).Height;
		Assert.InRange(b.Top - a.Top, ((60 - cell) / 2) - 1, ((60 - cell) / 2) + 1);
		Assert.InRange(b.Height - a.Height, 60 - plain.Height - 1, 60 - plain.Height + 1);
	}

	[Fact]
	public void CssOptionsWinOverTheFont()
	{
		using Font font = new(Sans, 16F, GraphicsUnit.Pixel) { LetterSpacing = 5F, LineHeight = 3F };
		using Font plain = new(Sans, 16F, GraphicsUnit.Pixel);
		CssTextOptions options = new() { LetterSpacing = 1F, LineHeight = CssLineHeight.FromNumber(1.25F) };
		Assert.Equal(CssTextMeasurer.Measure(Text, plain, options: options).Width, CssTextMeasurer.Measure(Text, font, options: options).Width);
		Assert.Equal(20F, CssTextMeasurer.Measure(Text, font, options: options).Height);
		Assert.Equal(48F, CssTextMeasurer.Measure(Text, font).Height);
	}

	[Fact]
	public void TheFontMeasuresLikeTheSameCssOptions()
	{
		using Font font = new(Sans, 12F) { LetterSpacing = 0.75F, LineHeight = 1.4F };
		using Font plain = new(Sans, 12F);
		CssTextMetrics a = CssTextMeasurer.Measure(Text + " " + Text, font, 150F);
		CssTextMetrics b = CssTextMeasurer.Measure(Text + " " + Text, plain, 150F, new CssTextOptions { LetterSpacing = 1F, LineHeight = CssLineHeight.FromNumber(1.4F) });
		Assert.Equal((b.Width, b.Height, b.Lines.Count), (a.Width, a.Height, a.Lines.Count));
	}

	[Fact]
	public void WeightSelectsTheBoldFace()
	{
		using Font regular = new(Sans, 12F), bold = new(Sans, 12F, FontStyle.Bold);
		using Font heavy = new(Sans, 12F) { Weight = 700 }, light = new(Sans, 12F, FontStyle.Bold) { Weight = 400 };
		Assert.Same(bold.Face, heavy.Face);
		Assert.Same(regular.Face, light.Face);
		Assert.Equal(TextMeasurer.MeasureString(Text, bold), TextMeasurer.MeasureString(Text, heavy));
		Assert.False(new Font(Sans, 12F) { Weight = 500 }.SimulateBold);
	}

	[Fact]
	public void WeightVariesAVariableFont()
	{
		using PrivateFontCollection fonts = new();
		byte[] data = Engine.Tests.Text.OpenType.TestVariableFont.Build("Weight Var");
		unsafe
		{
			fixed (byte* p = data)
			{
				fonts.AddMemoryFont((IntPtr)p, data.Length);
			}
		}

		FontFamily family = fonts.Families[0];
		using Font plain = new(family, 20F), medium = new(family, 20F) { Weight = 650 };

		// One axis, wght 100 to 900: any weight of it, not only those of the named instances.
		Assert.Null(plain.Face.Face.Design is [400F] ? null : plain.Face.Face.Design);
		Assert.Equal([650F], medium.Face.Face.Design!);
		Assert.False(medium.SimulateBold);
		using StringFormat format = Typographic;
		Assert.True(TextMeasurer.MeasureString("A", medium, 0, format).Width > TextMeasurer.MeasureString("A", plain, 0, format).Width);
	}

	[Theory]
	[InlineData("en-US")]
	[InlineData("it-IT")]
	[InlineData("vi-VN")]
	public void ConverterKeepsTheValues(string name)
	{
		CultureInfo culture = new(name);
		FontConverter converter = new();
		Font[] fonts =
		[
			new(Sans, 8.25F, FontStyle.Bold | FontStyle.Italic) { Weight = 600, LetterSpacing = -0.5F, LineHeight = 1.25F },
			new(Sans, 8.25F) { LetterSpacing = 0.5F },
			new(Sans, 8.25F, FontStyle.Underline) { LineHeight = 1.5F },
			new(Sans, 9F) { Weight = 300 },
			new(Sans, 9F, FontStyle.Bold),
		];
		foreach (Font font in fonts)
		{
			string text = converter.ConvertToString(null, culture, font)!;
			Assert.Equal(font, converter.ConvertFromString(null, culture, text));
		}

		Assert.DoesNotContain("weight", converter.ConvertToString(null, culture, fonts[4]));
		Assert.Throws<ArgumentException>(() => converter.ConvertFromString(null, CultureInfo.InvariantCulture, Sans + ", 9pt, weight=2000"));
		Assert.Throws<ArgumentException>(() => converter.ConvertFromString(null, CultureInfo.InvariantCulture, Sans + ", 9pt, lineHeight=x"));
	}

	[Fact]
	public void ConverterPropertiesStayUnset()
	{
		FontConverter converter = new();
		using Font plain = new(Sans, 9F), set = new(Sans, 9F) { Weight = 600, LineHeight = 1.5F };
		foreach (Font font in (Font[])[plain, set])
		{
			var values = new System.Collections.Hashtable();
			foreach (PropertyDescriptor property in converter.GetProperties(null, font, null)!)
			{
				values[property.Name] = property.GetValue(font);
			}

			Assert.Equal(font, converter.CreateInstance(null, values));
		}

		PropertyDescriptorCollection own = TypeDescriptor.GetProperties(typeof(Font));
		Assert.False(own["Weight"]!.ShouldSerializeValue(plain));
		Assert.True(own["Weight"]!.ShouldSerializeValue(set));
		Assert.False(own["LetterSpacing"]!.ShouldSerializeValue(set));
		Assert.True(own["LineHeight"]!.ShouldSerializeValue(set));
		Assert.True(own["Weight"]!.IsReadOnly);
	}

	[Fact]
	public void MetafilesKeepTheSettings()
	{
		using Font font = new(Sans, 20F, GraphicsUnit.Pixel) { Weight = 700, LetterSpacing = 4F, LineHeight = 2F };
		using Bitmap expected = new(400, 100), actual = new(400, 100);
		using (Graphics g = Graphics.FromImage(expected))
		{
			g.Clear(Color.White);
			g.DrawString("Hi there\nyou", font, Brushes.Black, 5, 5);
		}

		using MemoryStream stream = new();
		using (Metafile file = new(stream, IntPtr.Zero, new Rectangle(0, 0, 400, 100), MetafileFrameUnit.Pixel, EmfType.EmfPlusOnly))
		using (Graphics g = Graphics.FromImage(file))
		{
			g.DrawString("Hi there\nyou", font, Brushes.Black, 5, 5);
		}

		stream.Position = 0;
		using (Metafile file = new(stream))
		using (Graphics g = Graphics.FromImage(actual))
		{
			g.Clear(Color.White);
			g.DrawImage(file, new Rectangle(0, 0, 400, 100));
		}

		Rectangle a = InkBounds(expected), b = InkBounds(actual);
		Assert.InRange(b.Width, a.Width - 3, a.Width + 3);
		Assert.InRange(b.Height, a.Height - 3, a.Height + 3);
	}

	private static int InkWidth(Font font, TextRenderingHint hint) => Ink(Text, font, hint).Width;

	private static Rectangle Ink(string text, Font font, TextRenderingHint hint)
	{
		using Bitmap bitmap = new(500, 200);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.White);
			g.TextRenderingHint = hint;
			g.DrawString(text, font, Brushes.Black, 4, 4, StringFormat.GenericTypographic);
		}

		return InkBounds(bitmap);
	}

	private static Rectangle InkBounds(Bitmap bitmap)
	{
		int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				if (bitmap.GetPixel(x, y).G < 160)
				{
					(left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
				}
			}
		}

		return right < 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
	}

	[Fact]
	public void ConstructorSetsTheValues_ZeroLeavesThemUnset()
	{
		using Font set = new(Sans, 12F, FontStyle.Italic, GraphicsUnit.Point, 1, false, 600, 0.5F, 1.5F);
		Assert.Equal(new Font(Sans, 12F, FontStyle.Italic) { Weight = 600, LetterSpacing = 0.5F, LineHeight = 1.5F }, set);
		Assert.Equal(new Font(Sans, 12F), new Font(Sans, 12F, FontStyle.Regular, GraphicsUnit.Point, 1, false, 0, 0F, 0F));
		Assert.Throws<ArgumentOutOfRangeException>(() => new Font(Sans, 12F, FontStyle.Regular, GraphicsUnit.Point, 1, false, 1001, 0F, 0F));
		Assert.Throws<ArgumentOutOfRangeException>(() => new Font(Sans, 12F, FontStyle.Regular, GraphicsUnit.Point, 1, false, 0, float.NaN, 0F));
		Assert.Throws<ArgumentOutOfRangeException>(() => new Font(Sans, 12F, FontStyle.Regular, GraphicsUnit.Point, 1, false, 0, 0F, -1F));
	}

	public static TheoryData<Font, int> Descriptors => new()
	{
		{ new Font(Sans, 12F), 2 },
		{ new Font(Sans, 12F, FontStyle.Bold), 3 },
		{ new Font(Sans, 12F, GraphicsUnit.Pixel), 4 },
		{ new Font(Sans, 12F, FontStyle.Bold, GraphicsUnit.Point, 177), 5 },
		{ new Font(Sans, 12F, FontStyle.Regular, GraphicsUnit.Point, 1, true), 6 },
		{ new Font(Sans, 12F) { Weight = 600 }, 9 },
		{ new Font(Sans, 12F) { LetterSpacing = 0.5F }, 9 },
		{ new Font(Sans, 12F, FontStyle.Bold, GraphicsUnit.Pixel, 177, true) { LineHeight = 1.5F }, 9 },
	};

	[Theory]
	[MemberData(nameof(Descriptors))]
	public void InstanceDescriptorIsTheShortestConstructorThatKeepsTheFont(Font font, int count)
	{
		InstanceDescriptor descriptor = (InstanceDescriptor)new FontConverter().ConvertTo(font, typeof(InstanceDescriptor))!;
		Assert.Equal(count, descriptor.Arguments.Count);
		using Font copy = (Font)descriptor.Invoke()!;
		Assert.Equal(font, copy);
		Assert.Equal((font.GdiCharSet, font.GdiVerticalFont), (copy.GdiCharSet, copy.GdiVerticalFont));
	}

	[Fact]
	public void ConverterKeepsTheFamilyThatIsNotInstalled()
	{
		const string Missing = "No Such Family";
		FontConverter converter = new();
		using Font font = new(Missing, 12F, FontStyle.Bold);
		Assert.NotEqual(Missing, font.Name);
		Assert.Equal(Missing + ", 12pt, style=Bold", converter.ConvertToInvariantString(font));
		Assert.Equal(Missing, ((InstanceDescriptor)converter.ConvertTo(font, typeof(InstanceDescriptor))!).Arguments.Cast<object>().First());

		PropertyDescriptorCollection properties = converter.GetProperties(font)!;
		Assert.Equal(Missing, properties["Name"]!.GetValue(font));
		Hashtable values = [];
		foreach (PropertyDescriptor property in properties)
		{
			values[property.Name] = property.GetValue(font);
		}

		values["Size"] = 14F;
		using Font larger = (Font)converter.CreateInstance(values)!;
		Assert.Equal((Missing, 14F, FontStyle.Bold), (larger.OriginalFontName, larger.Size, larger.Style));
	}

	[Fact]
	public void ConverterWritesTheNameOfAnInstalledFamily()
	{
		using Font font = new(Sans.ToUpperInvariant(), 12F);
		Assert.Equal(Sans + ", 12pt", new FontConverter().ConvertToInvariantString(font));
	}
}
