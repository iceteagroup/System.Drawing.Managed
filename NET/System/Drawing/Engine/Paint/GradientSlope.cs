// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Paint;

/// <summary>A gradient with one change of colour: even up to <paramref name="Start"/> and from <paramref name="End"/> on.</summary>
/// <param name="From">The first colour, premultiplied.</param>
/// <param name="To">The second colour, premultiplied.</param>
/// <param name="Start">The position of the first colour, from 0 to 1.</param>
/// <param name="End">The position of the second colour, above <paramref name="Start"/>.</param>
internal readonly record struct GradientSlope(uint From, uint To, float Start, float End);
