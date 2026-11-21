// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>A <c>STAT</c> axis value of one axis (formats 1 to 3).</summary>
/// <param name="AxisIndex">The design axis.</param>
/// <param name="Flags">The flags (<see cref="StatTable.Elidable"/>).</param>
/// <param name="NameId">The name ID of the value's name.</param>
/// <param name="Value">The nominal value.</param>
/// <param name="Min">The smallest value it names (format 2), else <paramref name="Value"/>.</param>
/// <param name="Max">The largest value it names (format 2), else <paramref name="Value"/>.</param>
internal readonly record struct StatAxisValue(int AxisIndex, int Flags, int NameId, float Value, float Min, float Max);
