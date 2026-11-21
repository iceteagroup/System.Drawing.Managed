// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>One record of an sfnt table directory.</summary>
/// <param name="Tag">The table tag.</param>
/// <param name="Checksum">The checksum stored in the directory.</param>
/// <param name="Offset">The offset of the table from the start of the file.</param>
/// <param name="Length">The length of the table in bytes.</param>
internal readonly record struct TableRecord(uint Tag, uint Checksum, int Offset, int Length);
