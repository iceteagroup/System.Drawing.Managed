// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Tests.Infrastructure;

/// <summary>
/// The W3C SVG 1.1 SE tests that are out of scope for the renderer, each with the reason.
/// This is the only place where tests are excluded.
/// </summary>
/// <remarks>
/// A pattern ending in <c>*</c> matches every test name that starts with the text before it;
/// any other pattern matches one test name exactly (without the file extension).
/// </remarks>
internal static class W3CExclusions
{
	/// <summary>
	/// Gets the exclusion entries: name or prefix pattern, and the reason.
	/// </summary>
	public static IReadOnlyList<(string Pattern, string Reason)> Entries { get; } = new (string, string)[]
	{
		// Whole areas.
		("animate-*", "SMIL animation is not supported; the documents render in their base state, unlike the references."),
		("interact-*", "Interactivity (events, cursors, pointer-events hit testing) is not rendering."),
		("script-*", "Scripting is not supported."),
		("types-dom-*", "Tests the SVG DOM interfaces through script."),
		("struct-dom-*", "Tests the SVG DOM interfaces through script."),
		("svgdom-*", "Tests the SVG DOM interfaces through script."),
		("fonts-glyph-*", "SVG fonts are not supported."),
		("fonts-elem-*", "SVG fonts are not supported."),
		("fonts-desc-*", "Uses SVG fonts ('font' and 'font-face' elements) for the result."),
		("fonts-kern-*", "Kerning of SVG fonts."),
		("fonts-overview-*", "Uses SVG fonts for the result."),
		("text-altglyph-*", "'altGlyph' requires SVG fonts."),
		("color-prof-*", "ICC color profiles are not supported."),

		// Single tests whose result is produced by script or by user interaction.
		("conform-viewers-03-f", "The result is computed by an onload script."),
		("coords-dom-01-f", "Tests the SVG DOM through script."),
		("coords-dom-02-f", "Tests the SVG DOM through script."),
		("coords-dom-03-f", "Tests the SVG DOM through script."),
		("coords-dom-04-f", "Tests the SVG DOM through script."),
		("extend-namespace-01-f", "The result is computed by an onload script."),
		("filters-conv-03-f", "Tests the 'in1' DOM attribute through script."),
		("masking-path-09-b", "The bounding box is checked through script (getBBox)."),
		("masking-path-12-f", "The result is computed by script (getComputedStyle)."),
		("paths-dom-01-f", "Tests the SVG DOM through script."),
		("paths-dom-02-f", "Tests the SVG DOM through script."),
		("struct-image-11-b", "The reference shows the state after clicking (event handlers)."),
		("struct-svg-01-f", "The result is computed by script (getElementById + DOM)."),
		("struct-svg-02-f", "The result is computed by script (testharness.js)."),
		("struct-use-07-b", "The reference shows the state after clicking (event handlers)."),
		("struct-use-13-f", "Tests dynamic 'use' updates through script."),
		("struct-use-14-f", "Tests dynamic 'use' updates through script."),
		("struct-use-15-f", "Tests dynamic 'use' updates through script."),
		("styling-pres-02-f", "The result is computed by script (DOM attribute storage)."),
		("text-dom-01-f", "Tests the SVG DOM through script."),
		("text-dom-02-f", "Tests the SVG DOM through script."),
		("text-dom-03-f", "Tests the SVG DOM through script."),
		("text-dom-04-f", "Tests the SVG DOM through script."),
		("text-dom-05-f", "Tests the SVG DOM through script."),
		("text-tselect-02-f", "Tests text selection through script."),
		("text-tselect-03-f", "Tests text selection through script."),
	};

	/// <summary>
	/// Returns the reason a test is excluded, or <c>null</c> when it is in scope.
	/// </summary>
	/// <param name="testName">The test name without extension, e.g. <c>shapes-rect-01-t</c>.</param>
	/// <returns>The reason, or <c>null</c>.</returns>
	public static string? GetReason(string testName)
	{
		foreach ((string pattern, string reason) in Entries)
		{
			if (pattern.EndsWith("*", StringComparison.Ordinal)
				? testName.StartsWith(pattern.Substring(0, pattern.Length - 1), StringComparison.OrdinalIgnoreCase)
				: string.Equals(testName, pattern, StringComparison.OrdinalIgnoreCase))
			{
				return reason;
			}
		}

		return null;
	}
}
