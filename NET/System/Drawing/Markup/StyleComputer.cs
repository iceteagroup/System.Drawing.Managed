// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Css;
using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Styling;
using System.Drawing.Text;
using System.Globalization;

namespace System.Drawing.Markup;

/// <summary>Computes the styles of elements: the cascade, inheritance and the values of the properties.</summary>
internal sealed class StyleComputer
{
	private const int MaxShared = 32;

	private readonly MarkupStyle style;
	private readonly StyleRules rules = new();
	private readonly Dictionary<string, FontFamily?> families = new(StringComparer.OrdinalIgnoreCase);
	private readonly Dictionary<MarkupFontKey, MarkupFont> fonts = new();
	private readonly FontFamily monospace;
	private CssMatchContext context = CreateContext();

	/// <summary>
	/// Initializes a new instance of the <see cref="StyleComputer"/> class.
	/// </summary>
	/// <param name="font">The font of the document.</param>
	/// <param name="style">The style of the document.</param>
	/// <param name="isMarkdown">Whether the document is Markdown.</param>
	/// <param name="styleSheets">The style sheets of the document.</param>
	public StyleComputer(Font font, MarkupStyle style, bool isMarkdown, List<string> styleSheets)
	{
		this.style = style;
		this.monospace = style.MonospaceFontFamily ?? FontFamily.GenericMonospace;
		this.rules.Add(StyleSheets.Html, 0);
		if (isMarkdown)
		{
			this.rules.Add(StyleSheets.Markdown, 0);
		}

		this.rules.Add(style.ParsedStyleSheet, 1);
		foreach (string sheet in styleSheets)
		{
			this.rules.Add(CssParser.ParseStyleSheet(sheet), 1);
		}

		float size = font.Unit is GraphicsUnit.Pixel or GraphicsUnit.World ? font.Size : font.SizeInPoints * 96F / 72F;
		this.Initial = new BoxStyle
		{
			Family = font.FontFamily,
			FontSize = MathCompat.Clamp(size, 0.1F, MarkupLimits.MaxFontSize),
			Bold = font.Bold,
			Italic = font.Italic,
			Underline = font.Underline,
			Strikeout = font.Strikeout,
			Color = style.ForeColor,
			AccentColor = style.AccentColor,
			RightToLeft = style.RightToLeft,
		};
		this.Initial.Font = this.GetFont(this.Initial);
	}

	/// <summary>Gets the style the body inherits.</summary>
	public BoxStyle Initial { get; }

	/// <summary>Forgets what is known of the tree, which has changed.</summary>
	public void TreeChanged() => this.context = CreateContext();

	/// <summary>Computes the style of an element.</summary>
	/// <param name="element">The element.</param>
	/// <param name="parent">The style of its parent.</param>
	/// <returns>The style, which other elements can share.</returns>
	public BoxStyle Compute(SvgElement element, BoxStyle parent)
	{
		StyleBlock[] blocks = this.rules.Match(element, this.context, out int defaults);
		List<CssDeclaration>? hints = StyleHints.Get(element, parent.RightToLeft);
		StyleBlock? inline = element.GetAttribute("style") is { Length: > 0 } text ? StyleShorthands.Expand(CssParser.ParseDeclarationList(text)) : null;
		bool canShare = hints is null && inline is null;
		if (canShare && FindShared(parent, blocks) is { } shared)
		{
			return shared;
		}

		var values = new List<CssDeclaration>();
		for (int i = 0; i <= blocks.Length; i++)
		{
			if (i == defaults && hints is not null)
			{
				values.AddRange(hints);
			}

			if (i < blocks.Length)
			{
				values.AddRange(blocks[i].Normal);
			}
		}

		if (inline is not null)
		{
			values.AddRange(inline.Normal);
		}

		foreach (StyleBlock block in blocks)
		{
			values.AddRange(block.Important);
		}

		if (inline is not null)
		{
			values.AddRange(inline.Important);
		}

		BoxStyle result = this.Apply(values, parent);
		if (canShare && (parent.Shared ??= new()).Count < MaxShared)
		{
			parent.Shared.Add((blocks, result));
		}

		return result;
	}

	/// <summary>Returns the font of a style.</summary>
	/// <param name="boxStyle">The style.</param>
	/// <returns>The font, the same for the styles that have the same one.</returns>
	public MarkupFont GetFont(BoxStyle boxStyle)
	{
		MarkupFontKey key = boxStyle.FontKey;
		if (!this.fonts.TryGetValue(key, out MarkupFont? font))
		{
			this.fonts[key] = font = new MarkupFont(key);
		}

		return font;
	}

	private static CssMatchContext CreateContext() => new() { TypeComparison = StringComparison.OrdinalIgnoreCase };

	private static BoxStyle? FindShared(BoxStyle parent, StyleBlock[] blocks)
	{
		if (parent.Shared is not null)
		{
			foreach ((StyleBlock[] Blocks, BoxStyle Style) shared in parent.Shared)
			{
				if (shared.Blocks.AsSpan().SequenceEqual(blocks))
				{
					return shared.Style;
				}
			}
		}

		return null;
	}

	private BoxStyle Apply(List<CssDeclaration> values, BoxStyle parent)
	{
		BoxStyle result = parent.CreateChild();

		// The other values depend on these.
		foreach (CssDeclaration value in values)
		{
			switch (value.Name)
			{
				case "font-size":
					result.FontSize = this.ParseFontSize(value.Value, parent.FontSize) ?? result.FontSize;
					break;
				case "direction":
					result.RightToLeft = Is(value.Value, "rtl") || (!Is(value.Value, "ltr") && result.RightToLeft);
					break;
				case "color":
					result.Color = Is(value.Value, "inherit") || Is(value.Value, "currentcolor") ? parent.Color
						: Is(value.Value, "initial") ? this.Initial.Color
						: this.ParseColor(value.Value) ?? result.Color;
					break;
			}
		}

		foreach (CssDeclaration value in values)
		{
			string text = value.Value;
			if (Is(text, "inherit") || Is(text, "initial") || Is(text, "unset"))
			{
				BoxStyle source = Is(text, "inherit") ? parent : Is(text, "initial") ? this.Initial : parent.CreateChild();
				CopyProperty(value.Name, source, result);
			}
			else
			{
				this.ApplyProperty(value.Name, text, result, parent);
			}
		}

		if (result.VerticalAlign == BoxVerticalAlign.Baseline)
		{
			result.BaselineShift = MathCompat.Clamp(result.BaselineShift, -MarkupLimits.MaxFontSize, MarkupLimits.MaxFontSize);
		}

		result.Font = this.GetFont(result);
		return result;
	}

	private void ApplyProperty(string name, string value, BoxStyle s, BoxStyle parent)
	{
		string keyword = value.ToLowerInvariant();
		switch (name)
		{
			case "display":
				s.Display = keyword switch
				{
					"none" => BoxDisplay.None,
					"inline" or "inline-block" or "inline-flex" or "inline-grid" or "contents" or "ruby" => BoxDisplay.Inline,
					"list-item" => BoxDisplay.ListItem,
					"table" or "inline-table" => BoxDisplay.Table,
					"table-row-group" or "table-header-group" or "table-footer-group" => BoxDisplay.TableRowGroup,
					"table-row" => BoxDisplay.TableRow,
					"table-cell" => BoxDisplay.TableCell,
					"table-column" or "table-column-group" => BoxDisplay.None,
					_ => BoxDisplay.Block,
				};
				break;
			case "visibility":
				s.Hidden = keyword is "hidden" or "collapse";
				break;
			case "background-color":
				s.BackColor = keyword == "currentcolor" ? s.Color : this.ParseColor(value) ?? s.BackColor;
				break;
			case "accent-color":
				s.AccentColor = this.ParseColor(value) ?? s.AccentColor;
				break;
			case "font-family":
				s.Family = this.ParseFamily(value) ?? s.Family;
				break;
			case "font-weight":
				s.Bold = keyword switch
				{
					"bold" or "bolder" => true,
					"normal" or "lighter" => false,
					_ => SvgValueParser.TryParseNumber(value, out float weight) ? weight >= 600 : s.Bold,
				};
				break;
			case "font-style":
				s.Italic = keyword == "italic" || keyword.StartsWith("oblique", StringComparison.Ordinal);
				break;
			case "text-decoration-line":
				// The decorations of the parent go through its children, whatever they say.
				s.Underline = parent.Underline || keyword.IndexOf("underline", StringComparison.Ordinal) >= 0;
				s.Strikeout = parent.Strikeout || keyword.IndexOf("line-through", StringComparison.Ordinal) >= 0;
				break;
			case "letter-spacing":
				s.LetterSpacing = keyword == "normal" ? 0F : MathCompat.Clamp(this.ParsePixels(value, s) ?? s.LetterSpacing, -100F, 1000F);
				break;
			case "line-height":
				this.ApplyLineHeight(keyword, s);
				break;
			case "text-align":
				s.Align = keyword switch
				{
					"left" or "-webkit-left" => BoxAlign.Left,
					"right" or "-webkit-right" => BoxAlign.Right,
					"center" or "-webkit-center" => BoxAlign.Center,
					"end" => BoxAlign.End,
					"start" or "justify" => BoxAlign.Start,
					_ => s.Align,
				};
				break;
			case "text-transform":
				s.TextTransform = keyword;
				break;
			case "white-space":
				s.WhiteSpace = keyword switch
				{
					"nowrap" => BoxWhiteSpace.NoWrap,
					"pre" => BoxWhiteSpace.Pre,
					"pre-wrap" or "break-spaces" => BoxWhiteSpace.PreWrap,
					"pre-line" => BoxWhiteSpace.PreLine,
					"normal" => BoxWhiteSpace.Normal,
					_ => s.WhiteSpace,
				};
				break;
			case "overflow-wrap" or "word-wrap":
				s.BreakWords = keyword is "break-word" or "anywhere";
				break;
			case "word-break":
				s.BreakWords |= keyword is "break-all" or "break-word";
				break;
			case "vertical-align":
				this.ApplyVerticalAlign(keyword, s, parent);
				break;
			case "list-style-type":
				s.ListStyle = keyword;
				break;
			case "border-collapse":
				s.Collapse = keyword == "collapse";
				break;
			case "border-spacing":
				List<string> spacing = StyleShorthands.Split(value);
				if (spacing.Count is 1 or 2 && this.ParsePixels(spacing[0], s) is >= 0 and var spacingX && this.ParsePixels(spacing[spacing.Count - 1], s) is >= 0 and var spacingY)
				{
					s.SpacingX = spacingX;
					s.SpacingY = spacingY;
				}

				break;
			case "border-radius":
				List<string> radii = StyleShorthands.Split(value);
				s.Radius = radii.Count > 0 ? Math.Max(0F, this.ParsePixels(radii[0], s) ?? 0F) : 0F;
				break;
			case "box-sizing":
				s.BorderBox = keyword == "border-box";
				break;
			case "width":
				s.Width = this.ParseSize(value, s) ?? s.Width;
				break;
			case "min-width":
				s.MinWidth = this.ParseSize(value, s) ?? s.MinWidth;
				break;
			case "max-width":
				s.MaxWidth = this.ParseSize(value, s) ?? s.MaxWidth;
				break;
			case "height":
				s.Height = this.ParseSize(value, s) ?? s.Height;
				break;
			case "min-height":
				s.MinHeight = this.ParseSize(value, s) ?? s.MinHeight;
				break;
			default:
				this.ApplySide(name, value, keyword, s);
				break;
		}
	}

	private void ApplyLineHeight(string value, BoxStyle s)
	{
		if (value == "normal")
		{
			s.LineHeight = s.LineHeightFactor = null;
		}
		else if (SvgValueParser.TryParseNumber(value, out float factor) && factor >= 0)
		{
			s.LineHeightFactor = Math.Min(factor, 1000F);
			s.LineHeight = null;
		}
		else if (this.ParseLength(value, s.FontSize) is { } length && length.Value >= 0)
		{
			s.LineHeight = length.Resolve(s.FontSize);
			s.LineHeightFactor = null;
		}
	}

	private void ApplyVerticalAlign(string value, BoxStyle s, BoxStyle parent)
	{
		s.VerticalAlign = BoxVerticalAlign.Baseline;
		s.BaselineShift = parent.BaselineShift;
		switch (value)
		{
			case "baseline":
				break;
			case "top" or "text-top":
				s.VerticalAlign = BoxVerticalAlign.Top;
				break;
			case "middle":
				s.VerticalAlign = BoxVerticalAlign.Middle;
				break;
			case "bottom" or "text-bottom":
				s.VerticalAlign = BoxVerticalAlign.Bottom;
				break;
			case "sub":
				s.BaselineShift += (parent.FontSize / 5F) + 1F;
				break;
			case "super":
				s.BaselineShift -= (parent.FontSize / 3F) + 1F;
				break;
			default:
				s.BaselineShift -= this.ParseLength(value, s.FontSize)?.Resolve(s.FontSize * 1.2F) ?? 0F;
				break;
		}
	}

	// margin-left, padding-inline-start, border-top-width and the others of a side.
	private void ApplySide(string name, string value, string keyword, BoxStyle s)
	{
		int dash = name.IndexOf('-');
		if (dash < 0)
		{
			return;
		}

		string group = name.Substring(0, dash);
		if (group is not ("margin" or "padding" or "border"))
		{
			return;
		}

		string rest = name.Substring(dash + 1);
		BoxSide side;
		if (rest.StartsWith("top", StringComparison.Ordinal))
		{
			side = BoxSide.Top;
		}
		else if (rest.StartsWith("bottom", StringComparison.Ordinal))
		{
			side = BoxSide.Bottom;
		}
		else if (rest.StartsWith("left", StringComparison.Ordinal) || rest.StartsWith(s.RightToLeft ? "inline-end" : "inline-start", StringComparison.Ordinal))
		{
			side = BoxSide.Left;
		}
		else if (rest.StartsWith("right", StringComparison.Ordinal) || rest.StartsWith("inline-", StringComparison.Ordinal))
		{
			side = BoxSide.Right;
		}
		else
		{
			return;
		}

		switch (group)
		{
			case "margin":
				s.Margin[side] = keyword == "auto" ? BoxLength.Auto : this.ParseLength(value, s.FontSize) ?? s.Margin[side];
				break;
			case "padding":
				s.Padding[side] = this.ParseLength(value, s.FontSize) is { Value: >= 0 } padding ? padding : s.Padding[side];
				break;
			case "border" when rest.EndsWith("-width", StringComparison.Ordinal):
				s.BorderWidths[side] = keyword switch
				{
					"thin" => 1F,
					"medium" => 3F,
					"thick" => 5F,
					_ => this.ParsePixels(value, s) is >= 0 and var width ? width : s.BorderWidths[side],
				};
				break;
			case "border" when rest.EndsWith("-style", StringComparison.Ordinal):
				s.BorderStyles[side] = keyword switch
				{
					"none" or "hidden" => BoxBorderStyle.None,
					"dashed" => BoxBorderStyle.Dashed,
					"dotted" => BoxBorderStyle.Dotted,
					_ => BoxBorderStyle.Solid,
				};
				break;
			case "border" when rest.EndsWith("-color", StringComparison.Ordinal):
				s.BorderColors[side] = keyword == "currentcolor" ? null : this.ParseColor(value) ?? s.BorderColors[side];
				break;
		}
	}

	private static void CopyProperty(string name, BoxStyle from, BoxStyle to)
	{
		switch (name)
		{
			case "background-color": to.BackColor = from.BackColor; break;
			case "accent-color": to.AccentColor = from.AccentColor; break;
			case "font-family": to.Family = from.Family; break;
			case "font-weight": to.Bold = from.Bold; break;
			case "font-style": to.Italic = from.Italic; break;
			case "letter-spacing": to.LetterSpacing = from.LetterSpacing; break;
			case "line-height":
				to.LineHeight = from.LineHeight;
				to.LineHeightFactor = from.LineHeightFactor;
				break;
			case "text-align": to.Align = from.Align; break;
			case "text-transform": to.TextTransform = from.TextTransform; break;
			case "white-space": to.WhiteSpace = from.WhiteSpace; break;
			case "overflow-wrap" or "word-wrap" or "word-break": to.BreakWords = from.BreakWords; break;
			case "list-style-type": to.ListStyle = from.ListStyle; break;
			case "border-collapse": to.Collapse = from.Collapse; break;
			case "border-spacing":
				to.SpacingX = from.SpacingX;
				to.SpacingY = from.SpacingY;
				break;
			case "border-radius": to.Radius = from.Radius; break;
			case "vertical-align":
				to.VerticalAlign = from.VerticalAlign;
				to.BaselineShift = from.BaselineShift;
				break;
			case "display": to.Display = from.Display; break;
			case "visibility": to.Hidden = from.Hidden; break;
			case "box-sizing": to.BorderBox = from.BorderBox; break;
			case "width": to.Width = from.Width; break;
			case "min-width": to.MinWidth = from.MinWidth; break;
			case "max-width": to.MaxWidth = from.MaxWidth; break;
			case "height": to.Height = from.Height; break;
			case "min-height": to.MinHeight = from.MinHeight; break;
			default:
				if (name.StartsWith("margin-", StringComparison.Ordinal))
				{
					to.Margin = from.Margin;
				}
				else if (name.StartsWith("padding-", StringComparison.Ordinal))
				{
					to.Padding = from.Padding;
				}
				else if (name.StartsWith("border-", StringComparison.Ordinal))
				{
					to.BorderWidths = from.BorderWidths;
					to.BorderStyles = from.BorderStyles;
					to.BorderColors = from.BorderColors;
				}

				break;
		}
	}

	private static bool Is(string value, string keyword) => StyleShorthands.IsKeyword(value, keyword);

	private Color? ParseColor(string value)
	{
		if (value.StartsWith("-sdm-", StringComparison.Ordinal))
		{
			return value switch
			{
				"-sdm-link" => this.style.LinkColor,
				"-sdm-muted" => this.style.MutedColor,
				"-sdm-code" => this.style.CodeBackColor,
				"-sdm-border" => this.style.BorderColor,
				_ => null,
			};
		}

		return SvgValueParser.TryParseColor(value, out Color color) ? color : null;
	}

	private float? ParseFontSize(string value, float parentSize)
	{
		float root = this.Initial.FontSize;
		float? size = value.ToLowerInvariant() switch
		{
			"xx-small" => root * 9F / 16F,
			"x-small" => root * 10F / 16F,
			"small" => root * 13F / 16F,
			"medium" or "initial" => root,
			"large" => root * 18F / 16F,
			"x-large" => root * 24F / 16F,
			"xx-large" => root * 2F,
			"xxx-large" => root * 3F,
			"smaller" => parentSize / 1.2F,
			"larger" => parentSize * 1.2F,
			"inherit" or "unset" => parentSize,
			_ => this.ParseLength(value, parentSize) is { Value: >= 0 } length ? length.Resolve(parentSize) : null,
		};

		// A size of 0 hides the text; a font cannot have it.
		return size is { } s ? MathCompat.Clamp(s, 0.1F, MarkupLimits.MaxFontSize) : null;
	}

	private float? ParsePixels(string value, BoxStyle s) => this.ParseLength(value, s.FontSize) is { Unit: BoxLengthUnit.Pixel } length ? length.Value : null;

	private BoxLength? ParseSize(string value, BoxStyle s) => Is(value, "auto") || Is(value, "none") ? BoxLength.Auto
		: this.ParseLength(value, s.FontSize) is { Value: >= 0 } length ? length : null;

	private BoxLength? ParseLength(string value, float fontSize)
	{
		if (!SvgValueParser.TryParseLength(value, out SvgLength length))
		{
			return null;
		}

		float? pixels = length.Unit switch
		{
			SvgLengthUnit.Px => length.Value,
			SvgLengthUnit.Number => length.Value == 0 ? 0F : null,
			SvgLengthUnit.Percent => length.Value,
			SvgLengthUnit.Em => length.Value * fontSize,
			SvgLengthUnit.Ex => length.Value * fontSize / 2F,
			SvgLengthUnit.Rem => length.Value * this.Initial.FontSize,
			SvgLengthUnit.In => length.Value * 96F,
			SvgLengthUnit.Cm => length.Value * 96F / 2.54F,
			SvgLengthUnit.Mm => length.Value * 96F / 25.4F,
			SvgLengthUnit.Pt => length.Value * 96F / 72F,
			SvgLengthUnit.Pc => length.Value * 16F,
			_ => null,
		};
		return pixels is { } p && MathCompat.IsFinite(p)
			? new BoxLength(MathCompat.Clamp(p, -MarkupLimits.MaxLength, MarkupLimits.MaxLength), length.Unit == SvgLengthUnit.Percent ? BoxLengthUnit.Percent : BoxLengthUnit.Pixel)
			: null;
	}

	// The first family of the list that is installed.
	private FontFamily? ParseFamily(string value)
	{
		foreach (string part in StyleShorthands.Split(value, ','))
		{
			string name = part.Trim(' ', '"', '\'');
			if (!this.families.TryGetValue(name, out FontFamily? family))
			{
				this.families[name] = family = this.FindFamily(name);
			}

			if (family is not null)
			{
				return family;
			}
		}

		return null;
	}

	private FontFamily? FindFamily(string name)
	{
		switch (name.ToLowerInvariant())
		{
			case "-sdm-code" or "monospace" or "ui-monospace":
				return this.monospace;
			case "sans-serif" or "ui-sans-serif":
				return FontFamily.GenericSansSerif;
			case "serif" or "ui-serif":
				return FontFamily.GenericSerif;
			case "system-ui" or "-apple-system" or "blinkmacsystemfont":
				return this.Initial.Family;
		}

		if (string.Equals(name, this.Initial.Family.Name, StringComparison.OrdinalIgnoreCase))
		{
			return this.Initial.Family;
		}

		if (name.Length == 0)
		{
			return null;
		}

		if (FontRegistry.ResolveInstalled(name) is not null)
		{
			return new FontFamily(name);
		}

		foreach (string substitute in FontFamily.GetMetricCompatibleNames(name))
		{
			if (FontRegistry.ResolveInstalled(substitute) is not null)
			{
				return new FontFamily(substitute);
			}
		}

		return null;
	}
}
