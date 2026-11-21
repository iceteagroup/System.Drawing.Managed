// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>One decoded name record.</summary>
/// <param name="PlatformId">The platform (0 Unicode, 1 Macintosh, 3 Windows).</param>
/// <param name="EncodingId">The platform-specific encoding.</param>
/// <param name="LanguageId">The language (Windows LCID for platform 3; Macintosh language code for platform 1;
/// 0x8000 and above refer to language tags of a version 1 table).</param>
/// <param name="NameId">The name ID.</param>
/// <param name="Value">The decoded string.</param>
internal readonly record struct NameRecord(int PlatformId, int EncodingId, int LanguageId, int NameId, string Value);
