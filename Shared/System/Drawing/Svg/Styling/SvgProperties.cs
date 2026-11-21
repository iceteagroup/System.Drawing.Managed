// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Styling;

/// <summary>
/// Describes one styling property.
/// </summary>
/// <param name="Name">The property name ("fill").</param>
/// <param name="Inherited">True when the property inherits by default.</param>
/// <param name="Initial">The initial value as CSS text.</param>
/// <param name="IsPresentationAttribute">True when the property can be set with an attribute of the same name.</param>
internal sealed record SvgPropertyInfo(string Name, bool Inherited, string Initial, bool IsPresentationAttribute = true);

/// <summary>
/// The styling properties the renderer understands (SVG 1.1 §N "Property Index", plus the SVG 2 /
/// CSS additions in scope). The CSS cascade uses this table to decide which attributes are
/// presentation attributes; the style resolver uses it for inheritance and initial values.
/// Properties not listed here are ignored (no warning).
/// </summary>
internal static class SvgProperties
{
	private static readonly SvgPropertyInfo[] Table =
	[
		// Inherited
		new("clip-rule", true, "nonzero"),
		new("color", true, "black"),
		new("color-interpolation", true, "sRGB"),
		new("color-interpolation-filters", true, "linearRGB"),
		new("color-rendering", true, "auto"),
		new("cursor", true, "auto"),
		new("direction", true, "ltr"),
		new("fill", true, "black"),
		new("fill-opacity", true, "1"),
		new("fill-rule", true, "nonzero"),
		new("font-family", true, ""),
		new("font-size", true, "medium"),
		new("font-size-adjust", true, "none"),
		new("font-stretch", true, "normal"),
		new("font-style", true, "normal"),
		new("font-variant", true, "normal"),
		new("font-weight", true, "normal"),
		new("glyph-orientation-horizontal", true, "0deg"),
		new("glyph-orientation-vertical", true, "auto"),
		new("image-rendering", true, "auto"),
		new("kerning", true, "auto"),
		new("letter-spacing", true, "normal"),
		new("marker-start", true, "none"),
		new("marker-mid", true, "none"),
		new("marker-end", true, "none"),
		new("paint-order", true, "normal"),
		new("pointer-events", true, "visiblePainted"),
		new("shape-rendering", true, "auto"),
		new("stroke", true, "none"),
		new("stroke-dasharray", true, "none"),
		new("stroke-dashoffset", true, "0"),
		new("stroke-linecap", true, "butt"),
		new("stroke-linejoin", true, "miter"),
		new("stroke-miterlimit", true, "4"),
		new("stroke-opacity", true, "1"),
		new("stroke-width", true, "1"),
		new("text-anchor", true, "start"),
		new("text-rendering", true, "auto"),
		new("visibility", true, "visible"),
		new("white-space", true, "normal", IsPresentationAttribute: false),
		new("word-spacing", true, "normal"),
		new("writing-mode", true, "lr-tb"),

		// Not inherited
		new("alignment-baseline", false, "auto"),
		new("baseline-shift", false, "baseline"),
		new("clip", false, "auto"),
		new("clip-path", false, "none"),
		new("display", false, "inline"),
		new("dominant-baseline", false, "auto"),
		new("enable-background", false, "accumulate"),
		new("filter", false, "none"),
		new("flood-color", false, "black"),
		new("flood-opacity", false, "1"),
		new("isolation", false, "auto"),
		new("lighting-color", false, "white"),
		new("mask", false, "none"),
		new("mix-blend-mode", false, "normal"),
		new("opacity", false, "1"),
		new("overflow", false, "visible"),
		new("stop-color", false, "black"),
		new("stop-opacity", false, "1"),
		new("text-decoration", false, "none"),
		new("transform-origin", false, "0 0", IsPresentationAttribute: false),
		new("unicode-bidi", false, "normal"),
		new("vector-effect", false, "none"),
	];

	private static readonly Dictionary<string, SvgPropertyInfo> ByName = CreateIndex();

	/// <summary>Gets all known properties.</summary>
	public static IReadOnlyList<SvgPropertyInfo> All => Table;

	/// <summary>
	/// Shorthands expanded by the CSS parser before the cascade: "font" → font-*, "marker" → marker-start/mid/end.
	/// </summary>
	public static IReadOnlyList<string> Shorthands { get; } = ["font", "marker"];

	/// <summary>Returns the property with the given name, or null.</summary>
	public static SvgPropertyInfo? Get(string name) => ByName.TryGetValue(name, out SvgPropertyInfo? info) ? info : null;

	/// <summary>Returns true when <paramref name="attributeName"/> is a presentation attribute.</summary>
	public static bool IsPresentationAttribute(string attributeName)
		=> ByName.TryGetValue(attributeName, out SvgPropertyInfo? info) && info.IsPresentationAttribute;

	private static Dictionary<string, SvgPropertyInfo> CreateIndex()
	{
		var index = new Dictionary<string, SvgPropertyInfo>(StringComparer.Ordinal);
		foreach (SvgPropertyInfo info in Table)
		{
			index.Add(info.Name, info);
		}

		return index;
	}
}
