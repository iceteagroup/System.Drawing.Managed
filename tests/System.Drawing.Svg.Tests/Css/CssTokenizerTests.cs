// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Css;
using Xunit;

namespace System.Drawing.Svg.Tests.Css;

public class CssTokenizerTests
{
	[Fact]
	public void CommentsAreDropped()
	{
		CssToken[] tokens = Significant("a/* x */b /* unterminated");
		Assert.Equal(new[] { CssTokenType.Ident, CssTokenType.Ident }, Types(tokens));
		Assert.Equal("a", tokens[0].Value);
		Assert.Equal("b", tokens[1].Value);
	}

	[Theory]
	[InlineData(@"\72 ed", "red")]
	[InlineData(@"\000072ed", "red")]
	[InlineData(@"r\65 d", "red")]
	[InlineData(@"\31 23", "123")]
	[InlineData(@"a\:b", "a:b")]
	[InlineData(@"\0", "�")]
	[InlineData(@"\110000", "�")]
	[InlineData(@"\D800", "�")]
	[InlineData(@"\1F600", "\U0001F600")]
	public void IdentEscapes(string css, string expected)
	{
		CssToken token = Significant(css).Single();
		Assert.Equal(CssTokenType.Ident, token.Type);
		Assert.Equal(expected, token.Value);
	}

	[Fact]
	public void Strings()
	{
		CssToken[] tokens = Significant("\"a\\\"b\" 'c\\\nd' \"e\\66\"");
		Assert.All(tokens, t => Assert.Equal(CssTokenType.String, t.Type));
		Assert.Equal("a\"b", tokens[0].Value);
		Assert.Equal("cd", tokens[1].Value);
		Assert.Equal("ef", tokens[2].Value);
	}

	[Fact]
	public void NewlineInStringMakesBadString()
	{
		CssToken[] tokens = Significant("\"abc\ndef");
		Assert.Equal(CssTokenType.BadString, tokens[0].Type);
		Assert.Equal(CssTokenType.Ident, tokens[1].Type);
		Assert.Equal("def", tokens[1].Value);
	}

	[Fact]
	public void UnterminatedStringAtEofIsAString()
	{
		Assert.Equal(CssTokenType.String, Significant("'abc").Single().Type);
	}

	[Theory]
	[InlineData("url(a.svg#x)", "Url", "a.svg#x")]
	[InlineData("url(  a.svg  )", "Url", "a.svg")]
	[InlineData("URL(a)", "Url", "a")]
	[InlineData(@"url(a\)b)", "Url", "a)b")]
	[InlineData("url()", "Url", "")]
	[InlineData("url(a b)", "BadUrl", "")]
	[InlineData("url(a\"b)", "BadUrl", "")]
	[InlineData("url(a(b)", "BadUrl", "")]
	public void UnquotedUrls(string css, string typeName, string value)
	{
		var type = Enum.Parse<CssTokenType>(typeName);
		CssToken token = Significant(css).Single();
		Assert.Equal(type, token.Type);
		Assert.Equal(value, token.Value);
	}

	[Fact]
	public void BadUrlConsumesUpToTheParenthesis()
	{
		CssToken[] tokens = Significant("url(a b\\) c) d");
		Assert.Equal(new[] { CssTokenType.BadUrl, CssTokenType.Ident }, Types(tokens));
		Assert.Equal("d", tokens[1].Value);
	}

	[Fact]
	public void QuotedUrlIsAFunction()
	{
		CssToken[] tokens = Significant("url( \"a b\" )");
		Assert.Equal(new[] { CssTokenType.Function, CssTokenType.String, CssTokenType.RightParen }, Types(tokens));
		Assert.Equal("url", tokens[0].Value);
		Assert.Equal("a b", tokens[1].Value);
	}

	[Theory]
	[InlineData("12", "Number", 12, "", true)]
	[InlineData("+.5", "Number", 0.5, "", false)]
	[InlineData("-1.5e-2", "Number", -0.015, "", false)]
	[InlineData("1E3", "Number", 1000, "", false)]
	[InlineData("1e3px", "Dimension", 1000, "px", false)]
	[InlineData("1em", "Dimension", 1, "em", true)]
	[InlineData("1e", "Dimension", 1, "e", true)]
	[InlineData("1e+px", "Dimension", 1, "e", true)]
	[InlineData("2.5ex", "Dimension", 2.5, "ex", false)]
	[InlineData("12%", "Percentage", 12, "", true)]
	[InlineData("10\\70x", "Dimension", 10, "px", true)]
	[InlineData("3-n", "Dimension", 3, "-n", true)]
	public void Numbers(string css, string typeName, double value, string unit, bool integer)
	{
		var type = Enum.Parse<CssTokenType>(typeName);
		CssToken token = Significant(css).First();
		Assert.Equal(type, token.Type);
		Assert.Equal(value, token.Number, 9);
		Assert.Equal(unit, token.Value);
		Assert.Equal(integer, token.Flag);
	}

	[Fact]
	public void NumberTextIsKept()
	{
		Assert.Equal("+.50", Significant("+.50").Single().NumberText);
	}

	[Fact]
	public void CdoAndCdc()
	{
		Assert.Equal(new[] { CssTokenType.Cdo, CssTokenType.Ident, CssTokenType.Cdc }, Types(Significant("<!-- a -->")));
	}

	[Theory]
	[InlineData("--foo", "Ident")]
	[InlineData("-foo", "Ident")]
	[InlineData("-1", "Number")]
	[InlineData("-", "Delim")]
	[InlineData("-->", "Cdc")]
	[InlineData("@media", "AtKeyword")]
	[InlineData("@", "Delim")]
	[InlineData("\\", "Delim")]
	public void IdentStarts(string css, string typeName)
	{
		var type = Enum.Parse<CssTokenType>(typeName);
		Assert.Equal(type, Significant(css).First().Type);
	}

	[Fact]
	public void HashTypeFlag()
	{
		CssToken id = Significant("#abc").Single();
		CssToken unrestricted = Significant("#123").Single();
		Assert.Equal(CssTokenType.Hash, id.Type);
		Assert.True(id.Flag);
		Assert.Equal("abc", id.Value);
		Assert.Equal(CssTokenType.Hash, unrestricted.Type);
		Assert.False(unrestricted.Flag);
		Assert.Equal(CssTokenType.Delim, Significant("# a").First().Type);
	}

	[Fact]
	public void PunctuationAndWhitespace()
	{
		CssToken[] tokens = CssTokenizer.Tokenize("a{b:c;d,e}[f](g)").ToArray();
		Assert.Equal(
			new[]
			{
				CssTokenType.Ident, CssTokenType.LeftBrace, CssTokenType.Ident, CssTokenType.Colon, CssTokenType.Ident, CssTokenType.Semicolon,
				CssTokenType.Ident, CssTokenType.Comma, CssTokenType.Ident, CssTokenType.RightBrace, CssTokenType.LeftBracket, CssTokenType.Ident,
				CssTokenType.RightBracket, CssTokenType.LeftParen, CssTokenType.Ident, CssTokenType.RightParen, CssTokenType.EndOfFile,
			},
			Types(tokens));
		Assert.Equal(new[] { CssTokenType.Ident, CssTokenType.Whitespace, CssTokenType.Ident, CssTokenType.EndOfFile }, Types(CssTokenizer.Tokenize("a \r\n\f\t b").ToArray()));
	}

	[Fact]
	public void NulIsReplaced()
	{
		Assert.Equal("a�b", Significant("a\0b").Single().Value);
	}

	[Fact]
	public void FunctionToken()
	{
		CssToken[] tokens = Significant("rgb(1,2,3)");
		Assert.Equal(CssTokenType.Function, tokens[0].Type);
		Assert.Equal("rgb", tokens[0].Value);
	}

	[Fact]
	public void HugeInputDoesNotFail()
	{
		string css = new string('(', 100_000) + new string('"', 3) + "\\";
		Assert.NotEmpty(CssTokenizer.Tokenize(css));
	}

	private static CssToken[] Significant(string css)
		=> CssTokenizer.Tokenize(css).Where(t => t.Type != CssTokenType.Whitespace && t.Type != CssTokenType.EndOfFile).ToArray();

	private static CssTokenType[] Types(CssToken[] tokens) => tokens.Select(t => t.Type).ToArray();
}
