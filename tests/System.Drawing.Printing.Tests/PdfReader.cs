// Copyright (c) Ice Tea Group LLC.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace System.Drawing.Printing.Tests;

/// <summary>
/// A strict little reader of the PDF files of <see cref="PdfPrintController"/>: checks the header, the
/// cross-reference table (every offset points at its object), the trailer, and reads the pages and their images.
/// </summary>
internal sealed class PdfReader
{
	private readonly byte[] data;
	private readonly string text;
	private readonly Dictionary<int, int> offsets = [];

	public PdfReader(byte[] data)
	{
		this.data = data;
		this.text = Encoding.Latin1.GetString(data);
		Assert.StartsWith("%PDF-1.4\n", this.text);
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
		Match root = Regex.Match(trailer, @"/Root (\d+) 0 R");
		this.Catalog = this.Dictionary(int.Parse(root.Groups[1].Value, CultureInfo.InvariantCulture));
		Assert.Contains("/Type /Catalog", this.Catalog);
		Match info = Regex.Match(trailer, @"/Info (\d+) 0 R");
		this.Info = this.Dictionary(int.Parse(info.Groups[1].Value, CultureInfo.InvariantCulture));

		string pages = this.Dictionary(Reference(this.Catalog, "Pages"));
		Assert.Contains("/Type /Pages", pages);
		int pageCount = int.Parse(Regex.Match(pages, @"/Count (\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
		MatchCollection kids = Regex.Matches(Regex.Match(pages, @"/Kids \[([^\]]*)\]").Groups[1].Value, @"(\d+) 0 R");
		Assert.Equal(pageCount, kids.Count);
		foreach (Match kid in kids)
		{
			this.Pages.Add(new Page(this, this.Dictionary(int.Parse(kid.Groups[1].Value, CultureInfo.InvariantCulture))));
		}
	}

	public string Catalog { get; }

	public string Info { get; }

	public List<Page> Pages { get; } = [];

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

	/// <summary>Returns the bytes of a stream object, checked against its /Length.</summary>
	public byte[] Stream(int id, out string dictionary)
	{
		dictionary = this.Dictionary(id);
		int length = int.Parse(Regex.Match(dictionary, @"/Length (\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
		int start = this.text.IndexOf(dictionary, this.offsets[id], StringComparison.Ordinal) + dictionary.Length;
		Assert.Equal("\nstream\n", this.text.Substring(start, 8));
		start += 8;
		string end = this.text.Substring(start + length, 10);
		Assert.Equal("\nendstream", end);
		return this.data.AsSpan(start, length).ToArray();
	}

	public static int Reference(string dictionary, string key)
		=> int.Parse(Regex.Match(dictionary, "/" + key + @" (\d+) 0 R").Groups[1].Value, CultureInfo.InvariantCulture);

	/// <summary>A page: its media box and its image.</summary>
	internal sealed class Page
	{
		public Page(PdfReader reader, string dictionary)
		{
			Assert.Contains("/Type /Page", dictionary);
			Match box = Regex.Match(dictionary, @"/MediaBox \[0 0 ([\d.]+) ([\d.]+)\]");
			this.Width = double.Parse(box.Groups[1].Value, CultureInfo.InvariantCulture);
			this.Height = double.Parse(box.Groups[2].Value, CultureInfo.InvariantCulture);

			byte[] content = reader.Stream(Reference(dictionary, "Contents"), out _);
			this.Content = Encoding.ASCII.GetString(content);
			this.ImageData = reader.Stream(Reference(dictionary, "Im0"), out string image);
			this.ImageDictionary = image;
			this.ImageWidth = int.Parse(Regex.Match(image, @"/Width (\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
			this.ImageHeight = int.Parse(Regex.Match(image, @"/Height (\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
			this.Filter = Regex.Match(image, @"/Filter /(\w+)").Groups[1].Value;
			this.ColorSpace = Regex.Match(image, @"/ColorSpace /(\w+)").Groups[1].Value;
		}

		public double Width { get; }

		public double Height { get; }

		public string Content { get; }

		public string ImageDictionary { get; }

		public byte[] ImageData { get; }

		public int ImageWidth { get; }

		public int ImageHeight { get; }

		public string Filter { get; }

		public string ColorSpace { get; }

		/// <summary>Decodes a FlateDecode image (zlib, with its Adler-32 checked by the decoder) to its samples.</summary>
		public byte[] DecodeSamples()
		{
			Assert.Equal("FlateDecode", this.Filter);
			using ZLibStream zlib = new(new MemoryStream(this.ImageData), CompressionMode.Decompress);
			using MemoryStream samples = new();
			zlib.CopyTo(samples);
			int channels = this.ColorSpace == "DeviceGray" ? 1 : 3;
			Assert.Equal(this.ImageWidth * this.ImageHeight * channels, samples.Length);
			return samples.ToArray();
		}

		/// <summary>Returns the RGB of a pixel of the decoded samples.</summary>
		public static Color Pixel(byte[] samples, int width, int x, int y, int channels = 3)
		{
			int i = ((y * width) + x) * channels;
			return channels == 1
				? Color.FromArgb(samples[i], samples[i], samples[i])
				: Color.FromArgb(samples[i], samples[i + 1], samples[i + 2]);
		}
	}
}
