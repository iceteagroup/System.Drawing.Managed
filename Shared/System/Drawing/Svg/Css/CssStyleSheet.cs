// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Css;

/// <summary>
/// A CSS declaration: <c>name: value [!important]</c>.
/// </summary>
/// <param name="Name">The property name, ASCII-lowercased (custom properties keep their case).</param>
/// <param name="Value">The value, re-serialized from its tokens: comments removed, whitespace collapsed, trimmed, escapes decoded, without "!important".</param>
/// <param name="Important">True for an <c>!important</c> declaration.</param>
internal sealed record CssDeclaration(string Name, string Value, bool Important);

/// <summary>
/// A style rule: a selector list and its declarations.
/// </summary>
/// <param name="Selectors">The selectors.</param>
/// <param name="Declarations">The declarations in source order (not yet expanded or filtered).</param>
internal sealed record CssStyleRule(CssSelectorList Selectors, IReadOnlyList<CssDeclaration> Declarations);

/// <summary>
/// An <c>@import</c> rule.
/// </summary>
/// <param name="Url">The URL as written (not resolved).</param>
/// <param name="Media">The media query list text, empty when absent.</param>
internal sealed record CssImport(string Url, string Media);

/// <summary>
/// A parsed style sheet. Immutable after <see cref="CssParser.ParseStyleSheet"/> returns it.
/// </summary>
/// <remarks>
/// <c>@media</c> blocks are evaluated while parsing (<see cref="CssMedia"/>): the rules of a matching block are
/// included in <see cref="Rules"/> in source order, the others are dropped. Other at-rules are skipped, except
/// <c>@import</c> (collected in <see cref="Imports"/>) and <c>@font-face</c> (collected in <see cref="FontFaces"/>).
/// </remarks>
internal sealed class CssStyleSheet
{
	/// <summary>Gets an empty style sheet.</summary>
	public static CssStyleSheet Empty { get; } = new();

	/// <summary>Gets the style rules in source order.</summary>
	public List<CssStyleRule> Rules { get; } = new();

	/// <summary>Gets the valid <c>@import</c> rules (those before any other rule).</summary>
	public List<CssImport> Imports { get; } = new();

	/// <summary>Gets the declaration blocks of the <c>@font-face</c> rules.</summary>
	public List<IReadOnlyList<CssDeclaration>> FontFaces { get; } = new();
}
