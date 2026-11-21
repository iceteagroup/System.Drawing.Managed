// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>
/// The line breaking of the CSS layout (<c>line-break: auto</c>, <c>word-break: normal</c>) as Chromium does it: UAX #14
/// with the differences measured by the comparison harness of <c>tools/CssTextCompare</c>.
/// </summary>
/// <remarks>
/// Chromium does not break after a solidus before a letter (<c>slash/separated/paths</c>,
/// <c>https://example.com/a/b</c> stay whole), which the default rules allow.
/// </remarks>
internal sealed class CssLineBreakTailoring : LineBreakTailoring
{
	/// <summary>Gets the shared instance.</summary>
	public static CssLineBreakTailoring Instance { get; } = new();

	/// <inheritdoc/>
	public override LineBreakKind AdjustBreak(LineBreakClass before, LineBreakClass after, LineBreakKind kind)
		=> before == LineBreakClass.SY && after is LineBreakClass.AL or LineBreakClass.HL ? LineBreakKind.None : kind;
}
