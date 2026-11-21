// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Pixels;

/// <summary>What a blur reads outside the blurred area.</summary>
internal enum BlurEdge
{
	/// <summary>Transparent black (SVG edgeMode none, the CSS blur of an element).</summary>
	Transparent,

	/// <summary>The nearest pixel of the area, repeated (SVG edgeMode duplicate; a backdrop without dark edges).</summary>
	Duplicate,
}
