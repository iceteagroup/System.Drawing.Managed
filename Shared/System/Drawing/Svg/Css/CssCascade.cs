// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Css;

/// <summary>
/// Runs the CSS cascade and fills <see cref="SvgElement.Specified"/> for every element. Implemented in workstream A.
/// </summary>
/// <remarks>
/// Order (lowest to highest): user agent sheet (Resources/ua.css), presentation attributes (specificity 0,
/// before all author rules), author rules from <see cref="SvgDocumentModel.StyleSheets"/> by specificity then source order,
/// the inline style attribute, then !important declarations (author !important, then inline !important,
/// then user !important; user sheet = <see cref="SvgLoadOptions.UserStyleSheet"/>).
/// Shorthands (font, marker) are expanded. Only properties in <see cref="Styling.SvgProperties"/> are kept;
/// values are stored as trimmed text without !important. "inherit" / "initial" / "unset" are stored as written
/// and handled by the style resolver.
/// <para>
/// Implementation notes: the user origin's normal declarations sit between the user agent and the presentation
/// attributes (CSS Cascade 4 §6.2). Presentation attributes are read from SVG-namespace elements only, and not from
/// the SMIL animation elements (whose <c>fill</c> attribute means freeze/remove). Rules are
/// indexed by the id, first class or type of their subject compound selector, so each element is only tested
/// against the rules that can match it. The shadow trees of &lt;use&gt; are not part of the document tree and are
/// not matched here.
/// </para>
/// </remarks>
internal static class CssCascade
{
	/// <summary>The user agent sheet's resource name.</summary>
	internal const string UserAgentResourceName = "System.Drawing.Svg.Resources.ua.css";

	private const int OriginUserAgent = 0;
	private const int OriginUser = 1;
	private const int OriginAuthor = 2;

	private const int LevelUserAgent = 0;
	private const int LevelUser = 1;
	private const int LevelPresentation = 2;
	private const int LevelAuthor = 3;
	private const int LevelInline = 4;
	private const int LevelAuthorImportant = 5;
	private const int LevelInlineImportant = 6;
	private const int LevelUserImportant = 7;
	private const int LevelUserAgentImportant = 8;

	/// <summary>SMIL animation elements: their attributes (fill="freeze", …) are not presentation attributes.</summary>
	private static readonly HashSet<string> AnimationElements = new(StringComparer.Ordinal)
	{
		"animate", "animateColor", "animateMotion", "animateTransform", "set", "discard",
	};

	private static readonly char[] ClassSeparators = [' ', '\t', '\n', '\r', '\f'];

	private static readonly Lazy<CssStyleSheet> UserAgentSheet = new(LoadUserAgentSheet);

	/// <summary>Runs the cascade over the whole document.</summary>
	/// <param name="document">The document.</param>
	public static void Apply(SvgDocumentModel document)
	{
		if (document == null || document.Root == null)
		{
			return;
		}

		var index = new RuleIndex();
		index.Add(UserAgentSheet.Value, OriginUserAgent);
		if (!string.IsNullOrEmpty(document.Options.UserStyleSheet))
		{
			index.Add(CssParser.ParseStyleSheet(document.Options.UserStyleSheet), OriginUser);
		}

		foreach (string text in document.StyleSheets)
		{
			index.Add(CssParser.ParseStyleSheet(text), OriginAuthor);
		}

		// Pre-order walk; the "leave" entries pop the element's keys from the ancestor filter.
		var state = new CascadeState(index);
		var stack = new Stack<(SvgElement Element, bool Leave)>();
		stack.Push((document.Root, false));
		while (stack.Count > 0)
		{
			(SvgElement element, bool leave) = stack.Pop();
			if (leave)
			{
				state.LeaveAncestor(element);
				continue;
			}

			state.Apply(element);
			state.EnterAncestor(element);
			stack.Push((element, true));
			IReadOnlyList<SvgNode> children = element.Children;
			for (int i = children.Count - 1; i >= 0; i--)
			{
				if (children[i] is SvgElement child)
				{
					stack.Push((child, false));
				}
			}
		}
	}

	/// <summary>Runs the cascade for one element (tests, and elements built outside a document tree).</summary>
	internal static void ApplyTo(SvgElement element, IEnumerable<string> styleSheets, string? userStyleSheet = null)
	{
		var index = new RuleIndex();
		index.Add(UserAgentSheet.Value, OriginUserAgent);
		if (!string.IsNullOrEmpty(userStyleSheet))
		{
			index.Add(CssParser.ParseStyleSheet(userStyleSheet), OriginUser);
		}

		foreach (string text in styleSheets)
		{
			index.Add(CssParser.ParseStyleSheet(text), OriginAuthor);
		}

		var state = new CascadeState(index);
		for (SvgElement? ancestor = element.Parent; ancestor != null; ancestor = ancestor.Parent)
		{
			state.EnterAncestor(ancestor);
		}

		state.Apply(element);
	}

	private static CssStyleSheet LoadUserAgentSheet()
	{
		using Stream? stream = typeof(CssCascade).Assembly.GetManifestResourceStream(UserAgentResourceName);
		if (stream == null)
		{
			return new CssStyleSheet();
		}

		using var reader = new StreamReader(stream);
		return CssParser.ParseStyleSheet(reader.ReadToEnd());
	}

	/// <summary>A complex selector with the (expanded) declarations of its rule.</summary>
	private sealed class RuleEntry
	{
		public RuleEntry(CssComplexSelector selector, CssDeclaration[] declarations, int origin, int order)
		{
			this.Selector = selector;
			this.Declarations = declarations;
			this.Origin = origin;
			this.Order = order;

			// Compounds reached from the subject through child/descendant combinators only must match
			// ancestors: collect their ids, classes and types for the ancestor filter.
			List<string>? ids = null, classes = null, types = null;
			for (int i = 0; i < selector.Combinators.Length; i++)
			{
				CssCombinator combinator = selector.Combinators[i];
				if (combinator != CssCombinator.Child && combinator != CssCombinator.Descendant)
				{
					break;
				}

				CssCompoundSelector ancestor = selector.Compounds[i + 1];
				if (ancestor.TypeName != null)
				{
					(types ??= new List<string>()).Add(ancestor.TypeName);
				}

				foreach (CssSimpleSelector condition in ancestor.Conditions)
				{
					if (condition is CssIdSelector id)
					{
						(ids ??= new List<string>()).Add(id.Id);
					}
					else if (condition is CssClassSelector className)
					{
						(classes ??= new List<string>()).Add(className.ClassName);
					}
				}
			}

			this.AncestorIds = ids?.ToArray();
			this.AncestorClasses = classes?.ToArray();
			this.AncestorTypes = types?.ToArray();
		}

		public CssComplexSelector Selector { get; }

		/// <summary>Gets the ids some ancestor must have, or null.</summary>
		public string[]? AncestorIds { get; }

		/// <summary>Gets the classes some ancestor must have, or null.</summary>
		public string[]? AncestorClasses { get; }

		/// <summary>Gets the element types some ancestor must have, or null.</summary>
		public string[]? AncestorTypes { get; }

		public CssDeclaration[] Declarations { get; }

		public int Origin { get; }

		public int Order { get; }
	}

	/// <summary>Rules bucketed by the id, first class or type of their subject compound, else "universal".</summary>
	private sealed class RuleIndex
	{
		private int order;

		public Dictionary<string, List<RuleEntry>> ById { get; } = new(StringComparer.Ordinal);

		public Dictionary<string, List<RuleEntry>> ByClass { get; } = new(StringComparer.Ordinal);

		public Dictionary<string, List<RuleEntry>> ByType { get; } = new(StringComparer.Ordinal);

		public Dictionary<string, List<RuleEntry>> ByAncestorId { get; } = new(StringComparer.Ordinal);

		public Dictionary<string, List<RuleEntry>> ByAncestorClass { get; } = new(StringComparer.Ordinal);

		public List<RuleEntry> Universal { get; } = new();

		public void Add(CssStyleSheet sheet, int origin)
		{
			foreach (CssStyleRule rule in sheet.Rules)
			{
				CssDeclaration[] declarations = CssShorthands.ExpandAll(rule.Declarations);
				int ruleOrder = this.order++;
				if (declarations.Length == 0)
				{
					continue;
				}

				foreach (CssComplexSelector selector in rule.Selectors.Selectors)
				{
					var entry = new RuleEntry(selector, declarations, origin, ruleOrder);
					CssCompoundSelector subject = selector.Subject;
					if (subject.NeverMatches)
					{
						continue;
					}

					string? id = null, className = null;
					foreach (CssSimpleSelector condition in subject.Conditions)
					{
						if (condition is CssIdSelector idSelector)
						{
							id = idSelector.Id;
							break;
						}

						if (className == null && condition is CssClassSelector classSelector)
						{
							className = classSelector.ClassName;
						}
					}

					if (id != null)
					{
						AddTo(this.ById, id, entry);
					}
					else if (className != null)
					{
						AddTo(this.ByClass, className, entry);
					}
					else if (entry.AncestorIds != null)
					{
						// "#a rect": only elements below #a can match.
						AddTo(this.ByAncestorId, entry.AncestorIds[0], entry);
					}
					else if (entry.AncestorClasses != null)
					{
						AddTo(this.ByAncestorClass, entry.AncestorClasses[0], entry);
					}
					else if (subject.TypeName != null)
					{
						AddTo(this.ByType, subject.TypeName, entry);
					}
					else
					{
						this.Universal.Add(entry);
					}
				}
			}

			static void AddTo(Dictionary<string, List<RuleEntry>> map, string key, RuleEntry entry)
			{
				if (!map.TryGetValue(key, out List<RuleEntry>? list))
				{
					list = new List<RuleEntry>();
					map.Add(key, list);
				}

				list.Add(entry);
			}
		}
	}

	/// <summary>The cascade's working state, reused across elements.</summary>
	private sealed class CascadeState
	{
		private readonly RuleIndex index;
		private readonly CssMatchContext context = new();
		private readonly Dictionary<string, Winner> winners = new(StringComparer.Ordinal);
		private readonly List<RuleEntry> candidates = new();
		private readonly HashSet<string> seenClasses = new(StringComparer.Ordinal);

		private readonly Dictionary<string, int> ancestorIds = new(StringComparer.Ordinal);
		private readonly Dictionary<string, int> ancestorClasses = new(StringComparer.Ordinal);
		private readonly Dictionary<string, int> ancestorTypes = new(StringComparer.Ordinal);

		public CascadeState(RuleIndex index)
		{
			this.index = index;
		}

		public void EnterAncestor(SvgElement element) => this.UpdateAncestor(element, 1);

		public void LeaveAncestor(SvgElement element) => this.UpdateAncestor(element, -1);

		private static void Count(Dictionary<string, int> counts, string key, int delta)
		{
			counts.TryGetValue(key, out int count);
			count += delta;
			if (count <= 0)
			{
				counts.Remove(key);
			}
			else
			{
				counts[key] = count;
			}
		}

		private static bool ContainsAll(Dictionary<string, int> counts, string[]? keys)
		{
			if (keys != null)
			{
				foreach (string key in keys)
				{
					if (!counts.ContainsKey(key))
					{
						return false;
					}
				}
			}

			return true;
		}

		private void UpdateAncestor(SvgElement element, int delta)
		{
			Count(this.ancestorTypes, element.LocalName, delta);
			if (element.GetAttribute("id") is { } id)
			{
				Count(this.ancestorIds, id, delta);
			}

			if (element.GetAttribute("class") is { } classes)
			{
				foreach (string name in classes.Split(ClassSeparators, StringSplitOptions.RemoveEmptyEntries))
				{
					Count(this.ancestorClasses, name, delta);
				}
			}
		}

		/// <summary>
		/// The ancestor filter: false when a required ancestor id, class or type is absent. The caller must have
		/// called <see cref="EnterAncestor"/> for every ancestor of the element being matched (and only those).
		/// </summary>
		private bool MayMatch(RuleEntry entry)
			=> ContainsAll(this.ancestorClasses, entry.AncestorClasses)
				&& ContainsAll(this.ancestorIds, entry.AncestorIds)
				&& ContainsAll(this.ancestorTypes, entry.AncestorTypes);

		public void Apply(SvgElement element)
		{
			this.winners.Clear();
			this.CollectCandidates(element);

			foreach (RuleEntry entry in this.candidates)
			{
				if (!this.MayMatch(entry) || !entry.Selector.Matches(element, this.context))
				{
					continue;
				}

				foreach (CssDeclaration declaration in entry.Declarations)
				{
					int level = (entry.Origin, declaration.Important) switch
					{
						(OriginUserAgent, false) => LevelUserAgent,
						(OriginUserAgent, true) => LevelUserAgentImportant,
						(OriginUser, false) => LevelUser,
						(OriginUser, true) => LevelUserImportant,
						(_, false) => LevelAuthor,
						_ => LevelAuthorImportant,
					};
					this.Offer(declaration.Name, declaration.Value, level, entry.Selector.Specificity, entry.Order);
				}
			}

			if (element.IsSvg && !AnimationElements.Contains(element.LocalName))
			{
				foreach (KeyValuePair<string, string> attribute in element.Attributes)
				{
					if (SvgProperties.IsPresentationAttribute(attribute.Key))
					{
						string value = attribute.Value.Trim();
						if (value.Length > 0)
						{
							this.Offer(attribute.Key, value, LevelPresentation, 0, 0);
						}
					}
				}
			}

			if (element.GetAttribute("style") is { } style && style.Length > 0)
			{
				CssDeclaration[] inline = CssShorthands.ExpandAll(CssParser.ParseDeclarationList(style));
				for (int i = 0; i < inline.Length; i++)
				{
					CssDeclaration declaration = inline[i];
					this.Offer(declaration.Name, declaration.Value, declaration.Important ? LevelInlineImportant : LevelInline, 0, i);
				}
			}

			SvgAttributeMap specified = element.Specified;
			specified.Clear();
			foreach (KeyValuePair<string, Winner> winner in this.winners)
			{
				specified[winner.Key] = winner.Value.Value;
			}
		}

		private void CollectCandidates(SvgElement element)
		{
			this.candidates.Clear();
			this.candidates.AddRange(this.index.Universal);
			if (this.index.ByType.TryGetValue(element.LocalName, out List<RuleEntry>? byType))
			{
				this.candidates.AddRange(byType);
			}

			if (this.index.ById.Count > 0 && element.GetAttribute("id") is { } id && this.index.ById.TryGetValue(id, out List<RuleEntry>? byId))
			{
				this.candidates.AddRange(byId);
			}

			// Rules keyed by an ancestor id or class; the walk always maintains the ancestor sets.
			if (this.index.ByAncestorId.Count > 0)
			{
				foreach (string ancestorId in this.ancestorIds.Keys)
				{
					if (this.index.ByAncestorId.TryGetValue(ancestorId, out List<RuleEntry>? list))
					{
						this.candidates.AddRange(list);
					}
				}
			}

			if (this.index.ByAncestorClass.Count > 0)
			{
				foreach (string ancestorClass in this.ancestorClasses.Keys)
				{
					if (this.index.ByAncestorClass.TryGetValue(ancestorClass, out List<RuleEntry>? list))
					{
						this.candidates.AddRange(list);
					}
				}
			}

			if (this.index.ByClass.Count > 0 && element.GetAttribute("class") is { } classes)
			{
				this.seenClasses.Clear();
				foreach (string name in classes.Split(ClassSeparators, StringSplitOptions.RemoveEmptyEntries))
				{
					if (this.seenClasses.Add(name) && this.index.ByClass.TryGetValue(name, out List<RuleEntry>? byClass))
					{
						this.candidates.AddRange(byClass);
					}
				}
			}
		}

		/// <summary>Keeps the declaration when it wins over the current one (later wins on a tie).</summary>
		private void Offer(string name, string value, int level, int specificity, int order)
		{
			if (this.winners.TryGetValue(name, out Winner current))
			{
				if (level < current.Level
					|| (level == current.Level && (specificity < current.Specificity
						|| (specificity == current.Specificity && order < current.Order))))
				{
					return;
				}
			}

			this.winners[name] = new Winner(value, level, specificity, order);
		}
	}

	private readonly record struct Winner(string Value, int Level, int Specificity, int Order);
}
