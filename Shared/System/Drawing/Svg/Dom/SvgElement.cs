// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Dom;

/// <summary>
/// An element of the parsed SVG tree.
/// </summary>
/// <remarks>
/// <para>
/// Attribute names are stored as written for un-prefixed attributes ("fill", "viewBox").
/// Attributes in the XLink namespace are stored as "xlink:href" etc. and <c>href</c> without a
/// prefix (SVG 2) is also stored as "href"; use <see cref="Href"/> to read either. "xml:space" and
/// "xml:lang" keep their prefix. Attributes of other namespaces are stored as "{namespace}local".
/// </para>
/// <para>
/// <see cref="Specified"/> (the CSS cascade result) and <see cref="Style"/> (computed values) are
/// filled in by the loader pipeline and never change afterwards.
/// </para>
/// </remarks>
internal sealed class SvgElement : SvgNode
{
	private static readonly SvgNode[] NoChildren = [];
	private readonly SvgAttributeMap attributes = new();
	private List<SvgNode>? children;
	private object? paintServerInfo;

	public SvgElement(string localName, string namespaceUri, SvgDocumentModel document)
	{
		this.LocalName = localName;
		this.NamespaceUri = namespaceUri;
		this.Document = document;
	}

	/// <summary>Gets the element's local name ("rect", "linearGradient"), case preserved.</summary>
	public string LocalName { get; }

	/// <summary>Gets the namespace URI; <see cref="SvgNames.SvgNamespace"/> for SVG elements.</summary>
	public string NamespaceUri { get; }

	/// <summary>Gets a value indicating whether this is an element in the SVG namespace.</summary>
	public bool IsSvg => this.NamespaceUri == SvgNames.SvgNamespace;

	/// <summary>Gets the document that owns this element.</summary>
	public SvgDocumentModel Document { get; }

	/// <summary>Gets the child nodes in document order.</summary>
	public IReadOnlyList<SvgNode> Children => (IReadOnlyList<SvgNode>?)this.children ?? NoChildren;

	/// <summary>Gets the attributes (see the class remarks for the naming).</summary>
	public SvgAttributeMap Attributes => this.attributes;

	/// <summary>Gets the element's id, or null.</summary>
	public string? Id => this.GetAttribute("id");

	/// <summary>Gets the reference in <c>href</c> (SVG 2) or <c>xlink:href</c>, or null. <c>href</c> wins when both are present.</summary>
	public string? Href => this.GetAttribute("href") ?? this.GetAttribute("xlink:href");

	/// <summary>
	/// Gets the cascaded (specified) property values: property name → value text, after the CSS cascade
	/// (user agent sheet, presentation attributes, author sheets, inline style, !important).
	/// Only properties that were specified somewhere appear. Filled by the CSS cascade.
	/// </summary>
	public SvgAttributeMap Specified { get; } = new();

	/// <summary>
	/// Gets or sets the computed style. Filled by the style resolver after the cascade.
	/// </summary>
	public ComputedStyle Style { get; set; } = ComputedStyle.Initial;

	/// <summary>
	/// Gets or sets what the renderer derived from this element as a paint server, independently of any render
	/// (see <see cref="Paint.SvgPaintServer.TryGetSolidColor"/>): an immutable object, or null until a render asks.
	/// Renders of the same document on several threads read and write it; a race only computes the value twice. The
	/// loader's mutations clear it (the document is immutable once loaded, so in practice it is never stale).
	/// </summary>
	internal object? PaintServerInfo
	{
		get => Volatile.Read(ref this.paintServerInfo);
		set => Volatile.Write(ref this.paintServerInfo, value);
	}

	/// <summary>Gets the child elements (skipping text nodes).</summary>
	public IEnumerable<SvgElement> ChildElements
	{
		get
		{
			IReadOnlyList<SvgNode> nodes = this.Children;
			for (int i = 0; i < nodes.Count; i++)
			{
				if (nodes[i] is SvgElement element)
				{
					yield return element;
				}
			}
		}
	}

	/// <summary>Returns the attribute value, or null when absent.</summary>
	public string? GetAttribute(string name) => this.attributes.TryGetValue(name, out string? value) ? value : null;

	/// <summary>Returns true when the attribute is present.</summary>
	public bool HasAttribute(string name) => this.attributes.ContainsKey(name);

	/// <summary>Returns true for an SVG element with the given local name.</summary>
	public bool Is(string localName) => this.IsSvg && this.LocalName == localName;

	/// <summary>Returns the concatenated character data of all descendant text nodes.</summary>
	public string GetTextContent()
	{
		var builder = new global::System.Text.StringBuilder();
		AppendText(this, builder);
		return builder.ToString();

		static void AppendText(SvgElement element, global::System.Text.StringBuilder builder)
		{
			IReadOnlyList<SvgNode> nodes = element.Children;
			for (int i = 0; i < nodes.Count; i++)
			{
				SvgNode node = nodes[i];
				if (node is SvgTextNode text)
				{
					builder.Append(text.Text);
				}
				else if (node is SvgElement child)
				{
					AppendText(child, builder);
				}
			}
		}
	}

	// Mutation is internal to the loader.
	internal void SetAttribute(string name, string value)
	{
		this.attributes[name] = value;
		this.PaintServerInfo = null;
	}

	internal void AppendChild(SvgNode node)
	{
		this.PaintServerInfo = null;
		node.Parent = this;
		this.children ??= new List<SvgNode>(2);
		node.IndexInParent = this.children.Count;
		this.children.Add(node);
	}

	// Replaces the children: nodes can come from another element, which must not be used after it.
	internal void SetChildren(IEnumerable<SvgNode> nodes)
	{
		SvgNode[] added = nodes.ToArray();
		this.children?.Clear();
		foreach (SvgNode node in added)
		{
			this.AppendChild(node);
		}
	}

	/// <inheritdoc/>
	public override string ToString() => this.Id is { } id ? $"<{this.LocalName} id=\"{id}\">" : $"<{this.LocalName}>";
}
