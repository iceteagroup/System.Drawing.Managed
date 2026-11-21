// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;

namespace System.Drawing.Svg.Css;

/// <summary>
/// Selector specificity (Selectors Level 4, §17) packed in an int: A (ids), B (classes, attributes,
/// pseudo-classes) and C (types, pseudo-elements), 10 bits each, saturated at 1023.
/// </summary>
internal static class CssSpecificity
{
	/// <summary>The specificity of one id selector.</summary>
	public const int Id = 1 << 20;

	/// <summary>The specificity of one class, attribute or pseudo-class selector.</summary>
	public const int Class = 1 << 10;

	/// <summary>The specificity of one type selector or pseudo-element.</summary>
	public const int Type = 1;

	/// <summary>Adds two specificities, saturating each component.</summary>
	public static int Add(int x, int y)
	{
		int a = Math.Min(1023, (x >> 20) + (y >> 20));
		int b = Math.Min(1023, ((x >> 10) & 1023) + ((y >> 10) & 1023));
		int c = Math.Min(1023, (x & 1023) + (y & 1023));
		return (a << 20) | (b << 10) | c;
	}

	/// <summary>Builds a specificity from its components.</summary>
	public static int Make(int a, int b, int c) => (Math.Min(1023, a) << 20) | (Math.Min(1023, b) << 10) | Math.Min(1023, c);

	/// <summary>Returns the (A, B, C) components.</summary>
	public static (int A, int B, int C) Split(int specificity) => (specificity >> 20, (specificity >> 10) & 1023, specificity & 1023);
}

/// <summary>
/// The combinators between compound selectors.
/// </summary>
internal enum CssCombinator
{
	/// <summary>Whitespace: any ancestor.</summary>
	Descendant,

	/// <summary>"&gt;": the parent.</summary>
	Child,

	/// <summary>"+": the previous element sibling.</summary>
	NextSibling,

	/// <summary>"~": any previous element sibling.</summary>
	SubsequentSibling,
}

/// <summary>
/// A comma-separated list of complex selectors.
/// </summary>
internal sealed class CssSelectorList
{
	public CssSelectorList(CssComplexSelector[] selectors)
	{
		this.Selectors = selectors;
		int max = 0;
		foreach (CssComplexSelector selector in selectors)
		{
			max = Math.Max(max, selector.Specificity);
		}

		this.MaxSpecificity = max;
	}

	/// <summary>Gets the complex selectors.</summary>
	public CssComplexSelector[] Selectors { get; }

	/// <summary>Gets the specificity of the most specific selector (used by :is(), :not(), :nth-child(of)).</summary>
	public int MaxSpecificity { get; }

	/// <summary>Returns true when any selector matches.</summary>
	public bool Matches(SvgElement element, CssMatchContext context)
	{
		foreach (CssComplexSelector selector in this.Selectors)
		{
			if (selector.Matches(element, context))
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Returns true when any selector matches, using a temporary context.</summary>
	public bool Matches(SvgElement element) => this.Matches(element, new CssMatchContext());
}

/// <summary>
/// A complex selector: compound selectors joined by combinators, stored right to left for matching.
/// </summary>
internal sealed class CssComplexSelector
{
	/// <summary>
	/// Initializes a new instance of the <see cref="CssComplexSelector"/> class.
	/// </summary>
	/// <param name="compounds">The compound selectors, rightmost (subject) first.</param>
	/// <param name="combinators"><c>combinators[i]</c> joins <c>compounds[i]</c> to <c>compounds[i + 1]</c> on its left.</param>
	public CssComplexSelector(CssCompoundSelector[] compounds, CssCombinator[] combinators)
	{
		this.Compounds = compounds;
		this.Combinators = combinators;
		int specificity = 0;
		foreach (CssCompoundSelector compound in compounds)
		{
			specificity = CssSpecificity.Add(specificity, compound.Specificity);
		}

		this.Specificity = specificity;
	}

	/// <summary>Gets the compound selectors, rightmost first.</summary>
	public CssCompoundSelector[] Compounds { get; }

	/// <summary>Gets the combinators (see the constructor).</summary>
	public CssCombinator[] Combinators { get; }

	/// <summary>Gets the specificity.</summary>
	public int Specificity { get; }

	/// <summary>Gets the subject (rightmost) compound selector.</summary>
	public CssCompoundSelector Subject => this.Compounds[0];

	/// <summary>Returns true when the selector matches the element (right-to-left, with backtracking).</summary>
	public bool Matches(SvgElement element, CssMatchContext context) => this.MatchFrom(0, element, context);

	private bool MatchFrom(int index, SvgElement element, CssMatchContext context)
	{
		if (!this.Compounds[index].Matches(element, context))
		{
			return false;
		}

		if (index == this.Compounds.Length - 1)
		{
			return true;
		}

		int next = index + 1;
		switch (this.Combinators[index])
		{
			case CssCombinator.Child:
				return element.Parent is { } parent && this.MatchFrom(next, parent, context);
			case CssCombinator.Descendant:
				for (SvgElement? ancestor = element.Parent; ancestor != null; ancestor = ancestor.Parent)
				{
					if (this.MatchFrom(next, ancestor, context))
					{
						return true;
					}
				}

				return false;
			case CssCombinator.NextSibling:
				return context.PreviousElementSibling(element) is { } previous && this.MatchFrom(next, previous, context);
			default:
				for (SvgElement? sibling = context.PreviousElementSibling(element); sibling != null; sibling = context.PreviousElementSibling(sibling))
				{
					if (this.MatchFrom(next, sibling, context))
					{
						return true;
					}
				}

				return false;
		}
	}
}

/// <summary>
/// A compound selector: an optional type selector and a sequence of simple selectors, all applying to one element.
/// </summary>
internal sealed class CssCompoundSelector
{
	/// <summary>
	/// Initializes a new instance of the <see cref="CssCompoundSelector"/> class.
	/// </summary>
	/// <param name="typeName">The element local name (case-sensitive), or null for any element.</param>
	/// <param name="conditions">The simple selectors.</param>
	/// <param name="neverMatches">True when it contains a pseudo-element, which never matches an element.</param>
	/// <param name="pseudoElements">The number of pseudo-elements, for the specificity.</param>
	public CssCompoundSelector(string? typeName, CssSimpleSelector[] conditions, bool neverMatches, int pseudoElements)
	{
		this.TypeName = typeName;
		this.Conditions = conditions;
		this.NeverMatches = neverMatches;
		int specificity = CssSpecificity.Make(0, 0, (typeName != null ? 1 : 0) + pseudoElements);
		foreach (CssSimpleSelector condition in conditions)
		{
			specificity = CssSpecificity.Add(specificity, condition.Specificity);
		}

		this.Specificity = specificity;
	}

	/// <summary>Gets the element local name to match, or null for any.</summary>
	public string? TypeName { get; }

	/// <summary>Gets the simple selectors.</summary>
	public CssSimpleSelector[] Conditions { get; }

	/// <summary>Gets a value indicating whether the compound can never match (pseudo-elements).</summary>
	public bool NeverMatches { get; }

	/// <summary>Gets the specificity.</summary>
	public int Specificity { get; }

	/// <summary>Returns true when the compound matches the element.</summary>
	public bool Matches(SvgElement element, CssMatchContext context)
	{
		if (this.NeverMatches || (this.TypeName != null && !string.Equals(this.TypeName, element.LocalName, StringComparison.Ordinal)))
		{
			return false;
		}

		foreach (CssSimpleSelector condition in this.Conditions)
		{
			if (!condition.Matches(element, context))
			{
				return false;
			}
		}

		return true;
	}
}

/// <summary>
/// A simple selector other than a type selector.
/// </summary>
internal abstract class CssSimpleSelector
{
	/// <summary>Gets the specificity of this simple selector.</summary>
	public abstract int Specificity { get; }

	/// <summary>Returns true when the selector matches the element.</summary>
	public abstract bool Matches(SvgElement element, CssMatchContext context);
}

/// <summary><c>#id</c>: case-sensitive.</summary>
internal sealed class CssIdSelector : CssSimpleSelector
{
	public CssIdSelector(string id)
	{
		this.Id = id;
	}

	/// <summary>Gets the id.</summary>
	public string Id { get; }

	/// <inheritdoc/>
	public override int Specificity => CssSpecificity.Id;

	/// <inheritdoc/>
	public override bool Matches(SvgElement element, CssMatchContext context)
		=> string.Equals(element.GetAttribute("id"), this.Id, StringComparison.Ordinal);
}

/// <summary><c>.class</c>: case-sensitive, against the whitespace-separated <c>class</c> attribute.</summary>
internal sealed class CssClassSelector : CssSimpleSelector
{
	public CssClassSelector(string className)
	{
		this.ClassName = className;
	}

	/// <summary>Gets the class name.</summary>
	public string ClassName { get; }

	/// <inheritdoc/>
	public override int Specificity => CssSpecificity.Class;

	/// <inheritdoc/>
	public override bool Matches(SvgElement element, CssMatchContext context)
		=> CssAttributeSelector.ContainsWord(element.GetAttribute("class"), this.ClassName, StringComparison.Ordinal);
}

/// <summary>
/// The attribute selector operators.
/// </summary>
internal enum CssAttributeOperator
{
	/// <summary>[a]</summary>
	Exists,

	/// <summary>[a=v]</summary>
	Equals,

	/// <summary>[a~=v]</summary>
	Includes,

	/// <summary>[a|=v]</summary>
	DashMatch,

	/// <summary>[a^=v]</summary>
	Prefix,

	/// <summary>[a$=v]</summary>
	Suffix,

	/// <summary>[a*=v]</summary>
	Substring,
}

/// <summary>
/// An attribute selector. Attribute names are case-sensitive (XML); values are compared case-sensitively unless
/// the <c>i</c> flag is given. A namespace prefix (<c>[ns|a]</c>, <c>[*|a]</c>) is not resolved: it matches the
/// attribute with that local name in any namespace ("a", "xlink:a", "{uri}a").
/// </summary>
internal sealed class CssAttributeSelector : CssSimpleSelector
{
	public CssAttributeSelector(string name, bool anyNamespace, CssAttributeOperator op, string value, bool ignoreCase)
	{
		this.Name = name;
		this.AnyNamespace = anyNamespace;
		this.Operator = op;
		this.Value = value;
		this.IgnoreCase = ignoreCase;
	}

	/// <summary>Gets the attribute local name.</summary>
	public string Name { get; }

	/// <summary>Gets a value indicating whether attributes of any namespace match.</summary>
	public bool AnyNamespace { get; }

	/// <summary>Gets the operator.</summary>
	public CssAttributeOperator Operator { get; }

	/// <summary>Gets the value to compare with.</summary>
	public string Value { get; }

	/// <summary>Gets a value indicating whether the value is compared ASCII case-insensitively (the "i" flag).</summary>
	public bool IgnoreCase { get; }

	/// <inheritdoc/>
	public override int Specificity => CssSpecificity.Class;

	/// <summary>Returns true when <paramref name="list"/> contains <paramref name="word"/> as a whitespace-separated item.</summary>
	internal static bool ContainsWord(string? list, string word, StringComparison comparison)
	{
		if (list == null || word.Length == 0)
		{
			return false;
		}

		int length = list.Length;
		int i = 0;
		while (i < length)
		{
			while (i < length && IsSpace(list[i]))
			{
				i++;
			}

			int start = i;
			while (i < length && !IsSpace(list[i]))
			{
				i++;
			}

			if (i - start == word.Length && string.Compare(list, start, word, 0, word.Length, comparison) == 0)
			{
				return true;
			}
		}

		return false;

		static bool IsSpace(char c) => c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\f';
	}

	/// <inheritdoc/>
	public override bool Matches(SvgElement element, CssMatchContext context)
	{
		string? actual = element.GetAttribute(this.Name);
		if (actual != null && this.Compare(actual))
		{
			return true;
		}

		if (this.AnyNamespace)
		{
			foreach (KeyValuePair<string, string> attribute in element.Attributes)
			{
				string key = attribute.Key;
				int length = key.Length - this.Name.Length;
				if (length > 0 && (key[length - 1] == ':' || key[length - 1] == '}') && string.CompareOrdinal(key, length, this.Name, 0, this.Name.Length) == 0
					&& this.Compare(attribute.Value))
				{
					return true;
				}
			}
		}

		return false;
	}

	private bool Compare(string actual)
	{
		StringComparison comparison = this.IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
		string value = this.Value;
		switch (this.Operator)
		{
			case CssAttributeOperator.Exists:
				return true;
			case CssAttributeOperator.Equals:
				return string.Equals(actual, value, comparison);
			case CssAttributeOperator.Includes:
				return ContainsWord(actual, value, comparison);
			case CssAttributeOperator.DashMatch:
				return string.Equals(actual, value, comparison)
					|| (actual.Length > value.Length && actual[value.Length] == '-' && actual.StartsWith(value, comparison));
			case CssAttributeOperator.Prefix:
				return value.Length > 0 && actual.StartsWith(value, comparison);
			case CssAttributeOperator.Suffix:
				return value.Length > 0 && actual.EndsWith(value, comparison);
			default:
				return value.Length > 0 && actual.IndexOf(value, comparison) >= 0;
		}
	}
}

/// <summary>
/// The pseudo-classes without arguments.
/// </summary>
internal enum CssPseudoClass
{
	/// <summary>Never matches (dynamic and user-action pseudo-classes such as :hover).</summary>
	Never,

	/// <summary>:root (and :scope).</summary>
	Root,

	/// <summary>:empty: no element children and no text.</summary>
	Empty,

	/// <summary>:first-child.</summary>
	FirstChild,

	/// <summary>:last-child.</summary>
	LastChild,

	/// <summary>:only-child.</summary>
	OnlyChild,

	/// <summary>:first-of-type.</summary>
	FirstOfType,

	/// <summary>:last-of-type.</summary>
	LastOfType,

	/// <summary>:only-of-type.</summary>
	OnlyOfType,

	/// <summary>:link / :any-link: an SVG &lt;a&gt; with an href.</summary>
	Link,
}

/// <summary>A pseudo-class without arguments.</summary>
internal sealed class CssPseudoClassSelector : CssSimpleSelector
{
	public CssPseudoClassSelector(CssPseudoClass kind)
	{
		this.Kind = kind;
	}

	/// <summary>Gets the pseudo-class.</summary>
	public CssPseudoClass Kind { get; }

	/// <inheritdoc/>
	public override int Specificity => CssSpecificity.Class;

	/// <inheritdoc/>
	public override bool Matches(SvgElement element, CssMatchContext context)
	{
		switch (this.Kind)
		{
			case CssPseudoClass.Root:
				return element.Parent == null;
			case CssPseudoClass.Empty:
				return element.Children.Count == 0;
			case CssPseudoClass.FirstChild:
				return context.PreviousElementSibling(element) == null;
			case CssPseudoClass.LastChild:
				return context.NextElementSibling(element) == null;
			case CssPseudoClass.OnlyChild:
				return context.PreviousElementSibling(element) == null && context.NextElementSibling(element) == null;
			case CssPseudoClass.FirstOfType:
				return context.GetTypeIndex(element).Index == 0;
			case CssPseudoClass.LastOfType:
				(int index, int count) = context.GetTypeIndex(element);
				return index == count - 1;
			case CssPseudoClass.OnlyOfType:
				return context.GetTypeIndex(element).Count == 1;
			case CssPseudoClass.Link:
				return element.Is("a") && element.Href != null;
			default:
				return false;
		}
	}
}

/// <summary>
/// The structural pseudo-classes with an An+B argument.
/// </summary>
internal enum CssNthKind
{
	/// <summary>:nth-child().</summary>
	Child,

	/// <summary>:nth-last-child().</summary>
	LastChild,

	/// <summary>:nth-of-type().</summary>
	OfType,

	/// <summary>:nth-last-of-type().</summary>
	LastOfType,
}

/// <summary>:nth-child(An+B [of S]), :nth-last-child(), :nth-of-type(), :nth-last-of-type().</summary>
internal sealed class CssNthSelector : CssSimpleSelector
{
	public CssNthSelector(CssNthKind kind, int a, int b, CssSelectorList? of)
	{
		this.Kind = kind;
		this.A = a;
		this.B = b;
		this.Of = of;
	}

	/// <summary>Gets the pseudo-class.</summary>
	public CssNthKind Kind { get; }

	/// <summary>Gets A.</summary>
	public int A { get; }

	/// <summary>Gets B.</summary>
	public int B { get; }

	/// <summary>Gets the "of S" selector list, or null.</summary>
	public CssSelectorList? Of { get; }

	/// <inheritdoc/>
	public override int Specificity => this.Of == null ? CssSpecificity.Class : CssSpecificity.Add(CssSpecificity.Class, this.Of.MaxSpecificity);

	/// <summary>Returns true when a 1-based position matches An+B.</summary>
	public static bool MatchesPosition(int a, int b, int position)
	{
		long diff = (long)position - b;
		if (a == 0)
		{
			return diff == 0;
		}

		return diff % a == 0 && diff / a >= 0;
	}

	/// <inheritdoc/>
	public override bool Matches(SvgElement element, CssMatchContext context)
	{
		int position;
		switch (this.Kind)
		{
			case CssNthKind.Child:
			case CssNthKind.LastChild:
				if (this.Of != null)
				{
					if (!this.Of.Matches(element, context))
					{
						return false;
					}

					position = 1;
					bool last = this.Kind == CssNthKind.LastChild;
					for (SvgElement? s = last ? context.NextElementSibling(element) : context.PreviousElementSibling(element);
						s != null;
						s = last ? context.NextElementSibling(s) : context.PreviousElementSibling(s))
					{
						if (this.Of.Matches(s, context))
						{
							position++;
						}
					}
				}
				else
				{
					(int index, int count) = context.GetChildIndex(element);
					position = this.Kind == CssNthKind.Child ? index + 1 : count - index;
				}

				break;
			default:
				(int typeIndex, int typeCount) = context.GetTypeIndex(element);
				position = this.Kind == CssNthKind.OfType ? typeIndex + 1 : typeCount - typeIndex;
				break;
		}

		return MatchesPosition(this.A, this.B, position);
	}
}

/// <summary>:not(list), :is(list), :where(list).</summary>
internal sealed class CssLogicalSelector : CssSimpleSelector
{
	private readonly int specificity;

	public CssLogicalSelector(CssSelectorList list, bool negate, bool zeroSpecificity)
	{
		this.List = list;
		this.Negate = negate;
		this.specificity = zeroSpecificity ? 0 : list.MaxSpecificity;
	}

	/// <summary>Gets the argument.</summary>
	public CssSelectorList List { get; }

	/// <summary>Gets a value indicating whether this is :not().</summary>
	public bool Negate { get; }

	/// <inheritdoc/>
	public override int Specificity => this.specificity;

	/// <inheritdoc/>
	public override bool Matches(SvgElement element, CssMatchContext context) => this.List.Matches(element, context) != this.Negate;
}

/// <summary>:lang(x): <c>xml:lang</c> or <c>lang</c> of the element or its nearest ancestor that has one.</summary>
internal sealed class CssLangSelector : CssSimpleSelector
{
	public CssLangSelector(string[] ranges)
	{
		this.Ranges = ranges;
	}

	/// <summary>Gets the language ranges.</summary>
	public string[] Ranges { get; }

	/// <inheritdoc/>
	public override int Specificity => CssSpecificity.Class;

	/// <inheritdoc/>
	public override bool Matches(SvgElement element, CssMatchContext context)
	{
		string? lang = null;
		for (SvgElement? e = element; e != null && lang == null; e = e.Parent)
		{
			lang = e.GetAttribute("xml:lang") ?? e.GetAttribute("lang");
		}

		if (lang == null)
		{
			return false;
		}

		foreach (string range in this.Ranges)
		{
			if (string.Equals(lang, range, StringComparison.OrdinalIgnoreCase)
				|| (lang.Length > range.Length && lang[range.Length] == '-' && lang.StartsWith(range, StringComparison.OrdinalIgnoreCase)))
			{
				return true;
			}
		}

		return false;
	}
}
