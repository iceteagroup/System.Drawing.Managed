// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Runtime.CompilerServices;

namespace System.Drawing.Svg.Styling;

/// <summary>
/// Computes <see cref="SvgElement.Style"/> for every element from <see cref="SvgElement.Specified"/>,
/// top-down, with inheritance of computed values. Implemented in workstream B.
/// </summary>
/// <remarks>
/// <para>
/// Elements of every namespace get a style, and inheritance passes through them.
/// </para>
/// <para>
/// Styles are shared: an element whose computed style equals its parent's gets the parent's instance, and
/// siblings (or cousins) with the same parent style, the same specified values and the same xml:space share one
/// instance. Invalid values are reported once per distinct (parent style, specified values) combination.
/// </para>
/// </remarks>
internal static class StyleResolver
{
	private const int MaxCacheEntries = 65536;

	private static readonly ComputedStyle DefaultInitial = CreateInitial(StyleDefaults.Default);

	/// <summary>
	/// Computes the styles of the whole document. Runs after the CSS cascade.
	/// Invalid values are ignored with an <see cref="SvgWarningKind.InvalidValue"/> warning (the property then
	/// behaves as not specified: inherited or initial).
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="options">The render-independent defaults (default font size, current color) come from here.</param>
	public static void ResolveAll(SvgDocumentModel document, StyleDefaults options)
	{
		SvgElement? root = document?.Root;
		if (root == null)
		{
			return;
		}

		options ??= StyleDefaults.Default;
		ComputedStyle initial = GetInitial(options);
		var computation = new StyleComputation(initial, options, document, options.FontSize);
		root.Style = computation.Compute(root, initial);
		computation.RootFontSize = root.Style.FontSize;

		var cache = new Dictionary<CacheKey, ComputedStyle>(CacheKeyComparer.Instance);
		var stack = new Stack<SvgElement>();
		PushChildren(stack, root);
		while (stack.Count > 0)
		{
			SvgElement element = stack.Pop();
			ComputedStyle parentStyle = element.Parent!.Style;
			var key = new CacheKey(parentStyle, element);
			if (!cache.TryGetValue(key, out ComputedStyle? style))
			{
				style = computation.Compute(element, parentStyle);
				if (cache.Count >= MaxCacheEntries)
				{
					cache.Clear();
				}

				cache[key] = style;
			}

			element.Style = style;
			PushChildren(stack, element);
		}
	}

	/// <summary>
	/// Computes the style of an element that is being instantiated in a different context: the shadow
	/// copy of a <c>&lt;use&gt;</c> target inherits from the &lt;use&gt; element, and marker / pattern / clipPath
	/// content inherits from the referencing context per spec. Returns the style the element would have
	/// with <paramref name="parentStyle"/> as its parent's computed style.
	/// </summary>
	/// <remarks>Thread-safe; reports no warnings (they were reported when the document was loaded).</remarks>
	public static ComputedStyle Compute(SvgElement element, ComputedStyle parentStyle, StyleDefaults options)
	{
		options ??= StyleDefaults.Default;
		parentStyle ??= GetInitial(options);
		SvgElement? root = element.Document.Root;
		float rootFontSize = root == null || ReferenceEquals(root, element) ? options.FontSize : root.Style.FontSize;
		var computation = new StyleComputation(GetInitial(options), options, null, rootFontSize);
		return computation.Compute(element, parentStyle);
	}

	/// <summary>Returns the initial style for the given defaults (font size, color and font family of the root's parent).</summary>
	internal static ComputedStyle GetInitial(StyleDefaults options)
		=> ReferenceEquals(options, StyleDefaults.Default) || options.Equals(StyleDefaults.Default) ? DefaultInitial : CreateInitial(options);

	private static ComputedStyle CreateInitial(StyleDefaults options) => ComputedStyle.Initial with
	{
		FontSize = options.FontSize,
		Color = options.CurrentColor,
		FontFamily = options.FontFamily ?? Array.Empty<string>(),
	};

	private static void PushChildren(Stack<SvgElement> stack, SvgElement element)
	{
		IReadOnlyList<SvgNode> children = element.Children;
		for (int i = children.Count - 1; i >= 0; i--)
		{
			if (children[i] is SvgElement child)
			{
				stack.Push(child);
			}
		}
	}

	/// <summary>Identifies a computation: the parent style instance, the specified values and xml:space.</summary>
	private readonly struct CacheKey
	{
		public readonly ComputedStyle Parent;
		public readonly SvgAttributeMap Specified;
		public readonly string? XmlSpace;
		public readonly int Hash;

		public CacheKey(ComputedStyle parent, SvgElement element)
		{
			this.Parent = parent;
			this.Specified = element.Specified;
			this.XmlSpace = element.GetAttribute("xml:space");

			// Order-independent hash of the specified values.
			int hash = RuntimeHelpers.GetHashCode(parent);
			int content = this.XmlSpace == null ? 0 : StringComparer.Ordinal.GetHashCode(this.XmlSpace);
			foreach (KeyValuePair<string, string> pair in this.Specified)
			{
				content += (StringComparer.Ordinal.GetHashCode(pair.Key) * 31) ^ StringComparer.Ordinal.GetHashCode(pair.Value);
			}

			this.Hash = (hash * 397) ^ content ^ this.Specified.Count;
		}
	}

	private sealed class CacheKeyComparer : IEqualityComparer<CacheKey>
	{
		public static readonly CacheKeyComparer Instance = new();

		public bool Equals(CacheKey x, CacheKey y)
		{
			if (!ReferenceEquals(x.Parent, y.Parent) || x.Hash != y.Hash || x.XmlSpace != y.XmlSpace || x.Specified.Count != y.Specified.Count)
			{
				return false;
			}

			if (ReferenceEquals(x.Specified, y.Specified))
			{
				return true;
			}

			foreach (KeyValuePair<string, string> pair in x.Specified)
			{
				if (!y.Specified.TryGetValue(pair.Key, out string? value) || value != pair.Value)
				{
					return false;
				}
			}

			return true;
		}

		public int GetHashCode(CacheKey key) => key.Hash;
	}
}

/// <summary>
/// Defaults that seed the root element's inherited values.
/// </summary>
/// <param name="FontSize">The "medium" font size in px.</param>
/// <param name="CurrentColor">The root's color.</param>
/// <param name="FontFamily">The default font family list.</param>
internal sealed record StyleDefaults(float FontSize, Color CurrentColor, IReadOnlyList<string> FontFamily)
{
	public static readonly StyleDefaults Default = new(16f, Color.Black, ["sans-serif"]);
}
