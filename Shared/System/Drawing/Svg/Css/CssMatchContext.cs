// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;

namespace System.Drawing.Svg.Css;

/// <summary>
/// Per-run caches for selector matching: element sibling lists and of-type positions.
/// Not thread-safe; create one per cascade run. The tree must not change while it is used.
/// </summary>
internal sealed class CssMatchContext
{
	private readonly Dictionary<SvgElement, SvgElement[]> childLists = new();
	private readonly Dictionary<SvgElement, (int Index, int Count)> typeIndexes = new();
	private SvgElement[]? lastList;
	private SvgElement? lastParent;

	/// <summary>
	/// Gets the comparison of element names: case-sensitive in SVG, not in HTML (whose element names are in lowercase
	/// in the tree).
	/// </summary>
	public StringComparison TypeComparison { get; init; } = StringComparison.Ordinal;

	/// <summary>Returns the element's 0-based position among its element siblings, and their count.</summary>
	public (int Index, int Count) GetChildIndex(SvgElement element)
	{
		SvgElement[] siblings = this.GetSiblings(element);
		return (IndexIn(siblings, element), siblings.Length);
	}

	/// <summary>Returns the element's 0-based position among its siblings of the same type, and their count.</summary>
	public (int Index, int Count) GetTypeIndex(SvgElement element)
	{
		if (element.Parent == null)
		{
			return (0, 1);
		}

		if (this.typeIndexes.TryGetValue(element, out (int, int) cached))
		{
			return cached;
		}

		// Compute for all children of the parent at once.
		SvgElement[] siblings = this.GetSiblings(element);
		var counts = new Dictionary<(string, string), int>();
		foreach (SvgElement sibling in siblings)
		{
			var key = (sibling.LocalName, sibling.NamespaceUri);
			counts.TryGetValue(key, out int seen);
			counts[key] = seen + 1;
			this.typeIndexes[sibling] = (seen, 0);
		}

		foreach (SvgElement sibling in siblings)
		{
			this.typeIndexes[sibling] = (this.typeIndexes[sibling].Index, counts[(sibling.LocalName, sibling.NamespaceUri)]);
		}

		return this.typeIndexes[element];
	}

	/// <summary>Returns the previous element sibling, or null.</summary>
	public SvgElement? PreviousElementSibling(SvgElement element)
	{
		if (element.Parent == null)
		{
			return null;
		}

		SvgElement[] siblings = this.GetSiblings(element);
		int index = IndexIn(siblings, element);
		return index > 0 ? siblings[index - 1] : null;
	}

	/// <summary>Returns the next element sibling, or null.</summary>
	public SvgElement? NextElementSibling(SvgElement element)
	{
		if (element.Parent == null)
		{
			return null;
		}

		SvgElement[] siblings = this.GetSiblings(element);
		int index = IndexIn(siblings, element);
		return index >= 0 && index < siblings.Length - 1 ? siblings[index + 1] : null;
	}

	/// <summary>Binary search by <see cref="SvgNode.IndexInParent"/>, which grows along the sibling list.</summary>
	private static int IndexIn(SvgElement[] siblings, SvgElement element)
	{
		int target = element.IndexInParent;
		int low = 0, high = siblings.Length - 1;
		while (low <= high)
		{
			int mid = (low + high) >> 1;
			int value = siblings[mid].IndexInParent;
			if (value == target)
			{
				return mid;
			}

			if (value < target)
			{
				low = mid + 1;
			}
			else
			{
				high = mid - 1;
			}
		}

		return -1;
	}

	private SvgElement[] GetSiblings(SvgElement element)
	{
		SvgElement? parent = element.Parent;
		if (parent == null)
		{
			return [element];
		}

		if (ReferenceEquals(parent, this.lastParent))
		{
			return this.lastList!;
		}

		if (!this.childLists.TryGetValue(parent, out SvgElement[]? list))
		{
			int count = 0;
			foreach (SvgNode node in parent.Children)
			{
				if (node is SvgElement)
				{
					count++;
				}
			}

			list = new SvgElement[count];
			int i = 0;
			foreach (SvgNode node in parent.Children)
			{
				if (node is SvgElement child)
				{
					list[i++] = child;
				}
			}

			this.childLists.Add(parent, list);
		}

		this.lastParent = parent;
		this.lastList = list;
		return list;
	}
}
