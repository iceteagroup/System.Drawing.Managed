// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>
/// The line breaking of the Firefox variant of the CSS layout (<c>line-break: auto</c>, <c>word-break: normal</c>):
/// UAX #14 with the differences measured by the comparison harness of <c>tools/CssTextCompare</c>.
/// </summary>
/// <remarks>
/// Unlike Chromium, Firefox breaks after a solidus before a letter (<c>https://|example.com/|path</c>,
/// <c>slash/|separated</c>), but not before a digit (<c>a/1</c>, <c>1/2</c>). It breaks after a hyphen before a
/// digit (<c>2024-|01-|02</c>, <c>x-|1</c>; the layout keeps a hyphen at the start of a word with its digit, as in
/// <c>-5</c>) and after a hyphen at the start of a word before a letter (<c>-|leading</c>).
/// </remarks>
internal sealed class FirefoxLineBreakTailoring : LineBreakTailoring
{
	/// <summary>Gets the shared instance.</summary>
	public static FirefoxLineBreakTailoring Instance { get; } = new();

	/// <inheritdoc/>
	public override LineBreakKind AdjustBreak(LineBreakClass before, LineBreakClass after, LineBreakKind kind) => (before, after) switch
	{
		(LineBreakClass.SY, LineBreakClass.NU) => LineBreakKind.None,
		(LineBreakClass.HY, LineBreakClass.NU or LineBreakClass.AL or LineBreakClass.HL) => LineBreakKind.Allowed,
		_ => kind,
	};
}
