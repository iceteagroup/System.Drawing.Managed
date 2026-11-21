// Copyright (c) Ice Tea Group LLC.

using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace System.Drawing.Printing;

/// <summary>
/// A minimal PDF 1.4 writer (ISO 32000-1 subset): one image per page, written as the pages come, then the page tree,
/// the catalog, the document information, the cross-reference table and the trailer.
/// </summary>
/// <remarks>
/// Objects 1, 2 and 3 are the catalog, the page tree and the information dictionary, written at the end; each page
/// writes its image, content stream and page object. The output does not depend on the time (no dates or file
/// identifier), so the same pages give the same bytes. The stream does not need to be seekable.
/// </remarks>
internal sealed class PdfWriter
{
	private const int CatalogId = 1;
	private const int PagesId = 2;
	private const int InfoId = 3;

	private readonly Stream stream;
	private readonly List<long> offsets = [0, 0, 0];
	private readonly List<int> pageIds = [];
	private long position;

	/// <summary>Initializes a new instance of the <see cref="PdfWriter"/> class and writes the header.</summary>
	/// <param name="stream">The output.</param>
	public PdfWriter(Stream stream)
	{
		this.stream = stream;

		// The second line marks the file as binary (four bytes above 127).
		this.WriteAscii("%PDF-1.4\n");
		this.WriteBytes([(byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']);
	}

	/// <summary>Gets the number of pages written.</summary>
	public int PageCount => this.pageIds.Count;

	/// <summary>Compresses data in the zlib format of FlateDecode (RFC 1950 around RFC 1951 deflate).</summary>
	/// <param name="data">The data.</param>
	/// <param name="length">The number of bytes.</param>
	/// <returns>The zlib stream.</returns>
	public static byte[] ZlibCompress(byte[] data, int length)
	{
		using MemoryStream output = new();
		output.WriteByte(0x78);
		output.WriteByte(0x9C);
		using (DeflateStream deflate = new(output, CompressionLevel.Optimal, leaveOpen: true))
		{
			deflate.Write(data, 0, length);
		}

		uint adler = Adler32(data, length);
		output.WriteByte((byte)(adler >> 24));
		output.WriteByte((byte)(adler >> 16));
		output.WriteByte((byte)(adler >> 8));
		output.WriteByte((byte)adler);
		return output.ToArray();
	}

	/// <summary>Writes a page that shows one image over the whole page.</summary>
	/// <param name="widthPoints">The page width, in points.</param>
	/// <param name="heightPoints">The page height, in points.</param>
	/// <param name="imageWidth">The image width, in pixels.</param>
	/// <param name="imageHeight">The image height, in pixels.</param>
	/// <param name="colorSpace">The color space: <c>DeviceRGB</c> or <c>DeviceGray</c>.</param>
	/// <param name="filter">The filter: <c>FlateDecode</c> or <c>DCTDecode</c>.</param>
	/// <param name="data">The encoded image.</param>
	public void AddImagePage(double widthPoints, double heightPoints, int imageWidth, int imageHeight, string colorSpace, string filter, byte[] data)
	{
		int imageId = this.BeginObject();
		this.WriteAscii(string.Format(
			CultureInfo.InvariantCulture,
			"<< /Type /XObject /Subtype /Image /Width {0} /Height {1} /ColorSpace /{2} /BitsPerComponent 8 /Filter /{3} /Length {4} >>\nstream\n",
			imageWidth,
			imageHeight,
			colorSpace,
			filter,
			data.Length));
		this.WriteBytes(data);
		this.WriteAscii("\nendstream\nendobj\n");

		string content = "q\n" + Number(widthPoints) + " 0 0 " + Number(heightPoints) + " 0 0 cm\n/Im0 Do\nQ\n";
		int contentId = this.BeginObject();
		this.WriteAscii(string.Format(CultureInfo.InvariantCulture, "<< /Length {0} >>\nstream\n", content.Length));
		this.WriteAscii(content);
		this.WriteAscii("\nendstream\nendobj\n");

		int pageId = this.BeginObject();
		this.WriteAscii(string.Format(
			CultureInfo.InvariantCulture,
			"<< /Type /Page /Parent {0} 0 R /MediaBox [0 0 {1} {2}] /Resources << /XObject << /Im0 {3} 0 R >> /ProcSet [/PDF /{4}] >> /Contents {5} 0 R >>\nendobj\n",
			PagesId,
			Number(widthPoints),
			Number(heightPoints),
			imageId,
			colorSpace == "DeviceGray" ? "ImageB" : "ImageC",
			contentId));
		this.pageIds.Add(pageId);
	}

	/// <summary>Writes the page tree, the catalog, the information, the cross-reference table and the trailer.</summary>
	/// <param name="title">The document title.</param>
	public void Finish(string title)
	{
		this.BeginObject(PagesId);
		StringBuilder kids = new();
		foreach (int id in this.pageIds)
		{
			kids.Append(id.ToString(CultureInfo.InvariantCulture)).Append(" 0 R ");
		}

		this.WriteAscii(string.Format(
			CultureInfo.InvariantCulture,
			"<< /Type /Pages /Kids [{0}] /Count {1} >>\nendobj\n",
			kids.ToString().TrimEnd(),
			this.pageIds.Count));

		this.BeginObject(CatalogId);
		this.WriteAscii(string.Format(CultureInfo.InvariantCulture, "<< /Type /Catalog /Pages {0} 0 R >>\nendobj\n", PagesId));

		this.BeginObject(InfoId);
		this.WriteAscii("<< /Title " + TextString(title) + " /Producer (System.Drawing.Managed) >>\nendobj\n");

		// The cross-reference table: one 20-byte entry per object, object 0 being the head of the free list.
		long xref = this.position;
		StringBuilder table = new();
		table.Append("xref\n0 ").Append((this.offsets.Count + 1).ToString(CultureInfo.InvariantCulture)).Append('\n');
		table.Append("0000000000 65535 f\r\n");
		foreach (long offset in this.offsets)
		{
			table.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n\r\n");
		}

		table.Append(string.Format(
			CultureInfo.InvariantCulture,
			"trailer\n<< /Size {0} /Root {1} 0 R /Info {2} 0 R >>\nstartxref\n{3}\n%%EOF\n",
			this.offsets.Count + 1,
			CatalogId,
			InfoId,
			xref));
		this.WriteAscii(table.ToString());
		this.stream.Flush();
	}

	private static uint Adler32(byte[] data, int length) => Adler32(1, data, length);

	private static uint Adler32(uint adler, byte[] data, int length)
	{
		const uint Mod = 65521;
		uint a = adler & 0xFFFF, b = adler >> 16;
		int i = 0;
		while (i < length)
		{
			// 5552 bytes keep the sums below 2^32 before the modulo.
			int end = Math.Min(length, i + 5552);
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

	private static string Number(double value)
		=> Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture);

	/// <summary>Returns a PDF text string: ASCII as a literal string, otherwise UTF-16BE with a byte order mark.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The string token.</returns>
	private static string TextString(string text)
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

	private int BeginObject()
	{
		this.offsets.Add(0);
		int id = this.offsets.Count;
		this.BeginObject(id);
		return id;
	}

	private void BeginObject(int id)
	{
		this.offsets[id - 1] = this.position;
		this.WriteAscii(id.ToString(CultureInfo.InvariantCulture) + " 0 obj\n");
	}

	private void WriteAscii(string text)
	{
		byte[] bytes = Encoding.ASCII.GetBytes(text);
		this.WriteBytes(bytes);
	}

	private void WriteBytes(byte[] bytes)
	{
		this.stream.Write(bytes, 0, bytes.Length);
		this.position += bytes.Length;
	}

	/// <summary>
	/// Compresses data written in parts (the rows of a page raster, band by band) in the zlib format of FlateDecode.
	/// </summary>
	public sealed class ZlibWriter : IDisposable
	{
		private readonly MemoryStream output = new();
		private readonly DeflateStream deflate;
		private uint adler = 1;

		/// <summary>Initializes a new instance of the <see cref="ZlibWriter"/> class and writes the zlib header.</summary>
		public ZlibWriter()
		{
			this.output.WriteByte(0x78);
			this.output.WriteByte(0x9C);
			this.deflate = new DeflateStream(this.output, CompressionLevel.Optimal, leaveOpen: true);
		}

		/// <summary>Compresses bytes.</summary>
		/// <param name="data">The bytes.</param>
		/// <param name="length">The number of bytes from the start of <paramref name="data"/>.</param>
		public void Write(byte[] data, int length)
		{
			this.deflate.Write(data, 0, length);
			this.adler = Adler32(this.adler, data, length);
		}

		/// <summary>Ends the stream: the end of the deflate data and the checksum.</summary>
		/// <returns>The zlib stream.</returns>
		public byte[] Finish()
		{
			this.deflate.Dispose();
			this.output.WriteByte((byte)(this.adler >> 24));
			this.output.WriteByte((byte)(this.adler >> 16));
			this.output.WriteByte((byte)(this.adler >> 8));
			this.output.WriteByte((byte)this.adler);
			return this.output.ToArray();
		}

		/// <inheritdoc/>
		public void Dispose()
		{
			this.deflate.Dispose();
			this.output.Dispose();
		}
	}
}
