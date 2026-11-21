// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>The lookups of one stage of a shape plan, in lookup list order, each with the feature bits enabling it.</summary>
/// <param name="Number">The stage number of the shaper (shapers act between stages).</param>
/// <param name="Lookups">The lookup indices.</param>
/// <param name="Masks">The feature bits of each lookup.</param>
internal sealed record ShapeStage(int Number, int[] Lookups, uint[] Masks);
