// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;

namespace System.Drawing.Svg.Tests.Dom;

/// <summary>
/// Helpers that parse test SVG text with the XML loader only (the later pipeline stages belong to other workstreams).
/// </summary>
internal static class SvgTestDocuments
{
	public static SvgDocumentModel Parse(string svg, SvgLoadOptions? options = null)
	{
		using var stream = new MemoryStream(global::System.Text.Encoding.UTF8.GetBytes(svg));
		return SvgXmlLoader.Parse(stream, options ?? new SvgLoadOptions());
	}

	public static SvgElement Get(this SvgDocumentModel model, string id)
		=> model.GetElementById(id) ?? throw new InvalidOperationException("No element with id " + id);

	public static IEnumerable<SvgElement> Descendants(SvgElement element)
	{
		foreach (SvgElement child in element.ChildElements)
		{
			yield return child;
			foreach (SvgElement descendant in Descendants(child))
			{
				yield return descendant;
			}
		}
	}
}
