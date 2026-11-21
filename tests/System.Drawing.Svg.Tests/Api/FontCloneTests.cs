// Copyright (c) Ice Tea Group LLC.

using Xunit;

namespace System.Drawing.Svg.Tests.Api;

/// <summary>
/// <see cref="Font.Clone"/> copies every attribute of the font, as GDI+ does.
/// </summary>
public class FontCloneTests
{
	[Theory]
	[InlineData(FontStyle.Bold)]
	[InlineData(FontStyle.Italic | FontStyle.Underline)]
	[InlineData(FontStyle.Bold | FontStyle.Italic | FontStyle.Underline | FontStyle.Strikeout)]
	public void CloneKeepsStyleSizeUnitCharSetAndVerticalFlag(FontStyle style)
	{
		using Font font = new("DejaVu Sans", 13.5f, style, GraphicsUnit.Pixel, 2, true);
		using Font clone = (Font)font.Clone();

		Assert.NotSame(font, clone);
		Assert.Equal(style, clone.Style);
		Assert.Equal(13.5f, clone.Size);
		Assert.Equal(GraphicsUnit.Pixel, clone.Unit);
		Assert.Equal(font.GdiCharSet, clone.GdiCharSet);
		Assert.Equal(font.GdiVerticalFont, clone.GdiVerticalFont);
		Assert.True(clone.GdiVerticalFont);
		Assert.Equal(font.Name, clone.Name);
		Assert.Equal(font.OriginalFontName, clone.OriginalFontName);
		Assert.Equal(font, clone);
	}

	[Fact]
	public void CloneOfASystemFontKeepsItsName()
	{
		Font system = SystemFonts.CaptionFont!;
		using Font clone = (Font)system.Clone();
		Assert.Equal(system.Style, clone.Style);
		Assert.Equal(system.IsSystemFont, clone.IsSystemFont);
		Assert.Equal(system.SystemFontName, clone.SystemFontName);
	}
}
