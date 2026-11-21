// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Text;
using Xunit;
using static System.Drawing.Svg.Tests.Images.SvgImageTestData;
#if NET10_0_OR_GREATER
// System.Drawing.Common 10.0 reports the GDI+ status OutOfMemory with ExternalException, 8.0 and 9.0 with OutOfMemoryException.
using StatusOutOfMemoryException = System.Runtime.InteropServices.ExternalException;
#else
using StatusOutOfMemoryException = System.OutOfMemoryException;
#endif

namespace System.Drawing.Svg.Tests.Images;

/// <summary>Content detection of SVG data by <see cref="Image.FromStream(Stream)"/> and <see cref="SvgImageSniffer"/>.</summary>
public class SvgImageDetectionTests
{
	public static TheoryData<string> SvgDocuments => new()
	{
		"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"4\" height=\"4\"/>",
		"<svg width=\"4\" height=\"4\"><rect width=\"2\" height=\"2\"/></svg>",
		"\r\n\t <svg xmlns='http://www.w3.org/2000/svg'/>",
		"<?xml version=\"1.0\" encoding=\"utf-8\" standalone=\"no\"?>\n<svg xmlns=\"http://www.w3.org/2000/svg\"/>",
		"<?xml version=\"1.0\"?><!-- a comment with <html> and <svg> --><?xml-stylesheet type=\"text/css\" href=\"a.css\"?><svg/>",
		"<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\" \"http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd\">\n<svg xmlns=\"http://www.w3.org/2000/svg\"/>",
		"<?xml version=\"1.0\"?><!DOCTYPE svg [ <!ENTITY ns_svg \"http://www.w3.org/2000/svg\"> <!-- ] > --> <?pi ]>?> <!ATTLIST svg a CDATA \"]>\"> ]><svg xmlns=\"&ns_svg;\"/>",
		"<s:svg xmlns:s=\"http://www.w3.org/2000/svg\" width=\"4\" height=\"4\"><s:rect width=\"2\" height=\"2\"/></s:svg>",
		"<svg xmlns=\"\" width=\"4\" height=\"4\"/>",
		"<svg\n  xmlns:xlink=\"http://www.w3.org/1999/xlink\"\n  xmlns = \"http://www.w3.org/2000/svg\"\n  version=\"1.1\">\n</svg>",
		"<svg data-x=\"a > b\" xmlns=\"http://www.w3.org/2000/svg\"/>",
	};

	public static TheoryData<string> OtherDocuments => new()
	{
		string.Empty,
		"   ",
		"svg",
		"hello <svg/>",
		"<html><body><svg xmlns=\"http://www.w3.org/2000/svg\"/></body></html>",
		"<!DOCTYPE html><html><svg/></html>",
		"<?xml version=\"1.0\"?><root><svg/></root>",
		"<svgx/>",
		"<sv/>",
		"<SVG/>",
		"<svg xmlns=\"urn:other\"/>",
		"<svg xmlns=\"http://www.w3.org/2000/svg/\"/>",
		"<a:svg xmlns:a=\"urn:other\"/>",
		"<a:svg/>",
		"<a:svg xmlns=\"http://www.w3.org/2000/svg\"/>",
		"<:svg/>",
		"<svg xmlns:a=\"http://www.w3.org/2000/svg\" xmlns=\"urn:x\"/>",
		"<!-- <svg/> --><x/>",
		"<!-- unterminated <svg/>",
		"<?xml version=\"1.0\"?",
		"<![CDATA[<svg/>]]>",
		"<!DOCTYPE svg [ <!ENTITY a \"<svg/>\"> ]><plist/>",
		"<!DOCTYPE svg [ <svg/>",
		"{\"svg\": \"<svg/>\"}",
		"<svg xmlns=http://www.w3.org/2000/svg/>",
	};

	[Theory]
	[MemberData(nameof(SvgDocuments))]
	public void DetectsSvg(string document)
	{
		byte[] utf8 = Encoding.UTF8.GetBytes(document);
		Assert.True(SvgImageSniffer.IsSvg(utf8));
		Assert.True(SvgImageSniffer.IsSvg(Encoding.UTF8.GetPreamble().Concat(utf8).ToArray()));
		Assert.True(SvgImageSniffer.IsSvg(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(document)).ToArray()));
		Assert.True(SvgImageSniffer.IsSvg(Encoding.BigEndianUnicode.GetPreamble().Concat(Encoding.BigEndianUnicode.GetBytes(document)).ToArray()));
		Assert.True(SvgImageSniffer.IsSvg(Gzip(utf8)));
	}

	[Theory]
	[MemberData(nameof(OtherDocuments))]
	public void DoesNotDetectOtherText(string document)
	{
		byte[] utf8 = Encoding.UTF8.GetBytes(document);
		Assert.False(SvgImageSniffer.IsSvg(utf8));
		Assert.False(SvgImageSniffer.IsSvg(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(document)).ToArray()));
		Assert.False(SvgImageSniffer.IsSvg(Gzip(utf8)));
	}

	[Theory]
	[MemberData(nameof(SvgDocuments))]
	public void FromStreamReturnsSvgImage(string document)
	{
		using Image image = Load(Encoding.UTF8.GetBytes(document));
		SvgImage svg = Assert.IsType<SvgImage>(image);
		Assert.Equal(ImageFormat.Svg, image.RawFormat);
		Assert.NotNull(svg.Document);
	}

	[Theory]
	[MemberData(nameof(OtherDocuments))]
	public void FromStreamRejectsOtherTextAsBefore(string document)
	{
		ArgumentException e = Assert.Throws<ArgumentException>(() => Load(Encoding.UTF8.GetBytes(document)));
		Assert.Equal("Parameter is not valid.", e.Message);
	}

	[Fact]
	public void DetectsUtf16WithoutByteOrderMark()
	{
		string document = "<?xml version=\"1.0\" encoding=\"UTF-16\"?><svg xmlns=\"http://www.w3.org/2000/svg\" width=\"3\" height=\"2\"/>";
		foreach (Encoding encoding in new[] { Encoding.Unicode, Encoding.BigEndianUnicode })
		{
			byte[] data = encoding.GetBytes(document);
			Assert.True(SvgImageSniffer.IsSvg(data));
			using Image image = Load(data);
			Assert.Equal(new Size(3, 2), image.Size);
		}
	}

	[Fact]
	public void LoadsEveryEncodingThroughFromStream()
	{
		string document = SvgText("width=\"7\" height=\"5\"");
		byte[][] variants =
		[
			Encoding.UTF8.GetBytes(document),
			Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(document)).ToArray(),
			Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(document)).ToArray(),
			Encoding.BigEndianUnicode.GetPreamble().Concat(Encoding.BigEndianUnicode.GetBytes(document)).ToArray(),
			Gzip(Encoding.UTF8.GetBytes(document)),
			Gzip(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(document)).ToArray()),
		];

		int[]? first = null;
		foreach (byte[] data in variants)
		{
			using Image image = Load(data);
			Assert.IsType<SvgImage>(image);
			Assert.Equal(new Size(7, 5), image.Size);
			using Bitmap bitmap = new(image);
			int[] pixels = Pixels(bitmap);
			first ??= pixels;
			Assert.Equal(first, pixels);
		}
	}

	[Fact]
	public void RawFormatsAreStillDetectedFirst()
	{
		using Bitmap source = Canvas(3, 2, Color.Red);
		foreach (ImageFormat format in new[] { ImageFormat.Png, ImageFormat.Bmp, ImageFormat.Gif, ImageFormat.Jpeg, ImageFormat.Tiff })
		{
			using MemoryStream stream = new();
			source.Save(stream, format);
			using Image image = Load(stream.ToArray());
			Assert.IsType<Bitmap>(image);
			Assert.Equal(format, image.RawFormat);
		}
	}

	[Fact]
	public void GzipOfOtherDataIsNotDetected()
	{
		using Bitmap source = Canvas(3, 2, Color.Red);
		using MemoryStream png = new();
		source.Save(png, ImageFormat.Png);
		Assert.False(SvgImageSniffer.IsSvg(Gzip(png.ToArray())));
		Assert.False(SvgImageSniffer.IsSvg(Gzip(Encoding.UTF8.GetBytes("<html/>"))));
		Assert.False(SvgImageSniffer.IsSvg([0x1F, 0x8B, 0x08, 0x00, 0x01, 0x02, 0x03]));
		Assert.Throws<ArgumentException>(() => Load(Gzip(png.ToArray())));
	}

	[Fact]
	public void TruncatedSvgIsDetectedAndReportedAsCorrupt()
	{
		byte[] data = SceneBytes;
		foreach (int length in new[] { 60, 80, 120, data.Length / 2, data.Length - 10 })
		{
			byte[] truncated = data.AsSpan(0, length).ToArray();
			Assert.True(SvgImageSniffer.IsSvg(truncated), $"length {length}");
			ArgumentException e = Assert.Throws<ArgumentException>(() => Load(truncated));
			Assert.Equal("Parameter is not valid.", e.Message);
			Assert.Throws<ArgumentException>(() => Load(Gzip(truncated)));
		}

		// truncated gzip data: the part that decompresses is examined.
		byte[] gzip = Gzip(data);
		byte[] cut = gzip.AsSpan(0, gzip.Length / 2).ToArray();
		Assert.True(SvgImageSniffer.IsSvg(cut));
		Assert.Throws<ArgumentException>(() => Load(cut));
	}

	[Fact]
	public void PrologLongerThanTheSniffLimitIsNotDetected()
	{
		string comment = "<!--" + new string('x', SvgImageSniffer.SniffLength) + "-->";
		Assert.False(SvgImageSniffer.IsSvg(Encoding.UTF8.GetBytes(comment + "<svg/>")));
		Assert.True(SvgImageSniffer.IsSvg(Encoding.UTF8.GetBytes("<!--" + new string('x', 1000) + "--><svg/>")));
	}

	[Fact]
	public void FromFileReportsCorruptSvgLikeACorruptPng()
	{
		string directory = Path.Combine(Path.GetTempPath(), "sdm-svgimage-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		try
		{
			string svg = Path.Combine(directory, "corrupt.svg");
			File.WriteAllText(svg, "<svg xmlns=\"http://www.w3.org/2000/svg\"><rect></svg>");
			string png = Path.Combine(directory, "corrupt.png");
			File.WriteAllBytes(png, [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3]);

			Exception pngError = Assert.ThrowsAny<Exception>(() => Image.FromFile(png));
			Exception svgError = Assert.ThrowsAny<Exception>(() => Image.FromFile(svg));
			Assert.IsType<StatusOutOfMemoryException>(pngError);
			Assert.IsType<StatusOutOfMemoryException>(svgError);

			// the Bitmap constructors and the SvgImage constructors report ArgumentException, as for other images.
			Assert.Throws<ArgumentException>(() => new Bitmap(svg));
			Assert.Throws<ArgumentException>(() => new SvgImage(svg));

			// an extension says nothing: a valid SVG named .png loads as SVG, a PNG named .svg as PNG.
			string named = Path.Combine(directory, "drawing.png");
			File.WriteAllText(named, SvgText("width=\"5\" height=\"6\""));
			using (Image image = Image.FromFile(named))
			{
				Assert.IsType<SvgImage>(image);
				Assert.Equal(new Size(5, 6), image.Size);
			}

			using Bitmap source = Canvas(2, 2, Color.Blue);
			string pngNamedSvg = Path.Combine(directory, "picture.svg");
			source.Save(pngNamedSvg, ImageFormat.Png);
			using (Image image = Image.FromFile(pngNamedSvg))
			{
				Assert.IsType<Bitmap>(image);
				Assert.Equal(ImageFormat.Png, image.RawFormat);
			}
		}
		finally
		{
			Directory.Delete(directory, true);
		}
	}

	[Fact]
	public void DocumentWithoutRenderableRootIsNotAnImage()
	{
		// detected by the sniffer (svg root in no namespace) but nothing renders: corrupt image.
		Assert.Throws<ArgumentException>(() => new SvgImage(new MemoryStream(Encoding.UTF8.GetBytes("<html><body/></html>"))));
		Assert.Throws<ArgumentException>(() => new SvgImage(new MemoryStream([1, 2, 3, 4, 5])));
		Assert.Throws<ArgumentException>(() => Load(Encoding.UTF8.GetBytes("<svg width=\"1e30\" height=\"4\"/>")));
	}
}
