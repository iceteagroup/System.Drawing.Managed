// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Text;
using Xunit;

namespace System.Drawing.Svg.Tests.Dom;

public class DataUriTests
{
	[Fact]
	public void Base64()
	{
		DataUri uri = DataUri.Parse("data:image/PNG;base64,iVBO\n Rw0K")!;
		Assert.Equal("image/png", uri.MediaType);
		Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A }, uri.Data);
	}

	[Fact]
	public void Base64WithoutPaddingAndUrlSafeAlphabet()
	{
		Assert.Equal("ab", Encoding.ASCII.GetString(DataUri.Parse("data:;base64,YWI")!.Data));
		Assert.Equal(new byte[] { 0xFB, 0xFF }, DataUri.Parse("data:;base64,-_8=")!.Data);
	}

	[Fact]
	public void PercentEncodedText()
	{
		DataUri uri = DataUri.Parse("data:image/svg+xml;charset=utf-8,%3Csvg%20xmlns='x'%3E%E2%82%ACé</svg>")!;
		Assert.Equal("image/svg+xml", uri.MediaType);
		Assert.Equal("utf-8", uri.Charset);
		Assert.Equal("<svg xmlns='x'>€é</svg>", uri.GetText());
	}

	[Fact]
	public void Defaults()
	{
		DataUri uri = DataUri.Parse(" data:,Hello%2C%20World!")!;
		Assert.Equal("text/plain", uri.MediaType);
		Assert.Equal("Hello, World!", uri.GetText());
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("http://x/a.png")]
	[InlineData("data:image/png;base64")]
	[InlineData("data:;base64,a")]
	[InlineData("data:;base64,@@@@")]
	public void Invalid(string? text)
	{
		Assert.Null(DataUri.Parse(text));
	}

	[Fact]
	public void SizeLimit()
	{
		Assert.Null(DataUri.Parse("data:," + new string('a', 100), maxBytes: 10));
		Assert.Null(DataUri.Parse("data:;base64," + new string('A', 100), maxBytes: 10));
		Assert.NotNull(DataUri.Parse("data:,abc", maxBytes: 10));
	}

	[Fact]
	public void IsDataUri()
	{
		Assert.True(DataUri.IsDataUri("DATA:x"));
		Assert.True(DataUri.IsDataUri("  data:"));
		Assert.False(DataUri.IsDataUri("dat"));
		Assert.False(DataUri.IsDataUri("#data:"));
	}
}
