// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Imaging;
using System.Drawing.Svg;
using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Rendering;
using System.Drawing.Svg.Styling;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace System.Drawing.Text;

/// <summary>
/// Renders the glyphs of OpenType <c>SVG</c> tables (<see cref="SvgGlyphTable"/>) with SDM's SVG renderer: the element
/// <c>glyphN</c> of the glyph's document, with the definitions it refers to, in the font's design space (y down).
/// </summary>
/// <remarks>
/// <para>
/// A small document is parsed whole, once. A large one (more than <see cref="LargeDocument"/> bytes: Noto Color Emoji
/// has one of 14 MB for 2663 glyphs, 107 MB of parsed elements) is not: for each glyph drawn, the glyph's element and
/// the elements it refers to (<c>href="#id"</c>, <c>url(#id)</c>, recursively), and the style sheets, are taken from
/// its text into a small document with the original root element, which is parsed and kept (up to
/// <see cref="MaxGlyphDocuments"/> per document). The text is that of the font file (mapped), not copied, unless it is
/// gzip-compressed.
/// </para>
/// <para>Documents are loaded with the safe defaults (no external resources). A <c>viewBox</c> on the root element
/// scales the user space to the em (its width is one em), as FreeType's reference hooks do; the root's width, height
/// and viewport mapping are not used.</para>
/// <para>The styles of a document are computed when it is loaded; a document that uses <c>currentColor</c> (or
/// <c>context-fill</c>, which is drawn as the text color) is resolved again with the text color, so the glyphs of one
/// document are drawn one at a time.</para>
/// </remarks>
internal sealed class SvgGlyphRenderer : ISvgGlyphRenderer
{
	/// <summary>The renderer.</summary>
	public static readonly SvgGlyphRenderer Instance = new();

	/// <summary>The size above which a document is not parsed whole.</summary>
	internal const int LargeDocument = 256 * 1024;

	/// <summary>The glyph documents kept per large document.</summary>
	internal const int MaxGlyphDocuments = 256;

	private static readonly Regex References = new(@"href\s*=\s*[""']#([^""']+)[""']|url\(\s*[""']?#([^)""'\s]+)", RegexOptions.CultureInvariant | RegexOptions.Compiled);

	/// <inheritdoc/>
	public object? Load(ReadOnlyMemory<byte> document)
	{
		ReadOnlySpan<byte> span = document.Span;
		ReadOnlyMemory<byte> text = span.Length > 2 && span[0] == 0x1F && span[1] == 0x8B ? Decompress(document) : document;
		return text.Length > LargeDocument ? Glyphs.Create(text) : Parse(text);
	}

	/// <inheritdoc/>
	public bool UsesForeground(object document, int glyph) => Resolve(document, glyph) is { UsesForeground: true };

	/// <inheritdoc/>
	public bool Render(object document, int glyph, float unitsPerEm, float scale, float originX, float originY, uint foreground, uint[] pixels, int width, int height)
	{
		if (Resolve(document, glyph) is not { } d || d.Model.GetElementById("glyph" + glyph.ToString(Globalization.CultureInfo.InvariantCulture)) is not { } element)
		{
			return false;
		}

		// User units to font units: 1, or the em over the width of the root's viewBox.
		float unitScale = d.ViewBoxWidth > 0 ? unitsPerEm / d.ViewBoxWidth : 1F;
		using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
		lock (d)
		{
			if (d.UsesForeground && d.StyleColor != foreground)
			{
				StyleResolver.ResolveAll(d.Model, StyleDefaults.Default with { CurrentColor = Color.FromArgb(unchecked((int)foreground)) });
				d.StyleColor = foreground;
			}

			using Graphics g = Graphics.FromImage(bitmap);
			g.Clear(Color.Transparent);
			float units = scale * unitScale;
			g.Transform = new Drawing2D.Matrix(units, 0, 0, units, originX, originY);
			SvgRenderer.RenderElement(d.Model, element, g, new RectangleF(0, 0, unitsPerEm / unitScale, unitsPerEm / unitScale), new SvgRenderOptions());
		}

		BitmapData locked = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
		try
		{
			int[] row = new int[width];
			for (int y = 0; y < height; y++)
			{
				Marshal.Copy(locked.Scan0 + (y * locked.Stride), row, 0, width);
				Buffer.BlockCopy(row, 0, pixels, y * width * 4, width * 4);
			}
		}
		finally
		{
			bitmap.UnlockBits(locked);
		}

		return true;
	}

	private static Document? Resolve(object document, int glyph) => document switch
	{
		Document d => d,
		Glyphs g => g.Get(glyph),
		_ => null,
	};

	/// <summary>Parses a whole document, or returns null when it cannot be parsed.</summary>
	private static Document? Parse(ReadOnlyMemory<byte> text)
	{
		byte[] bytes = MemoryMarshal.TryGetArray(text, out ArraySegment<byte> segment) && segment.Offset == 0 && segment.Count == segment.Array!.Length ? segment.Array : text.ToArray();
		SvgDocument parsed;
		try
		{
			using var stream = new MemoryStream(bytes, writable: false);
			parsed = SvgDocument.Load(stream, new SvgLoadOptions());
		}
		catch (Exception ex) when (ex is FormatException or Xml.XmlException or InvalidDataException or DecoderFallbackException
			or NotSupportedException or OverflowException or ArgumentException or EndOfStreamException or SvgFormatException)
		{
			return null;
		}

		if (parsed.Model.Root is not { } root)
		{
			return null;
		}

		float viewBoxWidth = Svg.Geometry.SvgGeometryParser.ParseViewBox(root.GetAttribute("viewBox")) is { Width: > 0 } box ? box.Width : 0F;
		string source = Encoding.UTF8.GetString(bytes);
		bool foreground = source.IndexOf("currentColor", StringComparison.OrdinalIgnoreCase) >= 0
			|| source.IndexOf("context-fill", StringComparison.Ordinal) >= 0
			|| source.IndexOf("context-stroke", StringComparison.Ordinal) >= 0;
		return new Document(parsed.Model, viewBoxWidth, foreground);
	}

	/// <summary>
	/// Decompresses a gzip-compressed document (SVGZ), as far as <see cref="SvgLimits.MaxInputBytes"/>, the limit the SVG
	/// loader applies to the decompressed input too. A document that is not valid gzip data, or is larger, is empty.
	/// </summary>
	private static ReadOnlyMemory<byte> Decompress(ReadOnlyMemory<byte> gzip)
	{
		long max = new SvgLimits().MaxInputBytes;
		try
		{
			using var input = new MemoryStream(gzip.ToArray(), writable: false);
			using var stream = new IO.Compression.GZipStream(input, IO.Compression.CompressionMode.Decompress);
			using var output = new MemoryStream();
			byte[] buffer = new byte[81920];
			int read;
			while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
			{
				if (output.Length + read > max)
				{
					return ReadOnlyMemory<byte>.Empty;
				}

				output.Write(buffer, 0, read);
			}

			return output.ToArray();
		}
		catch (Exception ex) when (ex is InvalidDataException or IOException or OverflowException)
		{
			// Corrupt or truncated data (a truncated stream is an EndOfStreamException, an IOException).
			return ReadOnlyMemory<byte>.Empty;
		}
	}

	/// <summary>A parsed document; its styles are resolved with <see cref="StyleColor"/> as the current color.</summary>
	private sealed class Document
	{
		public Document(SvgDocumentModel model, float viewBoxWidth, bool usesForeground)
		{
			this.Model = model;
			this.ViewBoxWidth = viewBoxWidth;
			this.UsesForeground = usesForeground;
		}

		public SvgDocumentModel Model { get; }

		public float ViewBoxWidth { get; }

		public bool UsesForeground { get; }

		public uint StyleColor { get; set; } = 0xFF000000u;
	}

	/// <summary>
	/// A large document, not parsed whole: a small document per glyph, made of the glyph's element and what it refers to.
	/// </summary>
	private sealed class Glyphs
	{
		private readonly ReadOnlyMemory<byte> text;
		private readonly string rootTag;
		private readonly string styles;
		private readonly Dictionary<int, Document?> documents = new();

		private Glyphs(ReadOnlyMemory<byte> text, string rootTag, string styles)
		{
			this.text = text;
			this.rootTag = rootTag;
			this.styles = styles;
		}

		public static Glyphs? Create(ReadOnlyMemory<byte> text)
		{
			ReadOnlySpan<byte> s = text.Span;
			int root = s.IndexOf("<svg"u8);
			if (root < 0 || TagEnd(s, root) is not int end || s[end - 2] == (byte)'/')
			{
				return null;
			}

			// The style sheets apply to every glyph.
			var styles = new StringBuilder();
			for (int at = s.IndexOf("<style"u8); at >= 0;)
			{
				int close = ElementEnd(s, at);
				if (close < 0)
				{
					break;
				}

				styles.Append(Encoding.UTF8.GetString(s.Slice(at, close - at)));
				int next = s.Slice(close).IndexOf("<style"u8);
				at = next < 0 ? -1 : close + next;
			}

			return new Glyphs(text, Encoding.UTF8.GetString(s.Slice(root, end - root)), styles.ToString());
		}

		public Document? Get(int glyph)
		{
			lock (this.documents)
			{
				if (!this.documents.TryGetValue(glyph, out Document? document))
				{
					document = this.Extract(glyph) is { } source ? Parse(Encoding.UTF8.GetBytes(source)) : null;
					if (this.documents.Count >= MaxGlyphDocuments)
					{
						this.documents.Clear();
					}

					this.documents[glyph] = document;
				}

				return document;
			}
		}

		/// <summary>The small document of a glyph: the root element, the style sheets, what the glyph refers to and the glyph.</summary>
		private string? Extract(int glyph)
		{
			ReadOnlySpan<byte> s = this.text.Span;
			string id = "glyph" + glyph.ToString(Globalization.CultureInfo.InvariantCulture);
			string? element = FindElement(s, id);
			if (element is null)
			{
				return null;
			}

			// The elements it refers to, recursively.
			var seen = new HashSet<string>(StringComparer.Ordinal) { id };
			var definitions = new StringBuilder();
			var pending = new Queue<string>();
			Enqueue(element);
			while (pending.Count > 0 && seen.Count < 4096)
			{
				string reference = pending.Dequeue();
				if (FindElement(s, reference) is { } referenced)
				{
					definitions.Append(referenced);
					Enqueue(referenced);
				}
			}

			return this.rootTag + this.styles + "<defs>" + definitions + "</defs>" + element + "</svg>";

			void Enqueue(string source)
			{
				foreach (Match m in References.Matches(source))
				{
					string r = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
					if (seen.Add(r))
					{
						pending.Enqueue(r);
					}
				}
			}
		}

		/// <summary>Returns the text of the element with the id <paramref name="id"/>, or null.</summary>
		private static string? FindElement(ReadOnlySpan<byte> s, string id)
		{
			foreach (char quote in "\"'")
			{
				byte[] pattern = Encoding.UTF8.GetBytes("id=" + quote + id + quote);
				for (int from = 0; from < s.Length;)
				{
					int at = s.Slice(from).IndexOf(pattern);
					if (at < 0)
					{
						break;
					}

					at += from;
					from = at + pattern.Length;

					// An id attribute (not xml:id, data-id...): preceded by white space, inside a start tag.
					if (at == 0 || s[at - 1] is not ((byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r'))
					{
						continue;
					}

					int start = s.Slice(0, at).LastIndexOf((byte)'<');
					if (start < 0 || s[start + 1] is (byte)'/' or (byte)'!' or (byte)'?' || IsInside(s, at, "<!--"u8, "-->"u8) || IsInside(s, at, "<![CDATA["u8, "]]>"u8))
					{
						continue;
					}

					int end = ElementEnd(s, start);
					return end < 0 ? null : Encoding.UTF8.GetString(s.Slice(start, end - start));
				}
			}

			return null;
		}

		/// <summary>Returns whether <paramref name="at"/> is inside a comment or CDATA section (opened and not closed before it).</summary>
		private static bool IsInside(ReadOnlySpan<byte> s, int at, ReadOnlySpan<byte> open, ReadOnlySpan<byte> close)
		{
			ReadOnlySpan<byte> before = s.Slice(0, at);
			int opened = before.LastIndexOf(open);
			return opened >= 0 && before.Slice(opened).IndexOf(close) < 0;
		}

		/// <summary>Returns the end (exclusive) of the start tag at <paramref name="start"/>, or null.</summary>
		private static int? TagEnd(ReadOnlySpan<byte> s, int start)
		{
			byte quote = 0;
			for (int i = start + 1; i < s.Length; i++)
			{
				byte c = s[i];
				if (quote != 0)
				{
					quote = c == quote ? (byte)0 : quote;
				}
				else if (c is (byte)'"' or (byte)'\'')
				{
					quote = c;
				}
				else if (c == (byte)'>')
				{
					return i + 1;
				}
			}

			return null;
		}

		/// <summary>Returns the end (exclusive) of the element whose start tag is at <paramref name="start"/>, or -1.</summary>
		private static int ElementEnd(ReadOnlySpan<byte> s, int start)
		{
			int depth = 0;
			int i = start;
			while (i < s.Length)
			{
				int next = s.Slice(i).IndexOf((byte)'<');
				if (next < 0)
				{
					return -1;
				}

				i += next;
				ReadOnlySpan<byte> rest = s.Slice(i);
				int skip;
				if (rest.StartsWith("<!--"u8))
				{
					skip = rest.IndexOf("-->"u8);
					i = skip < 0 ? s.Length : i + skip + 3;
				}
				else if (rest.StartsWith("<![CDATA["u8))
				{
					skip = rest.IndexOf("]]>"u8);
					i = skip < 0 ? s.Length : i + skip + 3;
				}
				else if (rest.StartsWith("<?"u8) || rest.StartsWith("<!"u8))
				{
					skip = rest.IndexOf((byte)'>');
					i = skip < 0 ? s.Length : i + skip + 1;
				}
				else if (rest.StartsWith("</"u8))
				{
					skip = rest.IndexOf((byte)'>');
					if (skip < 0)
					{
						return -1;
					}

					i += skip + 1;
					if (--depth == 0)
					{
						return i;
					}
				}
				else
				{
					if (TagEnd(s, i) is not int end)
					{
						return -1;
					}

					bool empty = s[end - 2] == (byte)'/';
					i = end;
					if (!empty)
					{
						depth++;
					}
					else if (depth == 0)
					{
						return i;
					}
				}
			}

			return -1;
		}
	}
}
