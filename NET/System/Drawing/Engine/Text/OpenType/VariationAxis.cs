// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>One variation axis of <c>fvar</c>.</summary>
/// <param name="Tag">The axis tag (e.g. <c>wght</c>).</param>
/// <param name="Min">The minimum value.</param>
/// <param name="Default">The default value (the instance this engine renders).</param>
/// <param name="Max">The maximum value.</param>
/// <param name="Flags">The axis flags (bit 0 hidden).</param>
/// <param name="NameId">The name ID of the axis name.</param>
internal readonly record struct VariationAxis(uint Tag, float Min, float Default, float Max, ushort Flags, ushort NameId);

/// <summary>One named instance of <c>fvar</c>.</summary>
/// <param name="SubfamilyNameId">The name ID of the instance's subfamily name.</param>
/// <param name="PostScriptNameId">The name ID of the PostScript name, or 0xFFFF.</param>
/// <param name="Coordinates">The axis coordinates.</param>
internal readonly record struct NamedInstance(ushort SubfamilyNameId, ushort PostScriptNameId, float[] Coordinates);
