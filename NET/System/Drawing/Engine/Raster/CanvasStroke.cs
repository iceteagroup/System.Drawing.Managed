// Copyright (c) Ice Tea Group LLC.

using System.Numerics;

namespace System.Drawing.Engine.Raster;

/// <summary>A pen that a <see cref="PictureCanvas"/> calculates the coverage of.</summary>
internal readonly struct CanvasStroke
{
	/// <summary>The square of the length below which a segment is part of the next one.</summary>
	public const float Shortest = 1e-4F;

	/// <summary>Gets half the width, in pixels.</summary>
	public float Half { get; init; }

	/// <summary>Gets how far the caps reach beyond the ends of an open line.</summary>
	public float Cap { get; init; }

	/// <summary>Gets a value indicating whether the caps are round.</summary>
	public bool RoundCaps { get; init; }

	/// <summary>Gets a value indicating whether the joins are mitered; they are round otherwise.</summary>
	public bool Miter { get; init; }

	/// <summary>Gets how far the joins reach from the points, in <see cref="Half"/>.</summary>
	public float Reach { get; init; }

	/// <summary>Gets what to add to the points: the first pixel is from 0 to 1.</summary>
	public Vector2 Offset { get; init; }
}
