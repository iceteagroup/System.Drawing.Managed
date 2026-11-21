// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Ico;

/// <summary>One entry of an ICO/CUR directory (ICONDIRENTRY), completed from the image header.</summary>
/// <param name="Index">The position in the directory.</param>
/// <param name="Width">The width from the image header (the directory's bWidth, 0 meaning 256, when unreadable).</param>
/// <param name="Height">The height from the image header (without the AND mask).</param>
/// <param name="ColorCount">The directory's bColorCount (0 for 256 or more colours).</param>
/// <param name="BitCount">The bits per pixel from the image header (PNG: channels × depth; directory wBitCount when unreadable).</param>
/// <param name="HotspotX">The cursor hotspot x (CUR), or 0.</param>
/// <param name="HotspotY">The cursor hotspot y (CUR), or 0.</param>
/// <param name="Offset">The offset of the image data in the file.</param>
/// <param name="Size">The size of the image data (clamped to the file).</param>
/// <param name="IsPng">Whether the image is PNG-compressed.</param>
internal readonly record struct IcoEntry(
	int Index, int Width, int Height, int ColorCount, int BitCount, int HotspotX, int HotspotY, int Offset, int Size, bool IsPng);
