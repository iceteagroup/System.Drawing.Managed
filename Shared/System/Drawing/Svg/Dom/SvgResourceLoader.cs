// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Css;
using System.Text.RegularExpressions;

namespace System.Drawing.Svg.Dom;

/// <summary>
/// Collects and fetches external resources at load time through the resolver. Implemented in workstream A.
/// </summary>
/// <remarks>
/// Finds references in href attributes of image / use / feImage / pattern / gradients / filter / textPath,
/// url() in presentation attributes and style sheets, @import, xml-stylesheet. Skips "#fragment" and data: URIs.
/// Resolves against <see cref="SvgDocumentModel.BaseUri"/>; without a resolver every external reference gets
/// a <see cref="SvgWarningKind.BrokenReference"/> warning. SVG documents are loaded with
/// <see cref="SvgDocumentLoader.LoadNested"/> (cycle detection by URL, MaxExternalResources limit) and stored with
/// <see cref="SvgDocumentModel.AddExternalDocument"/>; other resources as bytes (size-capped by MaxInputBytes).
/// Imported style sheets are appended to <see cref="SvgDocumentModel.StyleSheets"/> before their importer.
/// <para>Details:</para>
/// <list type="bullet">
/// <item>Consumers look resources up with the key from <see cref="TryResolveReference"/>: <see cref="Uri.AbsoluteUri"/>
/// without its fragment (or, without an absolute base URI, the normalised relative reference).</item>
/// <item>Nested documents are loaded with <see cref="SvgDocumentLoader.LoadNestedAsync"/>, which fetches their own
/// references first. The fetch counter, the caches and the cycle detection are shared by the whole load.
/// A reference from a document to its own URL maps to the document itself; any other reference to a document
/// that is still loading higher up the chain is a <see cref="SvgWarningKind.Cycle"/> and is not followed.</item>
/// <item><c>&lt;image&gt;</c> and <c>&lt;feImage&gt;</c> targets are requested as <see cref="SvgResourceKind.Image"/>
/// (<see cref="SvgResourceKind.SvgDocument"/> for a .svg/.svgz path) and stored as bytes; when the bytes are an SVG
/// document it is also loaded and stored as a nested document. Fonts (<c>@font-face src</c>) are stored as bytes.</item>
/// <item><c>@import</c> of a <c>data:</c> URI is inlined; imports whose media does not match are skipped. The URLs inside
/// an imported sheet are resolved against the document's base URI, not the sheet's (known limitation).</item>
/// <item>Warnings of nested documents are copied to the referencing document, prefixed with the nested URL.</item>
/// <item><see cref="FetchAllAsync"/> calls <see cref="ISvgAsyncResourceResolver.ResolveAsync"/> when the resolver
/// implements it; other resolvers, and <see cref="FetchAll"/>, call <see cref="ISvgResourceResolver.Resolve"/>.</item>
/// </list>
/// </remarks>
internal static class SvgResourceLoader
{
	private static readonly Regex SchemePattern = new("^[A-Za-z][A-Za-z0-9+.-]+:", RegexOptions.CultureInvariant);

	private static readonly Uri RelativeBase = new("http://relative.invalid/");

	private static readonly HashSet<string> UrlProperties = new(StringComparer.Ordinal)
	{
		"fill", "stroke", "clip-path", "mask", "filter", "marker", "marker-start", "marker-mid", "marker-end",
	};

	/// <summary>Fetches every external resource of the document synchronously.</summary>
	/// <param name="model">The document.</param>
	public static void FetchAll(SvgDocumentModel model)
	{
		if (model == null)
		{
			throw new ArgumentNullException(nameof(model));
		}

		// With async: false every await below completes synchronously.
		new Session(model.Options, async: false, CancellationToken.None).FetchAsync(model, new HashSet<string>(StringComparer.Ordinal)).GetAwaiter().GetResult();
	}

	/// <summary>Fetches every external resource of the document, asynchronously when the resolver supports it.</summary>
	/// <param name="model">The document.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>The task.</returns>
	public static Task FetchAllAsync(SvgDocumentModel model, CancellationToken cancellationToken)
	{
		if (model == null)
		{
			throw new ArgumentNullException(nameof(model));
		}

		return new Session(model.Options, async: true, cancellationToken).FetchAsync(model, new HashSet<string>(StringComparer.Ordinal));
	}

	/// <summary>
	/// Resolves a reference (href or url() content) against a document's base URI.
	/// </summary>
	/// <param name="model">The referencing document.</param>
	/// <param name="reference">The reference as written.</param>
	/// <param name="key">The lookup key for <see cref="SvgDocumentModel.GetExternalDocument"/> and
	/// <see cref="SvgDocumentModel.GetExternalResource"/>.</param>
	/// <param name="fragment">The fragment without "#", or null.</param>
	/// <returns>False for same-document references ("#id", empty), data: URIs and unusable references.</returns>
	public static bool TryResolveReference(SvgDocumentModel model, string? reference, out string key, out string? fragment)
		=> TryResolve(model.BaseUri, reference, out _, out key, out fragment);

	/// <summary>Returns the key of a URI itself (absolute URI without fragment, or the relative text).</summary>
	internal static string? GetKey(Uri? uri)
	{
		if (uri == null)
		{
			return null;
		}

		if (uri.IsAbsoluteUri)
		{
			// Exactly Uri.AbsoluteUri without the fragment: the form the renderer looks resources up with.
			string absolute = uri.AbsoluteUri;
			int fragment = absolute.IndexOf('#');
			return fragment >= 0 ? absolute.Substring(0, fragment) : absolute;
		}

		string text = uri.OriginalString;
		int hash = text.IndexOf('#');
		return hash >= 0 ? text.Substring(0, hash) : text;
	}

	/// <summary>See <see cref="TryResolveReference"/>; also returns the URI to request.</summary>
	internal static bool TryResolve(Uri? baseUri, string? reference, out Uri uri, out string key, out string? fragment)
	{
		uri = RelativeBase;
		key = string.Empty;
		fragment = null;
		if (reference == null)
		{
			return false;
		}

		string text = reference.Trim();
		int hash = text.IndexOf('#');
		if (hash >= 0)
		{
			fragment = text.Substring(hash + 1);
			text = text.Substring(0, hash);
		}

		if (text.Length == 0 || DataUri.IsDataUri(text) || SvgXmlLoader.IsScriptUrl(text))
		{
			return false;
		}

		try
		{
			if (SchemePattern.IsMatch(text))
			{
				if (!Uri.TryCreate(text, UriKind.Absolute, out Uri? absolute))
				{
					return false;
				}

				uri = absolute;
			}
			else if (baseUri != null && baseUri.IsAbsoluteUri)
			{
				uri = new Uri(baseUri, text);
			}
			else
			{
				// No absolute base: resolve relative to a placeholder and keep the relative result.
				Uri start = baseUri == null ? RelativeBase : new Uri(RelativeBase, baseUri.OriginalString);
				var combined = new Uri(start, text);
				if (!string.Equals(combined.Host, RelativeBase.Host, StringComparison.OrdinalIgnoreCase))
				{
					uri = combined;
				}
				else
				{
					uri = new Uri(combined.GetComponents(UriComponents.PathAndQuery, UriFormat.UriEscaped).TrimStart('/'), UriKind.Relative);
				}
			}
		}
		catch (UriFormatException)
		{
			return false;
		}

		key = GetKey(uri)!;
		return key.Length > 0;
	}

	/// <summary>The state shared by a whole load: caches, counters and the chain of documents being loaded.</summary>
	private sealed class Session
	{
		private readonly SvgLoadOptions options;
		private readonly bool async;
		private readonly CancellationToken cancellationToken;
		private readonly Dictionary<string, SvgDocumentModel?> documents = new(StringComparer.Ordinal);
		private readonly Dictionary<string, byte[]?> resources = new(StringComparer.Ordinal);
		private int fetchCount;
		private bool limitWarned;

		public Session(SvgLoadOptions options, bool async, CancellationToken cancellationToken)
		{
			this.options = options;
			this.async = async;
			this.cancellationToken = cancellationToken;
		}

		private SvgLimits Limits => this.options.Limits ?? new SvgLimits();

		/// <summary>Fetches the references of <paramref name="model"/>. <paramref name="chain"/> holds the keys of the documents being loaded.</summary>
		public async Task FetchAsync(SvgDocumentModel model, HashSet<string> chain)
		{
			string? selfKey = GetKey(model.BaseUri);
			var innerChain = new HashSet<string>(chain, StringComparer.Ordinal);
			if (selfKey != null)
			{
				innerChain.Add(selfKey);
			}

			var references = new List<(string Reference, SvgResourceKind Kind)>();
			await this.ExpandStyleSheetsAsync(model, references).ConfigureAwait(false);
			CollectElementReferences(model, references);

			var done = new HashSet<string>(StringComparer.Ordinal);
			foreach ((string reference, SvgResourceKind kind) in references)
			{
				this.cancellationToken.ThrowIfCancellationRequested();
				if (!TryResolve(model.BaseUri, reference, out Uri uri, out string key, out _) || !done.Add(key + "|" + kind))
				{
					continue;
				}

				if (key == selfKey)
				{
					if (kind == SvgResourceKind.SvgDocument)
					{
						model.AddExternalDocument(key, model);
					}

					continue;
				}

				switch (kind)
				{
					case SvgResourceKind.SvgDocument:
						await this.FetchDocumentAsync(model, uri, key, innerChain).ConfigureAwait(false);
						break;
					case SvgResourceKind.Image:
						// The request kind tells the resolver what is expected: an SVG document for .svg/.svgz.
						byte[]? bytes = await this.FetchBytesAsync(model, uri, key, IsSvgPath(uri) ? SvgResourceKind.SvgDocument : kind).ConfigureAwait(false);
						model.AddExternalResource(key, bytes);
						if (bytes != null && LooksLikeSvg(bytes))
						{
							await this.FetchDocumentAsync(model, uri, key, innerChain, bytes).ConfigureAwait(false);
						}

						break;
					default:
						model.AddExternalResource(key, await this.FetchBytesAsync(model, uri, key, kind).ConfigureAwait(false));
						break;
				}
			}
		}

		private static bool IsSvgPath(Uri uri)
		{
			string path = uri.IsAbsoluteUri ? uri.AbsolutePath : GetKey(uri)!;
			int query = path.IndexOf('?');
			if (query >= 0)
			{
				path = path.Substring(0, query);
			}

			return path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".svgz", StringComparison.OrdinalIgnoreCase);
		}

		private static bool LooksLikeSvg(byte[] bytes)
		{
			if (bytes.Length >= 2 && bytes[0] == 0x1F && bytes[1] == 0x8B)
			{
				return true;
			}

			int i = 0;
			if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
			{
				i = 3;
			}

			while (i < bytes.Length && (bytes[i] == ' ' || bytes[i] == '\t' || bytes[i] == '\r' || bytes[i] == '\n'))
			{
				i++;
			}

			return i < bytes.Length && bytes[i] == '<';
		}

		private static void CollectElementReferences(SvgDocumentModel model, List<(string, SvgResourceKind)> references)
		{
			if (model.Root == null)
			{
				return;
			}

			var stack = new Stack<SvgElement>();
			stack.Push(model.Root);
			while (stack.Count > 0)
			{
				SvgElement element = stack.Pop();
				if (element.IsSvg && element.Href is { } rawHref)
				{
					string href = XmlBase.Apply(element, rawHref);
					switch (element.LocalName)
					{
						case "image":
						case "feImage":
							references.Add((href, SvgResourceKind.Image));
							break;
						case "use":
						case "pattern":
						case "linearGradient":
						case "radialGradient":
						case "filter":
						case "textPath":
						case "tref":
							references.Add((href, SvgResourceKind.SvgDocument));
							break;
					}
				}

				foreach (KeyValuePair<string, string> attribute in element.Attributes)
				{
					if (UrlProperties.Contains(attribute.Key) && attribute.Value.IndexOf("url", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						CollectUrls(attribute.Value, references);
					}
				}

				if (element.GetAttribute("style") is { } style && style.IndexOf("url", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					CollectDeclarationUrls(CssParser.ParseDeclarationList(style), references);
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
		}

		private static void CollectDeclarationUrls(IReadOnlyList<CssDeclaration> declarations, List<(string, SvgResourceKind)> references)
		{
			foreach (CssDeclaration declaration in declarations)
			{
				if (UrlProperties.Contains(declaration.Name))
				{
					CollectUrls(declaration.Value, references);
				}
			}
		}

		private static void CollectUrls(string value, List<(string, SvgResourceKind)> references, SvgResourceKind kind = SvgResourceKind.SvgDocument)
		{
			List<CssToken> tokens = CssTokenizer.Tokenize(value);
			int end = tokens.Count - 1;
			for (int i = 0; i < end;)
			{
				if (CssParser.GetUrl(tokens, i, end, allowString: false, out int next) is { } url)
				{
					references.Add((url, kind));
				}

				i = next;
			}
		}

		/// <summary>Replaces each style sheet by its imports (recursively) followed by itself, and collects url() references.</summary>
		private async Task ExpandStyleSheetsAsync(SvgDocumentModel model, List<(string, SvgResourceKind)> references)
		{
			if (model.StyleSheets.Count == 0)
			{
				return;
			}

			var expanded = new List<string>();
			foreach (string text in model.StyleSheets)
			{
				await this.ExpandImportsAsync(model, text, expanded, references, new HashSet<string>(StringComparer.Ordinal), 0).ConfigureAwait(false);
			}

			model.StyleSheets.Clear();
			model.StyleSheets.AddRange(expanded);
		}

		private async Task ExpandImportsAsync(SvgDocumentModel model, string text, List<string> output, List<(string, SvgResourceKind)> references, HashSet<string> importChain, int depth)
		{
			CssStyleSheet sheet = CssParser.ParseStyleSheet(text);
			foreach (CssImport import in sheet.Imports)
			{
				if (!CssMedia.Matches(import.Media))
				{
					continue;
				}

				string? imported = null;
				if (DataUri.IsDataUri(import.Url))
				{
					imported = DataUri.Parse(import.Url, this.Limits.MaxInputBytes)?.GetText();
				}
				else if (TryResolve(model.BaseUri, import.Url, out Uri uri, out string key, out _))
				{
					if (importChain.Contains(key) || depth >= 16)
					{
						model.Warn(SvgWarningKind.Cycle, $"The style sheet '{key}' imports itself; the cycle was broken.");
						continue;
					}

					byte[]? bytes = await this.FetchBytesAsync(model, uri, key, SvgResourceKind.StyleSheet).ConfigureAwait(false);
					if (bytes != null)
					{
						imported = DataUri.DecodeText(bytes, null);
						importChain.Add(key);
						await this.ExpandImportsAsync(model, imported, output, references, importChain, depth + 1).ConfigureAwait(false);
						importChain.Remove(key);
						continue;
					}
				}

				if (imported != null && depth < 16)
				{
					await this.ExpandImportsAsync(model, imported, output, references, importChain, depth + 1).ConfigureAwait(false);
				}
			}

			foreach (CssStyleRule rule in sheet.Rules)
			{
				CollectDeclarationUrls(rule.Declarations, references);
			}

			foreach (IReadOnlyList<CssDeclaration> fontFace in sheet.FontFaces)
			{
				foreach (CssDeclaration declaration in fontFace)
				{
					if (declaration.Name == "src")
					{
						CollectUrls(declaration.Value, references, SvgResourceKind.Font);
					}
				}
			}

			output.Add(text);
		}

		private async Task FetchDocumentAsync(SvgDocumentModel model, Uri uri, string key, HashSet<string> chain, byte[]? bytes = null)
		{
			if (this.documents.TryGetValue(key, out SvgDocumentModel? cached))
			{
				model.AddExternalDocument(key, cached);
				return;
			}

			if (chain.Contains(key))
			{
				model.Warn(SvgWarningKind.Cycle, $"The external document '{key}' references itself through other documents; the cycle was broken.");

				// Drop the raw bytes an <image> fetch stored too, so the renderer cannot parse them into one more level.
				model.AddExternalResource(key, null);
				return;
			}

			bytes ??= await this.FetchBytesAsync(model, uri, key, SvgResourceKind.SvgDocument).ConfigureAwait(false);
			SvgDocumentModel? nested = null;
			if (bytes != null)
			{
				SvgDocumentModel? partial = null;
				try
				{
					nested = await SvgDocumentLoader.LoadNestedAsync(new MemoryStream(bytes, writable: false), this.options, uri, async m =>
					{
						partial = m;
						await this.FetchAsync(m, chain).ConfigureAwait(false);
					}).ConfigureAwait(false);
				}
				catch (OperationCanceledException) when (this.cancellationToken.IsCancellationRequested)
				{
					throw;
				}
				catch (Exception ex)
				{
					nested = null;
					model.Warn(SvgWarningKind.BrokenReference, $"The external document '{key}' could not be loaded: {ex.Message}");
				}

				if (nested != null || partial != null)
				{
					foreach (SvgWarning warning in (nested ?? partial)!.Warnings)
					{
						model.Warnings.Add(warning with { Message = $"In '{key}': {warning.Message}" });
					}
				}
			}

			this.documents[key] = nested;
			model.AddExternalDocument(key, nested);
		}

		private async Task<byte[]?> FetchBytesAsync(SvgDocumentModel model, Uri uri, string key, SvgResourceKind kind)
		{
			if (this.resources.TryGetValue(key, out byte[]? cached))
			{
				return cached;
			}

			byte[]? result = await this.ResolveAsync(model, uri, key, kind).ConfigureAwait(false);
			this.resources[key] = result;
			return result;
		}

		private async Task<byte[]?> ResolveAsync(SvgDocumentModel model, Uri uri, string key, SvgResourceKind kind)
		{
			ISvgResourceResolver? resolver = this.options.Resolver;
			if (resolver == null)
			{
				model.Warn(SvgWarningKind.BrokenReference, $"The external resource '{key}' was not loaded: no resource resolver is set.");
				return null;
			}

			SvgLimits limits = this.Limits;
			if (this.fetchCount >= limits.MaxExternalResources)
			{
				if (!this.limitWarned)
				{
					this.limitWarned = true;
					model.Warn(SvgWarningKind.LimitExceeded, $"More than {limits.MaxExternalResources} external resources are referenced; the rest were not loaded.");
				}

				return null;
			}

			this.fetchCount++;
			var request = new SvgResourceRequest(uri, kind, model.BaseUri);
			try
			{
				Stream? stream = this.async && resolver is ISvgAsyncResourceResolver asyncResolver
					? await asyncResolver.ResolveAsync(request, this.cancellationToken).ConfigureAwait(false)
					: resolver.Resolve(request);
				if (stream == null)
				{
					model.Warn(SvgWarningKind.BrokenReference, $"The external resource '{key}' was denied or not found.");
					return null;
				}

				using (stream)
				{
					byte[]? bytes = await this.ReadCappedAsync(stream, limits.MaxInputBytes).ConfigureAwait(false);
					if (bytes == null)
					{
						model.Warn(SvgWarningKind.LimitExceeded, $"The external resource '{key}' is larger than {limits.MaxInputBytes} bytes and was not loaded.");
					}

					return bytes;
				}
			}
			catch (OperationCanceledException) when (this.cancellationToken.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception ex)
			{
				model.Warn(SvgWarningKind.BrokenReference, $"The external resource '{key}' could not be loaded: {ex.Message}");
				return null;
			}
		}

		private async Task<byte[]?> ReadCappedAsync(Stream stream, long maxBytes)
		{
			var output = new MemoryStream();
			byte[] buffer = new byte[81920];
			long total = 0;
			while (true)
			{
				int read = this.async
					? await stream.ReadAsync(buffer, 0, buffer.Length, this.cancellationToken).ConfigureAwait(false)
					: stream.Read(buffer, 0, buffer.Length);
				if (read <= 0)
				{
					return output.ToArray();
				}

				total += read;
				if (total > maxBytes)
				{
					return null;
				}

				output.Write(buffer, 0, read);
			}
		}
	}
}
