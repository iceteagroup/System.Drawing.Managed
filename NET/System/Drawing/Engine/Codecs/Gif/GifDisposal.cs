// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Gif;

/// <summary>The GIF disposal method of a frame (Graphic Control Extension, spec section 23).</summary>
internal enum GifDisposal
{
	/// <summary>No disposal specified: treated like <see cref="DoNotDispose"/>.</summary>
	Unspecified = 0,

	/// <summary>Leave the frame in place.</summary>
	DoNotDispose = 1,

	/// <summary>Restore the frame's area to the background (GDI+: to transparent).</summary>
	RestoreToBackground = 2,

	/// <summary>Restore the frame's area to what it was before the frame was drawn.</summary>
	RestoreToPrevious = 3,
}
