// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Paint;

/// <summary>
/// Adjusts the colours of a texture once, when the brush is created: the hook for GDI+ <c>ImageAttributes</c>
/// (<c>new TextureBrush(image, rect, imageAttributes)</c>), which stream P provides. The default is no adjustment.
/// </summary>
internal interface ITextureColorAdjuster
{
	/// <summary>Adjusts straight (non-premultiplied) ARGB pixels in place.</summary>
	/// <param name="argb">The pixels, 0xAARRGGBB, row by row.</param>
	/// <param name="width">The number of pixels per row.</param>
	/// <param name="height">The number of rows.</param>
	void Adjust(Span<uint> argb, int width, int height);
}
