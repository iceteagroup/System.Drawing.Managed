// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Dom;

/// <summary>
/// The parsed, styled document: the element tree plus everything resolved at load time.
/// Read-only after <see cref="SvgDocumentLoader"/> returns it.
/// </summary>
internal sealed class SvgDocumentModel
{
	private readonly Dictionary<string, SvgElement> ids = new(StringComparer.Ordinal);
	private readonly Dictionary<string, SvgDocumentModel?> externalDocuments = new(StringComparer.Ordinal);
	private readonly Dictionary<string, byte[]?> externalResources = new(StringComparer.Ordinal);

	public SvgDocumentModel(SvgLoadOptions options)
	{
		this.Options = options;
		this.BaseUri = options.BaseUri;
	}

	/// <summary>Gets the options the document was loaded with.</summary>
	public SvgLoadOptions Options { get; }

	/// <summary>Gets or sets the base URI for relative references (element <c>xml:base</c> attributes apply on top, see <see cref="XmlBase"/>).</summary>
	public Uri? BaseUri { get; set; }

	/// <summary>
	/// Gets or sets the data of the last <c>&lt;?sdm-tint ...?&gt;</c> processing instruction after the root element
	/// (see <see cref="SvgTintInstruction"/>), or null. The renderer ignores it.
	/// </summary>
	public string? TintInstruction { get; set; }

	/// <summary>Gets or sets the root &lt;svg&gt; element. Null only for documents that failed to load a root.</summary>
	public SvgElement? Root { get; set; }

	/// <summary>Gets or sets the intrinsic size in pixels (see <see cref="SvgDocument.Size"/>).</summary>
	public SizeF IntrinsicSize { get; set; } = new SizeF(300, 150);

	/// <summary>
	/// Gets or sets a value indicating whether <see cref="IntrinsicSize"/> comes from absolute root width and height
	/// (not percentages or the 300×150 default). Only then is a viewBox synthesized from it when the document is drawn
	/// into a viewport of another size.
	/// </summary>
	public bool HasDefiniteSize { get; set; }

	/// <summary>Gets the warnings collected while loading.</summary>
	public List<SvgWarning> Warnings { get; } = new();

	/// <summary>Gets the CSS texts of the &lt;style&gt; elements (and resolved @imports / xml-stylesheet PIs) in document order.</summary>
	public List<string> StyleSheets { get; } = new();

	/// <summary>Gets a value indicating whether the document contains script (never executed).</summary>
	public bool ContainsScript { get; set; }

	/// <summary>Returns the element with the given id (first one wins), or null.</summary>
	public SvgElement? GetElementById(string id) => this.ids.TryGetValue(id, out SvgElement? element) ? element : null;

	/// <summary>
	/// Returns an external SVG document fetched at load time for a URL (without fragment),
	/// or null if it was denied, failed or never referenced.
	/// </summary>
	public SvgDocumentModel? GetExternalDocument(string absoluteUrl) => this.externalDocuments.TryGetValue(absoluteUrl, out SvgDocumentModel? doc) ? doc : null;

	/// <summary>
	/// Returns the bytes of an external resource (image, font) fetched at load time, or null.
	/// <c>data:</c> URIs are decoded on demand by the consumer and are not stored here.
	/// </summary>
	public byte[]? GetExternalResource(string absoluteUrl) => this.externalResources.TryGetValue(absoluteUrl, out byte[]? bytes) ? bytes : null;

	/// <summary>Adds a warning.</summary>
	public void Warn(SvgWarningKind kind, string message, SvgElement? element = null)
		=> this.Warnings.Add(new SvgWarning(kind, message, element?.Id ?? element?.LocalName));

	internal void RegisterId(string id, SvgElement element)
	{
		if (!this.ids.ContainsKey(id))
		{
			this.ids.Add(id, element);
		}
	}

	internal void AddExternalDocument(string absoluteUrl, SvgDocumentModel? document) => this.externalDocuments[absoluteUrl] = document;

	internal void AddExternalResource(string absoluteUrl, byte[]? bytes) => this.externalResources[absoluteUrl] = bytes;
}
