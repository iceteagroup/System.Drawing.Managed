// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Css;
using System.Drawing.Svg.Dom;

namespace System.Drawing.Markup;

/// <summary>The declarations of a rule or of a <c>style</c> attribute, with the shorthands expanded.</summary>
/// <param name="Normal">The declarations that are not important.</param>
/// <param name="Important">The <c>!important</c> ones.</param>
internal sealed record StyleBlock(CssDeclaration[] Normal, CssDeclaration[] Important);

/// <summary>The rules of the style sheets of a document, found by the id, class or type their selectors end with.</summary>
internal sealed class StyleRules
{
	private static readonly char[] WhiteSpace = [' ', '\t', '\r', '\n', '\f'];

	private readonly Dictionary<string, List<Entry>> byId = new(StringComparer.Ordinal);
	private readonly Dictionary<string, List<Entry>> byClass = new(StringComparer.Ordinal);
	private readonly Dictionary<string, List<Entry>> byType = new(StringComparer.OrdinalIgnoreCase);
	private readonly List<Entry> universal = new();
	private readonly List<Entry> found = new();
	private int order;

	/// <summary>Adds the rules of a style sheet, after those added before.</summary>
	/// <param name="sheet">The style sheet.</param>
	/// <param name="origin">0 for the default rules, 1 for those of the application and of the document.</param>
	public void Add(CssStyleSheet sheet, int origin)
	{
		foreach (CssStyleRule rule in sheet.Rules)
		{
			StyleBlock block = StyleShorthands.Expand(rule.Declarations);
			if (block.Normal.Length == 0 && block.Important.Length == 0)
			{
				continue;
			}

			this.order++;
			foreach (CssComplexSelector selector in rule.Selectors.Selectors)
			{
				if (!selector.Subject.NeverMatches)
				{
					this.GetBucket(selector.Subject).Add(new Entry(selector, block, origin, this.order));
				}
			}
		}
	}

	/// <summary>Returns the blocks of the rules that match an element, those that win last.</summary>
	/// <param name="element">The element.</param>
	/// <param name="context">The matching context.</param>
	/// <param name="defaults">Receives how many of the blocks are default rules.</param>
	/// <returns>The blocks.</returns>
	public StyleBlock[] Match(SvgElement element, CssMatchContext context, out int defaults)
	{
		this.found.Clear();
		this.Collect(this.universal, element, context);
		this.Collect(this.byType, element.LocalName, element, context);
		if (element.GetAttribute("id") is { Length: > 0 } id)
		{
			this.Collect(this.byId, id, element, context);
		}

		if (this.byClass.Count > 0 && element.GetAttribute("class") is { Length: > 0 } classes)
		{
			foreach (string name in classes.Split(WhiteSpace, StringSplitOptions.RemoveEmptyEntries))
			{
				this.Collect(this.byClass, name, element, context);
			}
		}

		this.found.Sort(static (a, b) => a.Origin != b.Origin ? a.Origin.CompareTo(b.Origin)
			: a.Selector.Specificity != b.Selector.Specificity ? a.Selector.Specificity.CompareTo(b.Selector.Specificity)
			: a.Order.CompareTo(b.Order));
		var blocks = new StyleBlock[this.found.Count];
		defaults = 0;
		for (int i = 0; i < blocks.Length; i++)
		{
			blocks[i] = this.found[i].Block;
			defaults += this.found[i].Origin == 0 ? 1 : 0;
		}

		return blocks;
	}

	private static List<Entry> GetBucket(Dictionary<string, List<Entry>> index, string key)
	{
		if (!index.TryGetValue(key, out List<Entry>? bucket))
		{
			index[key] = bucket = new List<Entry>();
		}

		return bucket;
	}

	private List<Entry> GetBucket(CssCompoundSelector subject)
	{
		string? className = null;
		foreach (CssSimpleSelector condition in subject.Conditions)
		{
			if (condition is CssIdSelector id)
			{
				return GetBucket(this.byId, id.Id);
			}

			className ??= (condition as CssClassSelector)?.ClassName;
		}

		return className is not null ? GetBucket(this.byClass, className)
			: subject.TypeName is not null ? GetBucket(this.byType, subject.TypeName)
			: this.universal;
	}

	private void Collect(Dictionary<string, List<Entry>> index, string key, SvgElement element, CssMatchContext context)
	{
		if (index.TryGetValue(key, out List<Entry>? bucket))
		{
			this.Collect(bucket, element, context);
		}
	}

	private void Collect(List<Entry> bucket, SvgElement element, CssMatchContext context)
	{
		foreach (Entry entry in bucket)
		{
			if (entry.Selector.Matches(element, context))
			{
				this.found.Add(entry);
			}
		}
	}

	private readonly record struct Entry(CssComplexSelector Selector, StyleBlock Block, int Origin, int Order);
}
