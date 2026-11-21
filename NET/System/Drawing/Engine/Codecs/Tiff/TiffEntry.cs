// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Tiff;

/// <summary>One field of an image file directory: tag, type, count and where its value bytes are.</summary>
/// <param name="Tag">The tag number.</param>
/// <param name="Type">The field type (1 BYTE ... 12 DOUBLE, 13 IFD).</param>
/// <param name="Count">The number of values.</param>
/// <param name="Offset">The file offset of the value bytes (inside the entry when they fit in 4 bytes).</param>
/// <param name="Length">The length of the value bytes.</param>
internal readonly record struct TiffEntry(int Tag, int Type, uint Count, int Offset, int Length);
