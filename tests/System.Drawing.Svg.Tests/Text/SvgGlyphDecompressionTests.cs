// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Text;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace System.Drawing.Svg.Tests.Text;

/// <summary>
/// The gzip-compressed (SVGZ) documents of an OpenType <c>SVG</c> table: a bomb is not inflated past the SVG input
/// limit, and corrupt data is an empty document, not an exception.
/// </summary>
public class SvgGlyphDecompressionTests
{
	private const string Document = "<svg xmlns=\"http://www.w3.org/2000/svg\"><g id=\"glyph1\"><rect width=\"10\" height=\"10\"/></g></svg>";

	[Fact]
	public void ADocumentWithinTheLimitIsLoaded()
	{
		Assert.NotNull(SvgGlyphRenderer.Instance.Load(Gzip(Encoding.UTF8.GetBytes(Document))));
	}

	[Fact]
	public void ABombIsNotInflatedPastTheInputLimit()
	{
		// 40 MB of spaces: a few dozen KB gzip-compressed, over the 32 MB limit of the SVG loader.
		byte[] spaces = new byte[40 << 20];
		Array.Fill(spaces, (byte)' ');
		byte[] bomb = Gzip(spaces);
		Assert.True(bomb.Length < 1 << 20);
		Assert.Null(SvgGlyphRenderer.Instance.Load(bomb));
	}

	[Fact]
	public void CorruptAndTruncatedDataIsAnEmptyDocument()
	{
		byte[] gzip = Gzip(Encoding.UTF8.GetBytes(Document));
		Assert.Null(SvgGlyphRenderer.Instance.Load(gzip.AsMemory(0, gzip.Length - 12)));
		byte[] corrupt = (byte[])gzip.Clone();
		corrupt[corrupt.Length / 2] ^= 0xFF;
		Assert.Null(SvgGlyphRenderer.Instance.Load(corrupt));
		Assert.Null(SvgGlyphRenderer.Instance.Load(new byte[] { 0x1F, 0x8B, 8, 0, 0, 0, 0, 0, 0, 0, 1 }));
	}

	private static byte[] Gzip(byte[] data)
	{
		using var output = new MemoryStream();
		using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
		{
			gzip.Write(data, 0, data.Length);
		}

		return output.ToArray();
	}
}
