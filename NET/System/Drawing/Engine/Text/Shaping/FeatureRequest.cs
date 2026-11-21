// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>A feature a shaper asks for: its tag, its stage, and whether it applies to every glyph.</summary>
/// <param name="Tag">The feature tag.</param>
/// <param name="Stage">The stage: features of one stage apply together, in lookup list order.</param>
/// <param name="Global">Whether the feature applies to every glyph (else only to the glyphs whose mask has its bit).</param>
internal readonly record struct FeatureRequest(uint Tag, int Stage, bool Global = true);
