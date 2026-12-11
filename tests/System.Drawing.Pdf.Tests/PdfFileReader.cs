// Copyright (c) Ice Tea Group LLC.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace System.Drawing.Pdf.Tests;

/// <summary>
/// A strict little reader of the PDF files SDM writes: checks the header, the cross-reference table (every offset
/// points at its object), the trailer and the page tree, and reads the pages and their image XObject.
/// </summary>
internal sealed class PdfFileReader
{
	private readonly byte[] data;
	private readonly string text;
	private readonly Dictionary<int, int> offsets = [];

	public PdfFileReader(byte[] data)
	{
		this.data = data;
		this.text = Encoding.Latin1.GetString(data);
		Assert.StartsWith("%PDF-1.7\n", this.text);
		Assert.EndsWith("%%EOF\n", this.text);

		Match startxref = Regex.Match(this.text, @"startxref\n(\d+)\n%%EOF\n$");
		Assert.True(startxref.Success, "startxref");
		int xref = int.Parse(startxref.Groups[1].Value, CultureInfo.InvariantCulture);
		Assert.Equal("xref\n", this.text.Substring(xref, 5));

		Match header = Regex.Match(this.text[xref..], @"^xref\n0 (\d+)\n");
		int count = int.Parse(header.Groups[1].Value, CultureInfo.InvariantCulture);
		int entries = xref + header.Length;
		Assert.Equal("0000000000 65535 f\r\n", this.text.Substring(entries, 20));
		for (int id = 1; id < count; id++)
		{
			string entry = this.text.Substring(entries + (id * 20), 20);
			Assert.Matches(@"^\d{10} 00000 n\r\n$", entry);
			int offset = int.Parse(entry[..10], CultureInfo.InvariantCulture);
			Assert.StartsWith(id.ToString(CultureInfo.InvariantCulture) + " 0 obj\n", this.text[offset..]);
			this.offsets[id] = offset;
		}

		string trailer = this.text[(entries + (count * 20))..];
		Assert.StartsWith("trailer\n", trailer);
		Assert.Contains("/Size " + count.ToString(CultureInfo.InvariantCulture), trailer);
		this.Catalog = this.Dictionary(Reference(trailer, "Root"));
		Assert.Contains("/Type /Catalog", this.Catalog);
		this.Info = this.Dictionary(Reference(trailer, "Info"));

		int pagesId = Reference(this.Catalog, "Pages");
		string pages = this.Dictionary(pagesId);
		Assert.Contains("/Type /Pages", pages);
		int pageCount = int.Parse(Regex.Match(pages, @"/Count (\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
		MatchCollection kids = Regex.Matches(Regex.Match(pages, @"/Kids \[([^\]]*)\]").Groups[1].Value, @"(\d+) 0 R");
		Assert.Equal(pageCount, kids.Count);
		foreach (Match kid in kids)
		{
			string page = this.Dictionary(int.Parse(kid.Groups[1].Value, CultureInfo.InvariantCulture));
			Assert.Equal(pagesId, Reference(page, "Parent"));
			this.Pages.Add(new Page(this, page));
		}
	}

	public string Catalog { get; }

	public string Info { get; }

	public List<Page> Pages { get; } = [];

	public static PdfFileReader FromImage(Image image)
	{
		using MemoryStream stream = new();
		image.Save(stream, Imaging.ImageFormat.Pdf);
		return new PdfFileReader(stream.ToArray());
	}

	public static int Reference(string dictionary, string key)
	{
		Match match = Regex.Match(dictionary, "/" + key + @" (\d+) 0 R");
		Assert.True(match.Success, "/" + key + " in " + dictionary);
		return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
	}

	/// <summary>Returns the dictionary of an object (the text between its first &lt;&lt; and its matching &gt;&gt;).</summary>
	public string Dictionary(int id)
	{
		int start = this.offsets[id];
		int open = this.text.IndexOf("<<", start, StringComparison.Ordinal);
		int depth = 0;
		for (int i = open; i < this.text.Length - 1; i++)
		{
			if (this.text[i] == '<' && this.text[i + 1] == '<')
			{
				depth++;
				i++;
			}
			else if (this.text[i] == '>' && this.text[i + 1] == '>')
			{
				depth--;
				i++;
				if (depth == 0)
				{
					return this.text.Substring(open, i + 1 - open);
				}
			}
		}

		throw new InvalidDataException("Unterminated dictionary.");
	}

	/// <summary>Returns the bytes of a stream object, checked against its /Length, decoded when it is FlateDecode.</summary>
	public byte[] Stream(int id, out string dictionary, bool decode = true)
	{
		dictionary = this.Dictionary(id);
		int length = int.Parse(Regex.Match(dictionary, @"/Length (\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
		int start = this.text.IndexOf(dictionary, this.offsets[id], StringComparison.Ordinal) + dictionary.Length;
		Assert.Equal("\nstream\n", this.text.Substring(start, 8));
		start += 8;
		Assert.Equal("\nendstream", this.text.Substring(start + length, 10));
		byte[] bytes = this.data.AsSpan(start, length).ToArray();
		if (decode && dictionary.Contains("/Filter /FlateDecode", StringComparison.Ordinal))
		{
			using ZLibStream zlib = new(new MemoryStream(bytes), CompressionMode.Decompress);
			using MemoryStream samples = new();
			zlib.CopyTo(samples);
			bytes = samples.ToArray();
		}

		return bytes;
	}

	/// <summary>A page: its media box, its content and the image it shows.</summary>
	internal sealed class Page
	{
		public Page(PdfFileReader reader, string dictionary)
		{
			Assert.Contains("/Type /Page", dictionary);
			this.Dictionary = dictionary;
			Match box = Regex.Match(dictionary, @"/MediaBox \[0 0 ([\d.]+) ([\d.]+)\]");
			Assert.True(box.Success, dictionary);
			this.Width = double.Parse(box.Groups[1].Value, CultureInfo.InvariantCulture);
			this.Height = double.Parse(box.Groups[2].Value, CultureInfo.InvariantCulture);
			this.Content = Encoding.ASCII.GetString(reader.Stream(Reference(dictionary, "Contents"), out _));
			foreach (Match m in Regex.Matches(dictionary, @"/(Im\d+) (\d+) 0 R"))
			{
				this.Images[m.Groups[1].Value] = new ImageXObject(reader, int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
			}
		}

		public string Dictionary { get; }

		public double Width { get; }

		public double Height { get; }

		public string Content { get; }

		/// <summary>Gets the image XObjects of the page by resource name.</summary>
		public Dictionary<string, ImageXObject> Images { get; } = [];

		/// <summary>Gets the image of a raster page (its only image XObject).</summary>
		public ImageXObject Image => Assert.Single(this.Images).Value;
	}

	/// <summary>An image XObject and its soft mask.</summary>
	internal sealed class ImageXObject
	{
		public ImageXObject(PdfFileReader reader, int id)
		{
			this.Samples = reader.Stream(id, out string dictionary);
			this.RawData = reader.Stream(id, out _, decode: false);
			this.Dictionary = dictionary;
			Assert.Contains("/Type /XObject /Subtype /Image", dictionary);
			this.Width = int.Parse(Regex.Match(dictionary, @"/Width (\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
			this.Height = int.Parse(Regex.Match(dictionary, @"/Height (\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
			this.BitsPerComponent = int.Parse(Regex.Match(dictionary, @"/BitsPerComponent (\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
			this.Filter = Regex.Match(dictionary, @"/Filter /(\w+)").Groups[1].Value;
			this.ColorSpace = Regex.Match(dictionary, @"/ColorSpace (/\w+|\[[^\]]*\])").Groups[1].Value;
			if (Regex.IsMatch(dictionary, @"/SMask \d+ 0 R"))
			{
				this.SoftMask = new ImageXObject(reader, Reference(dictionary, "SMask"));
			}
		}

		public string Dictionary { get; }

		public byte[] Samples { get; }

		public byte[] RawData { get; }

		public int Width { get; }

		public int Height { get; }

		public int BitsPerComponent { get; }

		public string Filter { get; }

		public string ColorSpace { get; }

		public ImageXObject? SoftMask { get; }

		/// <summary>Returns the colour of a pixel of an 8-bit DeviceRGB or DeviceGray image.</summary>
		public Color Pixel(int x, int y)
		{
			Assert.Equal(8, this.BitsPerComponent);
			if (this.ColorSpace == "/DeviceGray")
			{
				byte v = this.Samples[(y * this.Width) + x];
				return Color.FromArgb(v, v, v);
			}

			Assert.Equal("/DeviceRGB", this.ColorSpace);
			int i = ((y * this.Width) + x) * 3;
			return Color.FromArgb(this.Samples[i], this.Samples[i + 1], this.Samples[i + 2]);
		}
	}
}
