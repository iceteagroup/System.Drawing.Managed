// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Dom;

/// <summary>
/// A node of the parsed SVG tree: an element or a run of character data.
/// The tree is built once by the loader and is read-only afterwards.
/// </summary>
internal abstract class SvgNode
{
	/// <summary>Gets or sets the parent element, null for the root.</summary>
	public SvgElement? Parent { get; internal set; }

	/// <summary>Gets or sets the index of this node in <see cref="SvgElement.Children"/> of its parent.</summary>
	public int IndexInParent { get; internal set; }
}

/// <summary>
/// Character data (text or CDATA) inside an element. Only meaningful inside text content elements and &lt;style&gt;.
/// </summary>
internal sealed class SvgTextNode : SvgNode
{
	public SvgTextNode(string text)
	{
		this.Text = text;
	}

	/// <summary>Gets the raw character data, entities already expanded.</summary>
	public string Text { get; }
}
