// Copyright (c) Ice Tea Group LLC.

using System.Text.RegularExpressions;

namespace System.Drawing.Svg.Dom;

/// <summary>
/// <c>xml:base</c> (XML Base, SVG 1.1 §5.3.4): the base URI of an element is its own <c>xml:base</c> resolved against
/// the base URI of its parent, the document's base URI at the root. Only IRI references written on elements
/// (<c>href</c> of image, use, gradients…) honour it; same-document references (<c>#id</c>) are unaffected.
/// </summary>
internal static class XmlBase
{
	private static readonly Regex SchemePattern = new("^[A-Za-z][A-Za-z0-9+.-]+:", RegexOptions.CultureInvariant);

	/// <summary>A deep placeholder: relative bases are combined from it, keeping their "../" steps.</summary>
	/// <remarks>The root the bases are combined from when the document has no absolute base URI.</remarks>
	private static readonly Uri Placeholder = new("http://xml-base.invalid/1/2/3/4/5/6/7/8/9/10/11/12/13/14/15/16/");

	/// <summary>
	/// Applies the <c>xml:base</c> attributes of <paramref name="element"/> and its ancestors to
	/// <paramref name="reference"/>. Returns <paramref name="reference"/> unchanged when no <c>xml:base</c> applies
	/// (the common case), when it is a fragment-only, <c>data:</c> or absolute reference, or when combining fails.
	/// Otherwise returns an absolute URL (the document has an absolute base URI) or a reference relative to the
	/// document's base, which the resource loader resolves as usual.
	/// </summary>
	public static string Apply(SvgElement element, string reference)
	{
		string text = reference.Trim();
		if (text.Length == 0 || text[0] == '#' || text.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
			|| SchemePattern.IsMatch(text))
		{
			return reference;
		}

		List<string>? bases = null;
		for (SvgElement? e = element; e != null; e = e.Parent)
		{
			if (e.GetAttribute("xml:base") is { } value && value.Trim().Length > 0)
			{
				(bases ??= new List<string>()).Add(value.Trim());
			}
		}

		if (bases == null)
		{
			return reference;
		}

		Uri? documentBase = element.Document.BaseUri;
		bool absoluteDocument = documentBase != null && documentBase.IsAbsoluteUri;
		try
		{
			Uri current = absoluteDocument ? documentBase! : Placeholder;
			for (int i = bases.Count - 1; i >= 0; i--)
			{
				current = new Uri(current, bases[i]);
			}

			var resolved = new Uri(current, text);
			if (absoluteDocument || !string.Equals(resolved.Host, Placeholder.Host, StringComparison.OrdinalIgnoreCase))
			{
				return resolved.OriginalString.Length > 0 && resolved.IsAbsoluteUri ? resolved.AbsoluteUri : reference;
			}

			// Relative document: express the result relative to the placeholder, i.e. to the document's base.
			return Uri.UnescapeDataString(Placeholder.MakeRelativeUri(resolved).OriginalString);
		}
		catch (UriFormatException)
		{
			return reference;
		}
	}
}
