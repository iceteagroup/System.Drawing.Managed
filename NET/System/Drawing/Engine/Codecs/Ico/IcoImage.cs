// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.Ico;

/// <summary>One image to write with <see cref="IcoEncoder"/>.</summary>
/// <param name="Pixels">The pixels (above 256 × 256 always stored as PNG).</param>
/// <param name="HotspotX">The cursor hotspot x (cursors only).</param>
/// <param name="HotspotY">The cursor hotspot y (cursors only).</param>
internal readonly record struct IcoImage(PixelBuffer Pixels, int HotspotX = 0, int HotspotY = 0);
