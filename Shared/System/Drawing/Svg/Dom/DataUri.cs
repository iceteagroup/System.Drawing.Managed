// Copyright (c) Ice Tea Group LLC.

using System.Text;

namespace System.Drawing.Svg.Dom;

/// <summary>
/// A decoded <c>data:</c> URI (RFC 2397): <c>data:[&lt;mediatype&gt;][;base64],&lt;data&gt;</c>.
/// </summary>
/// <remarks>
/// Parsing is lenient, as in browsers: the payload is percent-decoded, characters outside ASCII are taken as
/// UTF-8, and base64 data may contain whitespace and may lack its padding.
/// </remarks>
internal sealed class DataUri
{
	private DataUri(string mediaType, string? charset, byte[] data)
	{
		this.MediaType = mediaType;
		this.Charset = charset;
		this.Data = data;
	}

	/// <summary>Gets the media type, lowercased and without parameters ("image/png"). Defaults to "text/plain".</summary>
	public string MediaType { get; }

	/// <summary>Gets the charset parameter, or null.</summary>
	public string? Charset { get; }

	/// <summary>Gets the decoded bytes.</summary>
	public byte[] Data { get; }

	/// <summary>Returns true when <paramref name="uri"/> is a data: URI (leading whitespace ignored).</summary>
	public static bool IsDataUri(string? uri)
	{
		if (uri == null)
		{
			return false;
		}

		int i = 0;
		while (i < uri.Length && uri[i] <= ' ')
		{
			i++;
		}

		return string.Compare(uri, i, "data:", 0, 5, StringComparison.OrdinalIgnoreCase) == 0;
	}

	/// <summary>
	/// Parses a data: URI.
	/// </summary>
	/// <param name="uri">The URI text.</param>
	/// <param name="maxBytes">The maximum decoded size; larger payloads are rejected.</param>
	/// <returns>The decoded URI, or null when it is not a valid data: URI or exceeds <paramref name="maxBytes"/>.</returns>
	public static DataUri? Parse(string? uri, long maxBytes = 32L * 1024 * 1024)
	{
		if (!IsDataUri(uri))
		{
			return null;
		}

		string text = uri!.Trim();
		int comma = text.IndexOf(',');
		if (comma < 0)
		{
			return null;
		}

		string header = text.Substring(5, comma - 5);
		string payload = text.Substring(comma + 1);

		string mediaType = "text/plain";
		string? charset = null;
		bool base64 = false;
		string[] parts = header.Split(';');
		for (int i = 0; i < parts.Length; i++)
		{
			string part = parts[i].Trim();
			if (i == 0)
			{
				if (part.IndexOf('/') > 0)
				{
					mediaType = part.ToLowerInvariant();
				}

				continue;
			}

			if (i == parts.Length - 1 && string.Equals(part, "base64", StringComparison.OrdinalIgnoreCase))
			{
				base64 = true;
			}
			else if (part.StartsWith("charset=", StringComparison.OrdinalIgnoreCase))
			{
				charset = part.Substring(8).Trim('"', ' ');
			}
		}

		if ((base64 ? (payload.Length / 4 * 3) : payload.Length / 3) > maxBytes)
		{
			return null;
		}

		byte[] bytes = PercentDecode(payload);
		if (base64)
		{
			byte[]? decoded = DecodeBase64(bytes);
			if (decoded == null)
			{
				return null;
			}

			bytes = decoded;
		}

		if (bytes.Length > maxBytes)
		{
			return null;
		}

		return new DataUri(mediaType, charset, bytes);
	}

	/// <summary>
	/// Decodes the data as text, using the charset parameter (UTF-8 by default) or a byte order mark.
	/// </summary>
	/// <returns>The text.</returns>
	public string GetText() => DecodeText(this.Data, this.Charset);

	/// <summary>Decodes bytes as text with a BOM, else the given charset, else UTF-8.</summary>
	internal static string DecodeText(byte[] data, string? charset)
	{
		Encoding encoding = new UTF8Encoding(false);
		if (charset != null)
		{
			try
			{
				encoding = Encoding.GetEncoding(charset);
			}
			catch (ArgumentException)
			{
				// Unknown charset: keep UTF-8.
			}
		}

		using var reader = new StreamReader(new MemoryStream(data), encoding, detectEncodingFromByteOrderMarks: true);
		return reader.ReadToEnd();
	}

	private static byte[] PercentDecode(string text)
	{
		var output = new MemoryStream(text.Length);
		for (int i = 0; i < text.Length; i++)
		{
			char c = text[i];
			if (c == '%' && i + 2 < text.Length && Hex(text[i + 1]) >= 0 && Hex(text[i + 2]) >= 0)
			{
				output.WriteByte((byte)((Hex(text[i + 1]) * 16) + Hex(text[i + 2])));
				i += 2;
			}
			else if (c < 0x80)
			{
				output.WriteByte((byte)c);
			}
			else
			{
				int length = char.IsHighSurrogate(c) && i + 1 < text.Length ? 2 : 1;
				byte[] utf8 = Encoding.UTF8.GetBytes(text.Substring(i, length));
				output.Write(utf8, 0, utf8.Length);
				i += length - 1;
			}
		}

		return output.ToArray();

		static int Hex(char h)
		{
			if (h >= '0' && h <= '9')
			{
				return h - '0';
			}

			h = (char)(h | 0x20);
			return h >= 'a' && h <= 'f' ? h - 'a' + 10 : -1;
		}
	}

	private static byte[]? DecodeBase64(byte[] ascii)
	{
		var builder = new StringBuilder(ascii.Length);
		foreach (byte b in ascii)
		{
			char c = (char)b;
			if (c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\f')
			{
				continue;
			}

			// The URL-safe alphabet is accepted too.
			builder.Append(c == '-' ? '+' : c == '_' ? '/' : c);
		}

		while (builder.Length > 0 && builder[builder.Length - 1] == '=')
		{
			builder.Length--;
		}

		switch (builder.Length % 4)
		{
			case 1:
				return null;
			case 2:
				builder.Append("==");
				break;
			case 3:
				builder.Append('=');
				break;
		}

		try
		{
			return Convert.FromBase64String(builder.ToString());
		}
		catch (FormatException)
		{
			return null;
		}
	}
}
