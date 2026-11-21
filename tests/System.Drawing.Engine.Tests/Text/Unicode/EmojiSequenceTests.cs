// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Unicode;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.Unicode;

/// <summary>Tests of <see cref="EmojiSequence"/>: the emoji sequences the CSS layout shapes with one font.</summary>
public class EmojiSequenceTests
{
	[Theory]
	[InlineData("\U0001F600", 2, true, 0)] // grinning face: Emoji_Presentation
	[InlineData("\U0001F44D\U0001F3FD", 4, true, 0)] // thumbs up, medium skin tone
	[InlineData("\U0001F468\u200D\U0001F469\u200D\U0001F467", 8, true, 0)] // family
	[InlineData("\U0001F469\U0001F3FD\u200D\U0001F4BB", 7, true, 0)] // technologist, skin tone
	[InlineData("\U0001F3F3\uFE0F\u200D\U0001F308", 6, true, 0xFE0F)] // rainbow flag
	[InlineData("\u2764\uFE0F", 2, true, 0xFE0F)] // red heart, emoji presentation
	[InlineData("\u2764\uFE0E", 2, false, 0xFE0E)] // red heart, text presentation
	[InlineData("\U0001F1E9\U0001F1EA", 4, true, 0)] // flag of Germany
	[InlineData("1\uFE0F\u20E3", 3, true, 0xFE0F)] // keycap 1
	[InlineData("#\u20E3", 2, true, 0)] // keycap #, no variation selector
	[InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F", 14, true, 0)] // England
	public void MatchesSequences(string text, int length, bool emoji, int selector)
	{
		Assert.True(EmojiSequence.MayStart(char.ConvertToUtf32(text, 0)));
		Assert.Equal(length, EmojiSequence.Match((text + "x").AsSpan(), 0, out EmojiPresentation p, out int s));
		Assert.Equal(emoji ? EmojiPresentation.Emoji : EmojiPresentation.Text, p);
		Assert.Equal(selector, s);
	}

	[Theory]
	[InlineData("\u2764")] // a text-default pictograph alone keeps the per character fallback
	[InlineData("\u263A")]
	[InlineData("\U0001F1E9x")] // a lone regional indicator
	[InlineData("1")] // a digit that is not a keycap
	[InlineData("1\uFE0F")]
	[InlineData("a")]
	public void NoSequence(string text)
	{
		Assert.Equal(0, EmojiSequence.Match(text.AsSpan(), 0, out EmojiPresentation p, out _));
		Assert.Equal(EmojiPresentation.None, p);
	}

	[Fact]
	public void SequenceEndsAtTheFirstCodePointOutsideIt()
	{
		// A modifier only joins an emoji modifier base; ZWJ only joins another pictograph; three regional indicators
		// are a flag and a lone indicator.
		Assert.Equal(2, EmojiSequence.Match("\U0001F600\U0001F3FD".AsSpan(), 0, out _, out _));
		Assert.Equal(2, EmojiSequence.Match("\U0001F600\u200Da".AsSpan(), 0, out _, out _));
		Assert.Equal(4, EmojiSequence.Match("\U0001F1E9\U0001F1EA\U0001F1FA".AsSpan(), 0, out _, out _));
		Assert.Equal(4, EmojiSequence.Match("a\U0001F44D\U0001F3FDb".AsSpan(), 1, out _, out _));
	}

	[Fact]
	public void EmojiPresentationProperty()
	{
		Assert.True(UnicodeProperties.IsEmojiPresentation(0x1F600));
		Assert.True(UnicodeProperties.IsEmojiPresentation(0x1F44D));
		Assert.True(UnicodeProperties.IsEmojiPresentation(0x231A)); // watch
		Assert.False(UnicodeProperties.IsEmojiPresentation(0x2764)); // red heart: text by default
		Assert.False(UnicodeProperties.IsEmojiPresentation('1'));
		Assert.False(UnicodeProperties.IsEmojiPresentation('A'));

		// The new bit leaves the packed Line_Break and Extended_Pictographic values alone.
		Assert.Equal(LineBreakClass.EB, UnicodeProperties.GetLineBreakClass(0x1F44D));
		Assert.True(UnicodeProperties.IsExtendedPictographic(0x1F600));
	}
}
