// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>The face chosen for a request and the styles that must be simulated.</summary>
/// <param name="Face">The chosen face.</param>
/// <param name="SimulateBold">Whether bold must be simulated (the family has no bold face).</param>
/// <param name="SimulateItalic">Whether italic must be simulated (the family has no italic face).</param>
internal sealed record FontMatch(FontFaceInfo Face, bool SimulateBold, bool SimulateItalic);
