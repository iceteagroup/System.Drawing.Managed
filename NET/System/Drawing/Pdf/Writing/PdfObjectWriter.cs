// Copyright (c) Ice Tea Group LLC.

using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace System.Drawing.Pdf.Writing;

/// <summary>
/// Writes a PDF file object by object, straight to its stream: objects are numbered when they are allocated, written
/// once, and the cross-reference table, the page tree, the catalog and the trailer are written by <see cref="Finish"/>.
/// </summary>
/// <remarks>
/// The syntax follows the PDF specification (7.3 objects, 7.5 file structure). Object 1 is the catalog and object 2
/// the page tree, written last; every other object is written when it is complete, so a file with many large pages
/// does not keep their data in memory.
/// </remarks>
internal sealed class PdfObjectWriter
{
	private const int CatalogId = 1;
	private const int PagesId = 2;

	private readonly Stream stream;
	private readonly List<long> offsets = [-1, -1];
	private readonly List<int> pageIds = [];
	private long position;
	private PdfPageImporter? importer;

	/// <summary>Initializes a new instance of the <see cref="PdfObjectWriter"/> class and writes the file header.</summary>
	/// <param name="stream">The output, written from its current position.</param>
	/// <param name="compress"><see langword="true"/> to compress the streams written with <see cref="WriteStream"/> with FlateDecode.</param>
	public PdfObjectWriter(Stream stream, bool compress = true)
	{
		this.stream = stream;
		this.Compress = compress;

		// The second line marks the file as binary (four bytes above 127, 7.5.2).
		this.WriteAscii("%PDF-1.7\n");
		this.WriteBytes([(byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']);
	}

	/// <summary>Gets a value indicating whether streams are compressed.</summary>
	public bool Compress { get; }

	/// <summary>Gets the number of pages added.</summary>
	public int PageCount => this.pageIds.Count;

	/// <summary>Gets the fonts of the document, written by <see cref="Finish"/>.</summary>
	public PdfFonts Fonts { get; } = new();

	/// <summary>Gets the copier of pages of loaded PDF documents into this file.</summary>
	public PdfPageImporter Importer => this.importer ??= new PdfPageImporter(this);

	/// <summary>Gets the optional content groups copied into the file, with their default visibility.</summary>
	public List<(int Id, bool Visible)> OptionalContentGroups { get; } = [];

	/// <summary>Gets the reference to the page tree, the parent of every page.</summary>
	public string PagesReference => Reference(PagesId);

	/// <summary>Returns the syntax of a reference to an object.</summary>
	/// <param name="id">The object number.</param>
	/// <returns>The reference, for example <c>5 0 R</c>.</returns>
	public static string Reference(int id) => id.ToString(CultureInfo.InvariantCulture) + " 0 R";

	/// <summary>Formats a real number as PDF writes it: invariant, at most four decimals, no exponent.</summary>
	/// <param name="value">The number.</param>
	/// <returns>The text.</returns>
	public static string Number(double value)
	{
		if (double.IsNaN(value) || double.IsInfinity(value))
		{
			return "0";
		}

		string text = Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture);
		return text == "-0" ? "0" : text;
	}

	/// <summary>Returns a name object (7.3.5): characters outside the regular printable range are written as #xx.</summary>
	/// <param name="name">The name, without the slash.</param>
	/// <returns>The name with its slash.</returns>
	public static string Name(string name)
	{
		StringBuilder text = new("/");
		foreach (byte b in Encoding.UTF8.GetBytes(name))
		{
			if (b is < 0x21 or > 0x7E or (byte)'#' or (byte)'/' or (byte)'%' or (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}')
			{
				text.Append('#').Append(b.ToString("X2", CultureInfo.InvariantCulture));
			}
			else
			{
				text.Append((char)b);
			}
		}

		return text.ToString();
	}

	/// <summary>
	/// Returns a text string (7.9.2.2): a literal string for printable ASCII, otherwise UTF-16BE with a byte order mark
	/// written as a hexadecimal string.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns>The string object.</returns>
	public static string TextString(string text)
	{
		bool ascii = true;
		foreach (char c in text)
		{
			if (c is < ' ' or > '~')
			{
				ascii = false;
				break;
			}
		}

		if (ascii)
		{
			return "(" + text.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)") + ")";
		}

		StringBuilder hex = new("<FEFF");
		foreach (char c in text)
		{
			hex.Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
		}

		return hex.Append('>').ToString();
	}

	/// <summary>Returns bytes as a hexadecimal string (7.3.4.3).</summary>
	/// <param name="data">The bytes.</param>
	/// <returns>The string object.</returns>
	public static string HexString(ReadOnlySpan<byte> data)
	{
		StringBuilder hex = new(2 + (data.Length * 2));
		hex.Append('<');
		foreach (byte b in data)
		{
			hex.Append(b.ToString("X2", CultureInfo.InvariantCulture));
		}

		return hex.Append('>').ToString();
	}

	/// <summary>Compresses data in the zlib format of FlateDecode (RFC 1950 around RFC 1951).</summary>
	/// <param name="data">The data.</param>
	/// <returns>The zlib stream.</returns>
	public static byte[] Deflate(ReadOnlySpan<byte> data)
	{
		using MemoryStream output = new();
		output.WriteByte(0x78);
		output.WriteByte(0x9C);
		using (DeflateStream deflate = new(output, CompressionLevel.Optimal, leaveOpen: true))
		{
			deflate.Write(data);
		}

		uint adler = Adler32(data);
		output.WriteByte((byte)(adler >> 24));
		output.WriteByte((byte)(adler >> 16));
		output.WriteByte((byte)(adler >> 8));
		output.WriteByte((byte)adler);
		return output.ToArray();
	}

	/// <summary>Allocates the number of an object written later with <see cref="WriteObject"/> or <see cref="WriteStream"/>.</summary>
	/// <returns>The object number.</returns>
	public int Allocate()
	{
		this.offsets.Add(-1);
		return this.offsets.Count;
	}

	/// <summary>Writes an indirect object.</summary>
	/// <param name="id">The object number, from <see cref="Allocate"/>.</param>
	/// <param name="value">The object in PDF syntax.</param>
	public void WriteObject(int id, string value)
	{
		this.BeginObject(id);
		this.WriteAscii(value);
		this.WriteAscii("\nendobj\n");
	}

	/// <summary>
	/// Writes a stream object. Unless <paramref name="filter"/> names the encoding of <paramref name="data"/> already,
	/// the data is compressed with FlateDecode when <see cref="Compress"/> is set.
	/// </summary>
	/// <param name="id">The object number, from <see cref="Allocate"/>.</param>
	/// <param name="entries">The entries of the stream dictionary other than <c>/Length</c> and <c>/Filter</c>, in PDF syntax, or an empty string.</param>
	/// <param name="data">The stream data.</param>
	/// <param name="filter">The filter that encoded <paramref name="data"/> (for example <c>DCTDecode</c>), or <see langword="null"/>.</param>
	public void WriteStream(int id, string entries, ReadOnlySpan<byte> data, string? filter = null)
	{
		byte[]? encoded = null;
		if (filter == null && this.Compress && data.Length > 0)
		{
			encoded = Deflate(data);
			filter = "FlateDecode";
		}

		ReadOnlySpan<byte> bytes = encoded ?? data;
		StringBuilder dictionary = new("<<");
		if (entries.Length > 0)
		{
			dictionary.Append(' ').Append(entries);
		}

		if (filter != null)
		{
			dictionary.Append(" /Filter ").Append(Name(filter));
		}

		dictionary.Append(" /Length ").Append(bytes.Length.ToString(CultureInfo.InvariantCulture)).Append(" >>\nstream\n");
		this.BeginObject(id);
		this.WriteAscii(dictionary.ToString());
		this.WriteBytes(bytes);
		this.WriteAscii("\nendstream\nendobj\n");
	}

	/// <summary>Writes a stream object whose data is already encoded with the filters its entries name.</summary>
	/// <param name="id">The object number, from <see cref="Allocate"/>.</param>
	/// <param name="entries">The entries of the stream dictionary other than <c>/Length</c>, in PDF syntax.</param>
	/// <param name="data">The encoded data.</param>
	public void WriteRawStream(int id, string entries, ReadOnlySpan<byte> data)
	{
		this.BeginObject(id);
		this.WriteAscii("<< " + entries + " /Length " + data.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n");
		this.WriteBytes(data);
		this.WriteAscii("\nendstream\nendobj\n");
	}

	/// <summary>Writes a page object, a kid of the page tree.</summary>
	/// <param name="width">The width of the page in points.</param>
	/// <param name="height">The height of the page in points.</param>
	/// <param name="resources">The resource dictionary in PDF syntax.</param>
	/// <param name="contentId">The object number of the content stream.</param>
	public void AddPage(double width, double height, string resources, int contentId)
	{
		int id = this.Allocate();
		this.WriteObject(
			id,
			"<< /Type /Page /Parent " + this.PagesReference + " /MediaBox [0 0 " + Number(width) + " " + Number(height) + "] /Resources " + resources + " /Contents " + Reference(contentId) + " >>");
		this.pageIds.Add(id);
	}

	/// <summary>Writes the page tree, the catalog, the document information, the cross-reference table and the trailer.</summary>
	/// <param name="title">The title of the document, or <see langword="null"/>.</param>
	public void Finish(string? title = null)
	{
		this.Fonts.WriteAll(this);
		StringBuilder kids = new();
		foreach (int id in this.pageIds)
		{
			if (kids.Length > 0)
			{
				kids.Append(' ');
			}

			kids.Append(Reference(id));
		}

		this.WriteObject(PagesId, "<< /Type /Pages /Kids [" + kids + "] /Count " + this.pageIds.Count.ToString(CultureInfo.InvariantCulture) + " >>");
		StringBuilder catalog = new("<< /Type /Catalog /Pages " + this.PagesReference);
		if (this.OptionalContentGroups.Count > 0)
		{
			// The copied optional content groups, hidden by default where they were hidden in their documents (8.11.4.3).
			catalog.Append(" /OCProperties << /OCGs [");
			StringBuilder off = new();
			foreach ((int id, bool visible) in this.OptionalContentGroups)
			{
				catalog.Append(' ').Append(Reference(id));
				if (!visible)
				{
					off.Append(' ').Append(Reference(id));
				}
			}

			catalog.Append(" ] /D << /BaseState /ON /OFF [").Append(off).Append(" ] >> >>");
		}

		this.WriteObject(CatalogId, catalog.Append(" >>").ToString());

		int infoId = this.Allocate();
		string info = "<< /Producer (System.Drawing.Managed)";
		if (!string.IsNullOrEmpty(title))
		{
			info += " /Title " + TextString(title!);
		}

		this.WriteObject(infoId, info + " >>");

		long xref = this.position;
		StringBuilder table = new();
		table.Append("xref\n0 ").Append((this.offsets.Count + 1).ToString(CultureInfo.InvariantCulture)).Append('\n');
		table.Append("0000000000 65535 f\r\n");
		foreach (long offset in this.offsets)
		{
			if (offset < 0)
			{
				throw new InvalidOperationException("An allocated PDF object was not written.");
			}

			table.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n\r\n");
		}

		table.Append("trailer\n<< /Size ").Append((this.offsets.Count + 1).ToString(CultureInfo.InvariantCulture))
			.Append(" /Root ").Append(Reference(CatalogId))
			.Append(" /Info ").Append(Reference(infoId))
			.Append(" >>\nstartxref\n").Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
		this.WriteAscii(table.ToString());
		this.stream.Flush();
	}

	private static uint Adler32(ReadOnlySpan<byte> data)
	{
		const uint Mod = 65521;
		uint a = 1, b = 0;
		int i = 0;
		while (i < data.Length)
		{
			int end = Math.Min(data.Length, i + 5552);
			for (; i < end; i++)
			{
				a += data[i];
				b += a;
			}

			a %= Mod;
			b %= Mod;
		}

		return (b << 16) | a;
	}

	private void BeginObject(int id)
	{
		if (this.offsets[id - 1] >= 0)
		{
			throw new InvalidOperationException("A PDF object was written twice.");
		}

		this.offsets[id - 1] = this.position;
		this.WriteAscii(id.ToString(CultureInfo.InvariantCulture) + " 0 obj\n");
	}

	private void WriteAscii(string text) => this.WriteBytes(Encoding.ASCII.GetBytes(text));

	private void WriteBytes(ReadOnlySpan<byte> bytes)
	{
		this.stream.Write(bytes);
		this.position += bytes.Length;
	}
}
