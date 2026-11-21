// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;

namespace System.Drawing.Svg.Paint;

/// <summary>
/// Resolves the <c>href</c> chains of paint servers (gradient → gradient, pattern → pattern).
/// </summary>
internal static class SvgPaintReferences
{
	/// <summary>The longest href chain followed; longer chains are cut (they can only come from hostile input).</summary>
	public const int MaxChainLength = 64;

	/// <summary>
	/// Returns <paramref name="start"/> followed by the elements it references through <c>href</c>, as long as
	/// each target satisfies <paramref name="accept"/>. A cycle stops the chain at the first repeated element and
	/// adds a <see cref="SvgWarningKind.Cycle"/> warning; a missing or unsuitable target ends it silently
	/// (the attributes of the element are then used on their own, as the spec requires).
	/// </summary>
	public static List<SvgElement> BuildChain(SvgElement start, Func<SvgElement, bool> accept, Action<SvgWarningKind, string, SvgElement?>? warn)
	{
		var chain = new List<SvgElement> { start };
		SvgElement current = start;
		while (chain.Count < MaxChainLength)
		{
			string? href = current.Href;
			if (string.IsNullOrWhiteSpace(href))
			{
				break;
			}

			SvgElement? target = Resolve(current, href!.Trim());
			if (target is null)
			{
				warn?.Invoke(SvgWarningKind.BrokenReference, $"Paint server reference '{href}' was not found.", current);
				break;
			}

			if (!accept(target))
			{
				break;
			}

			if (chain.Contains(target))
			{
				warn?.Invoke(SvgWarningKind.Cycle, $"Paint server reference '{href}' forms a cycle.", current);
				break;
			}

			chain.Add(target);
			current = target;
		}

		if (chain.Count == MaxChainLength && !string.IsNullOrWhiteSpace(current.Href))
		{
			warn?.Invoke(SvgWarningKind.LimitExceeded, "Paint server href chain is too long.", start);
		}

		return chain;
	}

	/// <summary>Returns true for an SVG linearGradient or radialGradient element.</summary>
	public static bool IsGradient(SvgElement element) => element.Is("linearGradient") || element.Is("radialGradient");

	/// <summary>Returns true for an SVG pattern element.</summary>
	public static bool IsPattern(SvgElement element) => element.Is("pattern");

	/// <summary>Resolves "#id" in the same document, or "file.svg#id" in an already loaded external document.</summary>
	private static SvgElement? Resolve(SvgElement from, string reference)
	{
		SvgDocumentModel document = from.Document;
		int hash = reference.IndexOf('#');
		if (hash < 0 || hash == reference.Length - 1)
		{
			return null;
		}

		string id = reference.Substring(hash + 1);
		if (hash == 0)
		{
			return document.GetElementById(id);
		}

		string location = reference.Substring(0, hash);
		Uri? absolute;
		if (document.BaseUri is { } baseUri)
		{
			if (!Uri.TryCreate(baseUri, location, out absolute))
			{
				return null;
			}
		}
		else if (!Uri.TryCreate(location, UriKind.Absolute, out absolute))
		{
			return null;
		}

		if (document.BaseUri is { } sameBase && Uri.Compare(absolute, sameBase, UriComponents.HttpRequestUrl, UriFormat.UriEscaped, StringComparison.Ordinal) == 0)
		{
			return document.GetElementById(id);
		}

		SvgDocumentModel? external = document.GetExternalDocument(absolute.GetComponents(UriComponents.HttpRequestUrl, UriFormat.UriEscaped))
			?? document.GetExternalDocument(absolute.AbsoluteUri);
		return external?.GetElementById(id);
	}
}
