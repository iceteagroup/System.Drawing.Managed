// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>A run of text in one script (UTF-16 code units).</summary>
/// <param name="Start">The first code unit.</param>
/// <param name="Length">The number of code units.</param>
/// <param name="Script">The resolved script; <see cref="UnicodeScript.Common"/> when the run has no specific script.</param>
internal readonly record struct ScriptRun(int Start, int Length, UnicodeScript Script);
