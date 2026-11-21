// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>One paragraph found by rule P1, in UTF-16 code units.</summary>
/// <param name="Start">The index of the first code unit.</param>
/// <param name="Length">The number of code units, including the paragraph separator.</param>
/// <param name="Level">The paragraph embedding level (0 left-to-right, 1 right-to-left).</param>
internal readonly record struct BidiParagraph(int Start, int Length, byte Level);
