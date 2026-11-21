// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Css;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace System.Drawing.Svg.Dom;

/// <summary>
/// Parses SVG XML into an element tree. Implemented in workstream A.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>XmlReader with DtdProcessing.Parse, XmlResolver = null (no external DTD/entities), MaxCharactersFromEntities = Limits.MaxEntityExpansion, and an input size guard.</item>
/// <item>Builds <see cref="SvgElement"/>/<see cref="SvgTextNode"/>; registers ids; attributes named per <see cref="SvgElement"/> remarks.</item>
/// <item>Collects &lt;style&gt; text (type text/css or absent) into <see cref="SvgDocumentModel.StyleSheets"/>, and xml-stylesheet PIs (href resolved later).</item>
/// <item>Drops &lt;script&gt; content, on* attributes and sets <see cref="SvgDocumentModel.ContainsScript"/>.</item>
/// <item>Enforces MaxElements / MaxDepth (skipping subtrees with a warning).</item>
/// <item>Sets <see cref="SvgDocumentModel.Root"/> to the outermost &lt;svg&gt;; a document without one gets a warning and an empty model.</item>
/// <item>Throws <see cref="SvgFormatException"/> only for malformed XML.</item>
/// </list>
/// <para>Decisions:</para>
/// <list type="bullet">
/// <item>Elements without a namespace are treated as SVG elements: files without <c>xmlns</c> are common and
/// renderers accept them. The <c>xlink</c> prefix is predeclared, so <c>xlink:href</c> without its
/// <c>xmlns:xlink</c> declaration is accepted too.</item>
/// <item>Gzip-compressed input (.svgz) is detected by its signature and decompressed; the size limit applies
/// to the compressed and to the decompressed bytes.</item>
/// <item>An input over <see cref="SvgLimits.MaxInputBytes"/>, or an internal entity expansion over
/// <see cref="SvgLimits.MaxEntityExpansion"/>, gives an empty model with a <see cref="SvgWarningKind.LimitExceeded"/>
/// warning. External entities are never resolved: a reference to one is a well-formedness error.</item>
/// <item>&lt;script&gt; elements (any namespace) are dropped with their content; <c>on*</c> attributes and
/// <c>javascript:</c> links are dropped. Each sets <see cref="SvgDocumentModel.ContainsScript"/>; the loader
/// pipeline then adds the <see cref="SvgWarningKind.ContainsScript"/> warning.</item>
/// <item>&lt;foreignObject&gt; is kept (for &lt;switch&gt;) but its content is skipped.</item>
/// <item>Whitespace-only character data is kept only inside &lt;text&gt; and &lt;style&gt;/&lt;title&gt;/&lt;desc&gt;;
/// adjacent text and CDATA sections are merged into one <see cref="SvgTextNode"/>.</item>
/// <item>An <c>xml-stylesheet</c> processing instruction (type text/css or absent, not alternate) becomes an
/// <c>@import</c> rule in <see cref="SvgDocumentModel.StyleSheets"/>, which <see cref="SvgResourceLoader"/> resolves.</item>
/// <item>Ids come from <c>id</c> (and <c>xml:id</c>); the first element in document order wins.</item>
/// </list>
/// </remarks>
internal static class SvgXmlLoader
{
	/// <summary>The XHTML namespace (for &lt;script&gt; detection).</summary>
	private const string XhtmlNamespace = "http://www.w3.org/1999/xhtml";

	/// <summary>
	/// Parses the stream into a new document model.
	/// </summary>
	/// <param name="stream">The SVG (XML) input; read to the end, not closed.</param>
	/// <param name="options">The load options.</param>
	/// <returns>The model.</returns>
	/// <exception cref="SvgFormatException">The input is not well-formed XML.</exception>
	public static SvgDocumentModel Parse(Stream stream, SvgLoadOptions options)
	{
		if (stream == null)
		{
			throw new ArgumentNullException(nameof(stream));
		}

		options ??= new SvgLoadOptions();
		SvgLimits limits = options.Limits ?? new SvgLimits();
		var model = new SvgDocumentModel(options);

		InputBytes? input = ReadInput(stream, limits.MaxInputBytes);
		if (input == null)
		{
			model.Warn(SvgWarningKind.LimitExceeded, $"The input is larger than the limit of {limits.MaxInputBytes} bytes. Nothing was loaded.");
			return model;
		}

		try
		{
			return Parse(input, model, options, limits);
		}
		finally
		{
			input.Return();
		}
	}

	/// <summary>Builds the model from the input bytes (see <see cref="Parse(Stream, SvgLoadOptions)"/>).</summary>
	private static SvgDocumentModel Parse(InputBytes input, SvgDocumentModel model, SvgLoadOptions options, SvgLimits limits)
	{
		var nameTable = new NameTable();
		var settings = new XmlReaderSettings
		{
			DtdProcessing = DtdProcessing.Parse,
			XmlResolver = null,
			MaxCharactersFromEntities = Math.Max(1, limits.MaxEntityExpansion),
			IgnoreComments = true,
			IgnoreProcessingInstructions = false,
			IgnoreWhitespace = false,
			ValidationType = ValidationType.None,
			CloseInput = false,
			NameTable = nameTable,
		};

		// Predeclare xlink so that the common "xlink:href without xmlns:xlink" files load.
		var namespaces = new XmlNamespaceManager(nameTable);
		namespaces.AddNamespace("xlink", SvgNames.XLinkNamespace);
		var context = new XmlParserContext(nameTable, namespaces, null, XmlSpace.None);

		try
		{
			using var bytes = new MemoryStream(input.Array, 0, input.Length, writable: false);
			using XmlReader reader = XmlReader.Create(bytes, settings, context);
			new Builder(model, limits).Build(reader);
		}
		catch (XmlException ex) when (ex.Message.IndexOf("MaxCharactersFromEntities", StringComparison.Ordinal) >= 0)
		{
			// The message names the setting, which is not localized.
			model = new SvgDocumentModel(options);
			model.Warn(SvgWarningKind.LimitExceeded, $"Entity expansion exceeds the limit of {limits.MaxEntityExpansion} characters. Nothing was loaded.");
			return model;
		}
		catch (XmlException ex)
		{
			throw new SvgFormatException("The SVG document is not well-formed XML: " + ex.Message, ex);
		}

		return model;
	}

	/// <summary>Returns true for a <c>javascript:</c> (or <c>vbscript:</c>) URL, ignoring leading whitespace and control characters.</summary>
	internal static bool IsScriptUrl(string value)
	{
		int i = 0;
		while (i < value.Length && value[i] <= ' ')
		{
			i++;
		}

		// Browsers also ignore tabs and newlines inside the scheme ("java\tscript:").
		var scheme = new StringBuilder();
		for (; i < value.Length && scheme.Length < 16; i++)
		{
			char c = value[i];
			if (c == '\t' || c == '\n' || c == '\r')
			{
				continue;
			}

			if (c == ':')
			{
				string name = scheme.ToString();
				return string.Equals(name, "javascript", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "vbscript", StringComparison.OrdinalIgnoreCase);
			}

			scheme.Append(c);
		}

		return false;
	}

	/// <summary>
	/// Reads the whole input into memory, gunzipping .svgz, or returns null when it exceeds <paramref name="maxBytes"/>.
	/// The bytes are in a pooled array: give it back with <see cref="InputBytes.Return"/> once parsed.
	/// </summary>
	private static InputBytes? ReadInput(Stream stream, long maxBytes)
	{
		InputBytes? raw = ReadCapped(stream, maxBytes);
		if (raw == null)
		{
			return null;
		}

		if (raw.Length >= 2 && raw.Array[0] == 0x1F && raw.Array[1] == 0x8B)
		{
			try
			{
				using var compressed = new MemoryStream(raw.Array, 0, raw.Length, writable: false);
				using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
				return ReadCapped(gzip, maxBytes);
			}
			catch (InvalidDataException ex)
			{
				throw new SvgFormatException("The compressed SVG document is corrupt: " + ex.Message, ex);
			}
			finally
			{
				raw.Return();
			}
		}

		return raw;
	}

	/// <summary>
	/// Reads <paramref name="stream"/> to its end into a pooled array, sized from the stream's length when it has one
	/// (no growing copies of a large document), or returns null when it has more than <paramref name="maxBytes"/>.
	/// </summary>
	private static InputBytes? ReadCapped(Stream stream, long maxBytes)
	{
		long expected = 64 * 1024;
		if (stream.CanSeek)
		{
			try
			{
				// One more byte than the stream has, so that the end is found without growing.
				expected = Math.Max(1, Math.Min(stream.Length - stream.Position, maxBytes) + 1);
			}
			catch (NotSupportedException)
			{
			}
		}

		var result = new InputBytes((int)Math.Min(expected, InputBytes.MaxArrayLength));
		bool done = false;
		try
		{
			long total = 0;
			int read;
			while (true)
			{
				if (result.Length == result.Array.Length)
				{
					result.Grow();
				}

				read = stream.Read(result.Array, result.Length, result.Array.Length - result.Length);
				if (read <= 0)
				{
					break;
				}

				total += read;
				if (total > maxBytes)
				{
					return null;
				}

				result.Length += read;
			}

			done = true;
			return result;
		}
		finally
		{
			if (!done)
			{
				result.Return();
			}
		}
	}

	/// <summary>The input of the parser: a pooled array and the number of bytes in it.</summary>
	private sealed class InputBytes
	{
		/// <summary>The largest byte array length (ArrayCompat.MaxLength, which .NET Framework lacks).</summary>
		public const int MaxArrayLength = 0x7FFFFFC7;

		private bool returned;

		/// <summary>Initializes a new instance of the <see cref="InputBytes"/> class with room for <paramref name="capacity"/> bytes.</summary>
		/// <param name="capacity">The initial capacity.</param>
		public InputBytes(int capacity)
		{
			this.Array = Rent(capacity);
		}

		/// <summary>Gets the array (longer than <see cref="Length"/>).</summary>
		public byte[] Array { get; private set; }

		/// <summary>Gets or sets the number of bytes read.</summary>
		public int Length { get; set; }

		/// <summary>Doubles the capacity.</summary>
		public void Grow()
		{
			byte[] larger = Rent((int)Math.Min((long)this.Array.Length * 2, MaxArrayLength));
			if (larger.Length <= this.Array.Length)
			{
				throw new SvgFormatException("The SVG document is too large.");
			}

			Buffer.BlockCopy(this.Array, 0, larger, 0, this.Length);
			GiveBack(this.Array);
			this.Array = larger;
		}

		/// <summary>Gives the array back to the pool (once); the bytes must not be used afterwards.</summary>
		public void Return()
		{
			if (!this.returned)
			{
				this.returned = true;
				GiveBack(this.Array);
			}
		}

		private static byte[] Rent(int length)
#if NET
			=> System.Drawing.Engine.Memory.LargeArrayPool<byte>.Rent(length);
#else
			=> System.Buffers.ArrayPool<byte>.Shared.Rent(length);
#endif

		private static void GiveBack(byte[] array)
#if NET
			=> System.Drawing.Engine.Memory.LargeArrayPool<byte>.Return(array);
#else
			=> System.Buffers.ArrayPool<byte>.Shared.Return(array);
#endif
	}

	/// <summary>Builds the element tree from the reader.</summary>
	private sealed class Builder
	{
		private readonly SvgDocumentModel model;
		private readonly SvgLimits limits;
		private readonly List<SvgElement> open = new();
		private readonly StringBuilder text = new();
		private SvgElement? documentElement;
		private int elementCount;
		private int textDepth;
		private bool elementLimitWarned;
		private bool depthLimitWarned;

		public Builder(SvgDocumentModel model, SvgLimits limits)
		{
			this.model = model;
			this.limits = limits;
		}

		public void Build(XmlReader reader)
		{
			bool more = reader.Read();
			while (more)
			{
				bool skipped = false;
				switch (reader.NodeType)
				{
					case XmlNodeType.Element:
						skipped = this.StartElement(reader);
						break;
					case XmlNodeType.EndElement:
						this.EndElement();
						break;
					case XmlNodeType.Text:
					case XmlNodeType.CDATA:
					case XmlNodeType.Whitespace:
					case XmlNodeType.SignificantWhitespace:
						if (this.open.Count > 0)
						{
							this.text.Append(reader.Value);
						}

						break;
					case XmlNodeType.ProcessingInstruction:
						if (this.documentElement == null && string.Equals(reader.Name, "xml-stylesheet", StringComparison.Ordinal))
						{
							this.AddXmlStyleSheet(reader.Value);
						}
						else if (this.documentElement != null && this.open.Count == 0 && string.Equals(reader.Name, SvgTintInstruction.Target, StringComparison.Ordinal))
						{
							// After the root element: the tint of an SvgImage (see SvgTintInstruction); not rendered.
							this.model.TintInstruction = reader.Value;
						}

						break;
				}

				more = skipped ? !reader.EOF && reader.ReadState == ReadState.Interactive : reader.Read();
			}

			this.FinishTree();
		}

		private static bool IsWhitespace(StringBuilder builder)
		{
			for (int i = 0; i < builder.Length; i++)
			{
				char c = builder[i];
				if (c != ' ' && c != '\t' && c != '\n' && c != '\r')
				{
					return false;
				}
			}

			return true;
		}

		private static string? GetPseudoAttribute(string data, string name)
		{
			// Pseudo-attributes: name="value" or name='value'.
			int i = 0;
			while (i < data.Length)
			{
				while (i < data.Length && char.IsWhiteSpace(data[i]))
				{
					i++;
				}

				int nameStart = i;
				while (i < data.Length && data[i] != '=' && !char.IsWhiteSpace(data[i]))
				{
					i++;
				}

				string key = data.Substring(nameStart, i - nameStart);
				while (i < data.Length && char.IsWhiteSpace(data[i]))
				{
					i++;
				}

				if (i >= data.Length || data[i] != '=')
				{
					return null;
				}

				i++;
				while (i < data.Length && char.IsWhiteSpace(data[i]))
				{
					i++;
				}

				if (i >= data.Length || (data[i] != '"' && data[i] != '\''))
				{
					return null;
				}

				char quote = data[i++];
				int valueStart = i;
				int valueEnd = data.IndexOf(quote, i);
				if (valueEnd < 0)
				{
					return null;
				}

				i = valueEnd + 1;
				if (key == name)
				{
					return data.Substring(valueStart, valueEnd - valueStart).Replace("&quot;", "\"").Replace("&apos;", "'").Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&");
				}
			}

			return null;
		}

		private static bool IsCssType(string? type)
		{
			if (type == null)
			{
				return true;
			}

			int semicolon = type.IndexOf(';');
			string mime = (semicolon >= 0 ? type.Substring(0, semicolon) : type).Trim();
			return mime.Length == 0 || string.Equals(mime, "text/css", StringComparison.OrdinalIgnoreCase);
		}

		/// <summary>Handles a start tag. Returns true when the reader was moved past the element (skipped).</summary>
		private bool StartElement(XmlReader reader)
		{
			this.FlushText();
			bool isEmpty = reader.IsEmptyElement;
			string ns = reader.NamespaceURI;
			if (ns.Length == 0)
			{
				ns = SvgNames.SvgNamespace;
			}

			string localName = reader.LocalName;
			SvgElement? parent = this.open.Count > 0 ? this.open[this.open.Count - 1] : null;

			if (localName == "script" && (ns == SvgNames.SvgNamespace || ns == XhtmlNamespace))
			{
				this.model.ContainsScript = true;
				reader.Skip();
				return true;
			}

			if (this.open.Count + 1 > this.limits.MaxDepth)
			{
				if (!this.depthLimitWarned)
				{
					this.depthLimitWarned = true;
					this.model.Warn(SvgWarningKind.LimitExceeded, $"Elements nested deeper than {this.limits.MaxDepth} levels were skipped.", parent);
				}

				reader.Skip();
				return true;
			}

			if (this.elementCount >= this.limits.MaxElements)
			{
				if (!this.elementLimitWarned)
				{
					this.elementLimitWarned = true;
					this.model.Warn(SvgWarningKind.LimitExceeded, $"The document has more than {this.limits.MaxElements} elements; the rest were skipped.", parent);
				}

				reader.Skip();
				return true;
			}

			this.elementCount++;
			var element = new SvgElement(localName, ns, this.model);
			if (reader.MoveToFirstAttribute())
			{
				do
				{
					this.AddAttribute(element, reader.NamespaceURI, reader.LocalName, reader.Value);
				}
				while (reader.MoveToNextAttribute());
				reader.MoveToElement();
			}

			if (parent != null)
			{
				parent.AppendChild(element);
			}
			else if (this.documentElement == null)
			{
				this.documentElement = element;
			}

			if (element.Is("foreignObject"))
			{
				// Kept for <switch>, but its (non-SVG) content is never rendered.
				if (!isEmpty)
				{
					reader.Skip();
					return true;
				}

				return false;
			}

			if (isEmpty)
			{
				this.CloseElement(element);
				return false;
			}

			this.open.Add(element);
			if (element.Is("text"))
			{
				this.textDepth++;
			}

			return false;
		}

		private void EndElement()
		{
			if (this.open.Count == 0)
			{
				return;
			}

			this.FlushText();
			SvgElement element = this.open[this.open.Count - 1];
			this.open.RemoveAt(this.open.Count - 1);
			if (element.Is("text"))
			{
				this.textDepth--;
			}

			this.CloseElement(element);
		}

		private void CloseElement(SvgElement element)
		{
			if (element.Is("style") && IsCssType(element.GetAttribute("type")) && CssMedia.Matches(element.GetAttribute("media")))
			{
				string css = element.GetTextContent();
				if (css.Trim().Length > 0)
				{
					this.model.StyleSheets.Add(css);
				}
			}
		}

		private void AddAttribute(SvgElement element, string ns, string localName, string value)
		{
			string name;
			if (ns.Length == 0)
			{
				if (localName.Length > 2 && (localName[0] == 'o' || localName[0] == 'O') && (localName[1] == 'n' || localName[1] == 'N'))
				{
					// Event handler attributes are never run.
					this.model.ContainsScript = true;
					return;
				}

				name = localName;
			}
			else if (ns == SvgNames.XLinkNamespace)
			{
				name = "xlink:" + localName;
			}
			else if (ns == SvgNames.XmlNamespace)
			{
				name = "xml:" + localName;
			}
			else if (ns == SvgNames.XmlnsNamespace)
			{
				return;
			}
			else
			{
				name = "{" + ns + "}" + localName;
			}

			if ((name == "href" || name == "xlink:href") && IsScriptUrl(value))
			{
				this.model.ContainsScript = true;
				return;
			}

			element.SetAttribute(name, value);
		}

		private void FlushText()
		{
			if (this.text.Length == 0)
			{
				return;
			}

			SvgElement parent = this.open[this.open.Count - 1];
			bool keep = this.textDepth > 0
				|| (parent.IsSvg && (parent.LocalName == "style" || parent.LocalName == "title" || parent.LocalName == "desc"))
				|| !IsWhitespace(this.text);
			if (keep)
			{
				parent.AppendChild(new SvgTextNode(this.text.ToString()));
			}

			this.text.Clear();
		}

		private void AddXmlStyleSheet(string data)
		{
			string? href = GetPseudoAttribute(data, "href");
			if (string.IsNullOrWhiteSpace(href)
				|| !IsCssType(GetPseudoAttribute(data, "type"))
				|| string.Equals(GetPseudoAttribute(data, "alternate"), "yes", StringComparison.Ordinal))
			{
				return;
			}

			var css = new StringBuilder("@import url(\"");
			foreach (char c in href!.Trim())
			{
				if (c == '"' || c == '\\')
				{
					css.Append('\\');
				}
				else if (c < ' ')
				{
					continue;
				}

				css.Append(c);
			}

			css.Append("\")");
			string? media = GetPseudoAttribute(data, "media");
			if (!string.IsNullOrWhiteSpace(media))
			{
				css.Append(' ').Append(media!.Replace(";", string.Empty).Replace("{", string.Empty).Replace("}", string.Empty));
			}

			css.Append(';');
			this.model.StyleSheets.Add(css.ToString());
		}

		private void FinishTree()
		{
			SvgElement? root = this.documentElement;
			if (root != null && !root.Is("svg"))
			{
				root = FindFirstSvg(root);
				if (root != null)
				{
					// Detach the outermost <svg> from its non-SVG container.
					root.Parent = null;
					root.IndexInParent = 0;
				}
			}

			if (root == null)
			{
				this.model.Warn(SvgWarningKind.Unsupported, "The document has no <svg> root element. Nothing will be rendered.");
				return;
			}

			this.model.Root = root;

			// Register ids in document order (the first one wins).
			var stack = new Stack<SvgElement>();
			stack.Push(root);
			while (stack.Count > 0)
			{
				SvgElement element = stack.Pop();
				if (element.GetAttribute("id") is { Length: > 0 } id)
				{
					this.model.RegisterId(id, element);
				}

				if (element.GetAttribute("xml:id") is { Length: > 0 } xmlId)
				{
					this.model.RegisterId(xmlId, element);
				}

				IReadOnlyList<SvgNode> children = element.Children;
				for (int i = children.Count - 1; i >= 0; i--)
				{
					if (children[i] is SvgElement child)
					{
						stack.Push(child);
					}
				}
			}

			static SvgElement? FindFirstSvg(SvgElement start)
			{
				var stack = new Stack<SvgElement>();
				stack.Push(start);
				while (stack.Count > 0)
				{
					SvgElement element = stack.Pop();
					if (element.Is("svg"))
					{
						return element;
					}

					IReadOnlyList<SvgNode> children = element.Children;
					for (int i = children.Count - 1; i >= 0; i--)
					{
						if (children[i] is SvgElement child)
						{
							stack.Push(child);
						}
					}
				}

				return null;
			}
		}
	}
}
