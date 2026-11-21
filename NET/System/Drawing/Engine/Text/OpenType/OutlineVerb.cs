// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>Path verbs stored by <see cref="GlyphOutline"/>.</summary>
internal enum OutlineVerb : byte
{
	/// <summary>Starts a figure (one point).</summary>
	MoveTo,

	/// <summary>A straight segment (one point).</summary>
	LineTo,

	/// <summary>A quadratic Bézier (control and end point).</summary>
	QuadraticTo,

	/// <summary>A cubic Bézier (two controls and end point).</summary>
	CubicTo,

	/// <summary>Closes the figure (no point).</summary>
	Close,
}
