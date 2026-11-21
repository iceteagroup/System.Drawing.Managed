// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.IO.Compression;

namespace System.Drawing.Svg;

/// <summary>
/// Recognizes SVG documents by their content, for <c>Image.FromFile</c> and <c>Image.FromStream</c> (see
/// <see cref="SvgImage"/>). The file extension is never used.
/// </summary>
/// <remarks>
/// <para>
/// The data is an SVG document when, after an optional UTF-8 or UTF-16 byte order mark, the XML prolog (white space,
/// the XML declaration, comments, processing instructions and one document type declaration, internal subset
/// included) is followed by a root element whose local name is <c>svg</c> and whose namespace is the SVG namespace or
/// no namespace, the elements the SVG loader renders. A prefixed root (<c>&lt;s:svg&gt;</c>) must declare its prefix
/// on the root element. Gzip-compressed data (.svgz) is decompressed, at most <see cref="SniffLength"/> bytes, and
/// checked the same way.
/// </para>
/// <para>
/// The check reads at most <see cref="SniffLength"/> characters and allocates nothing for uncompressed data. It is a
/// sniff, not a validation: a document that is detected and then fails to load is reported as a corrupt image.
/// Other XML (XHTML with an inline <c>svg</c>, a root in another namespace) is not detected. UTF-32 and EBCDIC
/// documents are not detected.
/// </para>
/// </remarks>
internal static class SvgImageSniffer
{
	/// <summary>The maximum number of characters (and of decompressed bytes for gzip data) examined.</summary>
	internal const int SniffLength = 256 * 1024;

	/// <summary>The SVG namespace.</summary>
	private const string SvgNamespace = "http://www.w3.org/2000/svg";

	/// <summary>The text encodings the sniffer reads.</summary>
	private enum TextMode
	{
		/// <summary>An ASCII-compatible encoding (UTF-8, ISO-8859-x, windows-125x): one byte per character for markup.</summary>
		SingleByte,

		/// <summary>UTF-16 little endian.</summary>
		Utf16LittleEndian,

		/// <summary>UTF-16 big endian.</summary>
		Utf16BigEndian,
	}

	/// <summary>
	/// Returns whether the data is an SVG document (plain or gzip-compressed).
	/// </summary>
	/// <param name="data">The whole file.</param>
	/// <returns><see langword="true"/> when the data starts like an SVG document.</returns>
	public static bool IsSvg(byte[] data)
	{
		if (data == null || data.Length < 4)
		{
			return false;
		}

		if (data[0] == 0x1F && data[1] == 0x8B)
		{
			return IsCompressedSvg(data);
		}

		return HasSvgRoot(data);
	}

	/// <summary>
	/// Returns whether the (uncompressed) text starts with an XML prolog followed by an SVG root element.
	/// </summary>
	/// <param name="data">The bytes.</param>
	/// <returns><see langword="true"/> for an SVG root.</returns>
	internal static bool HasSvgRoot(ReadOnlySpan<byte> data)
	{
		var text = new Text(data);
		int i = 0;
		while (true)
		{
			i = text.SkipWhitespace(i);
			if (i >= text.Length || text[i] != '<')
			{
				return false;
			}

			if (text.StartsWith(i, "<?"))
			{
				i = text.IndexOf(i + 2, "?>");
				if (i < 0)
				{
					return false;
				}

				i += 2;
			}
			else if (text.StartsWith(i, "<!--"))
			{
				i = text.IndexOf(i + 4, "-->");
				if (i < 0)
				{
					return false;
				}

				i += 3;
			}
			else if (text.StartsWith(i, "<!DOCTYPE"))
			{
				i = SkipDoctype(text, i + 9);
				if (i < 0)
				{
					return false;
				}
			}
			else if (i + 1 < text.Length && text[i + 1] == '!')
			{
				// CDATA or another declaration cannot appear in the prolog.
				return false;
			}
			else
			{
				return IsSvgStartTag(text, i + 1);
			}
		}
	}

	/// <summary>Decompresses the start of gzip data and checks it.</summary>
	private static bool IsCompressedSvg(byte[] data)
	{
		byte[] buffer = ArrayPool<byte>.Shared.Rent(SniffLength);
		try
		{
			int total = 0;
			try
			{
				using var input = new MemoryStream(data, writable: false);
				using var gzip = new GZipStream(input, CompressionMode.Decompress);
				int read;
				while (total < SniffLength && (read = gzip.Read(buffer, total, SniffLength - total)) > 0)
				{
					total += read;
				}
			}
			catch (InvalidDataException)
			{
				// Corrupt or truncated data: the part decompressed so far is examined.
			}

			return HasSvgRoot(buffer.AsSpan(0, total));
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(buffer);
		}
	}

	/// <summary>Skips a document type declaration (after <c>&lt;!DOCTYPE</c>), internal subset included.</summary>
	/// <returns>The index after its <c>&gt;</c>, or -1 when it does not end.</returns>
	private static int SkipDoctype(in Text text, int i)
	{
		bool subset = false;
		while (i < text.Length)
		{
			char c = text[i];
			if (c == '"' || c == '\'')
			{
				int end = text.IndexOf(i + 1, c);
				if (end < 0)
				{
					return -1;
				}

				i = end + 1;
			}
			else if (subset && text.StartsWith(i, "<!--"))
			{
				i = text.IndexOf(i + 4, "-->");
				if (i < 0)
				{
					return -1;
				}

				i += 3;
			}
			else if (subset && text.StartsWith(i, "<?"))
			{
				i = text.IndexOf(i + 2, "?>");
				if (i < 0)
				{
					return -1;
				}

				i += 2;
			}
			else if (c == '[' && !subset)
			{
				subset = true;
				i++;
			}
			else if (c == ']' && subset)
			{
				subset = false;
				i++;
			}
			else if (c == '>' && !subset)
			{
				return i + 1;
			}
			else
			{
				i++;
			}
		}

		return -1;
	}

	/// <summary>
	/// Checks the root start tag (after its <c>&lt;</c>): the local name <c>svg</c>, in the SVG namespace or in none.
	/// </summary>
	private static bool IsSvgStartTag(in Text text, int i)
	{
		int nameStart = i;
		while (i < text.Length && !IsWhitespace(text[i]) && text[i] != '/' && text[i] != '>')
		{
			i++;
		}

		int nameEnd = i;
		int colon = text.IndexOf(nameStart, ':', nameEnd);
		int localStart = colon < 0 ? nameStart : colon + 1;
		if (nameEnd - localStart != 3 || text[localStart] != 's' || text[localStart + 1] != 'v' || text[localStart + 2] != 'g')
		{
			return false;
		}

		bool prefixed = colon >= 0;
		if (prefixed && colon == nameStart)
		{
			return false;
		}

		// The namespace of the root comes from the attributes of its own start tag.
		NamespaceMatch match = NamespaceMatch.NotDeclared;
		while (true)
		{
			i = text.SkipWhitespace(i);
			if (i >= text.Length || text[i] == '>' || text[i] == '/')
			{
				// The end of the start tag, or truncated data: decide with the attributes read so far.
				break;
			}

			int attrStart = i;
			while (i < text.Length && !IsWhitespace(text[i]) && text[i] != '=' && text[i] != '>' && text[i] != '/')
			{
				i++;
			}

			int attrEnd = i;
			i = text.SkipWhitespace(i);
			if (i >= text.Length)
			{
				break;
			}

			if (text[i] != '=')
			{
				return false;
			}

			i = text.SkipWhitespace(i + 1);
			if (i >= text.Length)
			{
				break;
			}

			char quote = text[i];
			if (quote != '"' && quote != '\'')
			{
				return false;
			}

			int valueStart = i + 1;
			int valueEnd = text.IndexOf(valueStart, quote);
			bool complete = valueEnd >= 0;
			if (!complete)
			{
				valueEnd = text.Length;
			}

			if (IsNamespaceDeclaration(text, attrStart, attrEnd, prefixed ? nameStart : -1, colon))
			{
				match = !complete ? NamespaceMatch.Unknown : MatchNamespace(text, valueStart, valueEnd, prefixed);
			}

			if (!complete)
			{
				break;
			}

			i = valueEnd + 1;
		}

		return match switch
		{
			NamespaceMatch.Svg => true,
			NamespaceMatch.Unknown => true,
			NamespaceMatch.NotDeclared => !prefixed,
			_ => false,
		};
	}

	/// <summary>
	/// Returns whether the attribute declares the namespace of the root: <c>xmlns</c> for an unprefixed root,
	/// <c>xmlns:p</c> for a root with the prefix <c>p</c>.
	/// </summary>
	private static bool IsNamespaceDeclaration(in Text text, int start, int end, int prefixStart, int prefixEnd)
	{
		if (end - start < 5 || !text.StartsWith(start, "xmlns"))
		{
			return false;
		}

		if (prefixStart < 0)
		{
			return end - start == 5;
		}

		int prefixLength = prefixEnd - prefixStart;
		if (end - start != 6 + prefixLength || text[start + 5] != ':')
		{
			return false;
		}

		for (int k = 0; k < prefixLength; k++)
		{
			if (text[start + 6 + k] != text[prefixStart + k])
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>Compares a namespace declaration with the SVG namespace.</summary>
	private static NamespaceMatch MatchNamespace(in Text text, int start, int end, bool prefixed)
	{
		for (int k = start; k < end; k++)
		{
			if (text[k] == '&')
			{
				// A character or entity reference: left to the loader.
				return NamespaceMatch.Unknown;
			}
		}

		if (end == start)
		{
			// xmlns="" puts an unprefixed root in no namespace (the loader treats it as SVG); a prefix cannot be undeclared.
			return prefixed ? NamespaceMatch.Other : NamespaceMatch.Svg;
		}

		if (end - start != SvgNamespace.Length)
		{
			return NamespaceMatch.Other;
		}

		for (int k = 0; k < SvgNamespace.Length; k++)
		{
			if (text[start + k] != SvgNamespace[k])
			{
				return NamespaceMatch.Other;
			}
		}

		return NamespaceMatch.Svg;
	}

	private static bool IsWhitespace(char c) => c == ' ' || c == '\t' || c == '\r' || c == '\n';

	/// <summary>The namespace of the root element as far as the sniffer can tell.</summary>
	private enum NamespaceMatch
	{
		/// <summary>The start tag declares no namespace for the root.</summary>
		NotDeclared,

		/// <summary>The SVG namespace, or no namespace for an unprefixed root.</summary>
		Svg,

		/// <summary>Another namespace.</summary>
		Other,

		/// <summary>The declaration uses references or is truncated: the loader decides.</summary>
		Unknown,
	}

	/// <summary>The first <see cref="SniffLength"/> characters of the data, decoded on access.</summary>
	private readonly ref struct Text
	{
		private readonly ReadOnlySpan<byte> bytes;
		private readonly TextMode mode;
		private readonly int offset;

		public Text(ReadOnlySpan<byte> data)
		{
			this.bytes = data;
			if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
			{
				this.mode = TextMode.SingleByte;
				this.offset = 3;
			}
			else if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE)
			{
				this.mode = TextMode.Utf16LittleEndian;
				this.offset = 2;
			}
			else if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF)
			{
				this.mode = TextMode.Utf16BigEndian;
				this.offset = 2;
			}
			else if (data.Length >= 2 && data[0] == (byte)'<' && data[1] == 0)
			{
				// UTF-16 without a byte order mark, as the XML reader detects it.
				this.mode = TextMode.Utf16LittleEndian;
				this.offset = 0;
			}
			else if (data.Length >= 2 && data[0] == 0 && data[1] == (byte)'<')
			{
				this.mode = TextMode.Utf16BigEndian;
				this.offset = 0;
			}
			else
			{
				this.mode = TextMode.SingleByte;
				this.offset = 0;
			}

			int available = data.Length - this.offset;
			if (this.mode != TextMode.SingleByte)
			{
				available /= 2;
			}

			this.Length = Math.Min(available, SniffLength);
		}

		/// <summary>Gets the number of characters examined.</summary>
		public int Length { get; }

		public char this[int index]
			=> this.mode switch
			{
				TextMode.Utf16LittleEndian => (char)(this.bytes[this.offset + (2 * index)] | (this.bytes[this.offset + (2 * index) + 1] << 8)),
				TextMode.Utf16BigEndian => (char)((this.bytes[this.offset + (2 * index)] << 8) | this.bytes[this.offset + (2 * index) + 1]),
				_ => (char)this.bytes[this.offset + index],
			};

		public int SkipWhitespace(int i)
		{
			while (i < this.Length && IsWhitespace(this[i]))
			{
				i++;
			}

			return i;
		}

		public bool StartsWith(int i, string value)
		{
			if (i + value.Length > this.Length)
			{
				return false;
			}

			for (int k = 0; k < value.Length; k++)
			{
				if (this[i + k] != value[k])
				{
					return false;
				}
			}

			return true;
		}

		public int IndexOf(int i, string value)
		{
			for (; i + value.Length <= this.Length; i++)
			{
				if (this.StartsWith(i, value))
				{
					return i;
				}
			}

			return -1;
		}

		public int IndexOf(int i, char value, int end = int.MaxValue)
		{
			end = Math.Min(end, this.Length);
			for (; i < end; i++)
			{
				if (this[i] == value)
				{
					return i;
				}
			}

			return -1;
		}
	}
}
