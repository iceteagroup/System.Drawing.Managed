// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Png;

/// <summary>What happens to the area of an animation frame before the next frame is drawn (fcTL dispose_op).</summary>
internal enum PngDisposal
{
	/// <summary>The frame stays on the canvas.</summary>
	None = 0,

	/// <summary>The area becomes transparent.</summary>
	Background = 1,

	/// <summary>The area shows again what it showed before the frame.</summary>
	Previous = 2,
}
