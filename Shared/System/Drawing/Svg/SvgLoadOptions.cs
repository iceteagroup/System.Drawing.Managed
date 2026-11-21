// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg;

/// <summary>
/// Options for loading an <see cref="SvgDocument"/>. The defaults are safe for untrusted input.
/// </summary>
public sealed class SvgLoadOptions
{
	/// <summary>
	/// Gets or sets the URI that relative references are resolved against.
	/// </summary>
	public Uri? BaseUri { get; set; }

	/// <summary>
	/// Gets or sets the resolver for external resources. Null (the default) means only <c>data:</c> URIs
	/// and references inside the document are used; everything else is skipped with a warning.
	/// </summary>
	public ISvgResourceResolver? Resolver { get; set; }

	/// <summary>
	/// Gets or sets the limits that protect against hostile or runaway input.
	/// </summary>
	public SvgLimits Limits { get; set; } = new SvgLimits();

	/// <summary>
	/// Gets or sets an additional user style sheet (CSS), applied with user-origin priority.
	/// </summary>
	public string? UserStyleSheet { get; set; }

	/// <summary>
	/// Gets or sets the languages used to evaluate <c>systemLanguage</c> in <c>&lt;switch&gt;</c>.
	/// Defaults to the current UI culture.
	/// </summary>
	public IReadOnlyList<string>? Languages { get; set; }
}
