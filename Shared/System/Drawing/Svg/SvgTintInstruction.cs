// Copyright (c) Ice Tea Group LLC.

using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace System.Drawing.Svg;

/// <summary>
/// The tint of an <see cref="SvgImage"/> stored in its SVG bytes: an XML processing instruction after the root element,
/// <c>&lt;?sdm-tint #AARRGGBB?&gt;</c> (eight uppercase hexadecimal digits), preceded by a line feed.
/// </summary>
/// <remarks>
/// <para>
/// A processing instruction is allowed after the root element, so the bytes stay a valid XML document that other SVG
/// readers display with the original colours. <see cref="Write"/> removes an <c>sdm-tint</c> instruction that already
/// ends the document (with the line feed before it and the white space after it), so the instruction is replaced,
/// never duplicated, and an image without a tint is saved exactly as its bytes without the instruction: the bytes as
/// loaded when they had none. Gzip-compressed data (.svgz) is decompressed, changed and compressed again; it is kept
/// as it is when nothing changes. UTF-16 documents (with or without a byte order mark) get the instruction in UTF-16.
/// </para>
/// <para>
/// The SVG loader ignores processing instructions after the root element; it records the data of the last
/// <c>sdm-tint</c> one (see <see cref="TryParse"/>).
/// </para>
/// </remarks>
internal static class SvgTintInstruction
{
	/// <summary>The target of the processing instruction.</summary>
	public const string Target = "sdm-tint";

	/// <summary>Returns the data of the instruction for a tint: <c>#AARRGGBB</c>.</summary>
	/// <param name="tint">The tint.</param>
	/// <returns>The data.</returns>
	public static string Format(Color tint)
		=> "#" + tint.ToArgb().ToString("X8", CultureInfo.InvariantCulture);

	/// <summary>
	/// Parses the data of an <c>sdm-tint</c> instruction: <c>#AARRGGBB</c>, or <c>#RRGGBB</c> (opaque).
	/// </summary>
	/// <param name="data">The data, or null.</param>
	/// <param name="tint">The tint, or <see cref="Color.Empty"/>.</param>
	/// <returns><see langword="true"/> when the data is a tint.</returns>
	public static bool TryParse(string? data, out Color tint)
	{
		tint = Color.Empty;
		string text = data?.Trim() ?? string.Empty;
		if (text.Length is not (7 or 9) || text[0] != '#'
			|| !uint.TryParse(text.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint value))
		{
			return false;
		}

		if (text.Length == 7)
		{
			value |= 0xFF000000;
		}

		tint = Color.FromArgb(unchecked((int)value));
		return true;
	}

	/// <summary>
	/// Returns the SVG bytes with the tint: <paramref name="data"/> without its trailing <c>sdm-tint</c> instruction,
	/// followed by a new one when <paramref name="tint"/> is not <see cref="Color.Empty"/>.
	/// </summary>
	/// <param name="data">The SVG or SVGZ bytes (not modified).</param>
	/// <param name="tint">The tint, or <see cref="Color.Empty"/>.</param>
	/// <returns>The bytes to save: <paramref name="data"/> itself when nothing changes.</returns>
	public static byte[] Write(byte[] data, Color tint)
	{
		if (data.Length >= 2 && data[0] == 0x1F && data[1] == 0x8B)
		{
			byte[]? text;
			try
			{
				text = Decompress(data);
			}
			catch (InvalidDataException)
			{
				return data;
			}

			byte[] changed = WriteText(text, tint);
			return ReferenceEquals(changed, text) ? data : Compress(changed);
		}

		return WriteText(data, tint);
	}

	private static byte[] WriteText(byte[] data, Color tint)
	{
		Encoding encoding = GetEncoding(data, out int unit);
		int end = FindInstruction(data, encoding, unit);
		if (tint.IsEmpty && end == data.Length)
		{
			return data;
		}

		byte[] instruction = tint.IsEmpty ? [] : encoding.GetBytes("\n<?" + Target + " " + Format(tint) + "?>");
		byte[] result = new byte[end + instruction.Length];
		Buffer.BlockCopy(data, 0, result, 0, end);
		Buffer.BlockCopy(instruction, 0, result, end, instruction.Length);
		return result;
	}

	/// <summary>
	/// Returns the length of the data without a trailing <c>sdm-tint</c> instruction (with the white space after it
	/// and one line feed, or carriage return and line feed, before it), or the whole length when there is none.
	/// </summary>
	private static int FindInstruction(byte[] data, Encoding encoding, int unit)
	{
		// The instruction is short: decode the last characters only.
		int tailBytes = Math.Min(data.Length, 256 * unit);
		int start = data.Length - tailBytes;
		start -= start % unit;
		string tail = encoding.GetString(data, start, data.Length - start);
		int i = tail.Length;
		while (i > 0 && IsWhitespace(tail[i - 1]))
		{
			i--;
		}

		if (i < 2 || tail[i - 1] != '>' || tail[i - 2] != '?')
		{
			return data.Length;
		}

		int open = tail.LastIndexOf("<?", i - 2, StringComparison.Ordinal);
		if (open < 0 || open + 4 > i)
		{
			return data.Length;
		}

		string body = tail.Substring(open + 2, i - 2 - open - 2);
		if (!body.StartsWith(Target, StringComparison.Ordinal)
			|| (body.Length > Target.Length && !IsWhitespace(body[Target.Length])))
		{
			return data.Length;
		}

		int cut = open;
		if (cut > 0 && tail[cut - 1] == '\n')
		{
			cut--;
			if (cut > 0 && tail[cut - 1] == '\r')
			{
				cut--;
			}
		}

		// Only characters of one code unit come before the cut in this tail (ASCII markup and white space), but the
		// prefix may contain any text: count its bytes.
		return start + encoding.GetByteCount(tail.Substring(0, cut));
	}

	/// <summary>Returns the encoding of the markup: UTF-16 by its byte order mark or its first character, else ASCII-compatible.</summary>
	private static Encoding GetEncoding(byte[] data, out int unit)
	{
		if (data.Length >= 2)
		{
			if ((data[0] == 0xFF && data[1] == 0xFE) || (data[0] == '<' && data[1] == 0))
			{
				unit = 2;
				return new UnicodeEncoding(bigEndian: false, byteOrderMark: false);
			}

			if ((data[0] == 0xFE && data[1] == 0xFF) || (data[0] == 0 && data[1] == '<'))
			{
				unit = 2;
				return new UnicodeEncoding(bigEndian: true, byteOrderMark: false);
			}
		}

		// The instruction is ASCII, the same bytes in UTF-8 and the single-byte encodings; Latin-1 decodes any byte
		// to one character, so the byte count of the tail is exact.
		unit = 1;
		return Encoding.GetEncoding("ISO-8859-1");
	}

	private static bool IsWhitespace(char c) => c is ' ' or '\t' or '\r' or '\n';

	private static byte[] Decompress(byte[] data)
	{
		long max = new SvgLimits().MaxInputBytes;
		using MemoryStream input = new(data, writable: false);
		using GZipStream gzip = new(input, CompressionMode.Decompress);
		using MemoryStream output = new();
		byte[] buffer = new byte[81920];
		int read;
		while ((read = gzip.Read(buffer, 0, buffer.Length)) > 0)
		{
			if (output.Length + read > max)
			{
				throw new InvalidDataException("The SVG document is too large.");
			}

			output.Write(buffer, 0, read);
		}

		return output.ToArray();
	}

	private static byte[] Compress(byte[] data)
	{
		using MemoryStream output = new();
		using (GZipStream gzip = new(output, CompressionLevel.Optimal, leaveOpen: true))
		{
			gzip.Write(data, 0, data.Length);
		}

		return output.ToArray();
	}
}
