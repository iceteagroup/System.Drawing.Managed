// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// The font settings that apply to the GDI layout as well as the CSS layout (CSS <c>font-feature-settings</c>,
/// <c>font-variation-settings</c>, <c>text-decoration-skip-ink</c>): they choose or draw glyphs, and do not depend on
/// how a browser breaks or spaces lines.
/// </summary>
internal sealed class TextFontSettings
{
	/// <summary>Gets or sets the OpenType features turned on or off, or null.</summary>
	public Shaping.FontFeatureSettings? Features { get; set; }

	/// <summary>Gets or sets the variation axis values, or null.</summary>
	public OpenType.FontVariationSettings? Variations { get; set; }

	/// <summary>Gets or sets a value indicating whether underlines skip the glyph ink.</summary>
	public bool SkipInk { get; set; }

	/// <summary>Gets a value indicating whether any setting is set.</summary>
	public bool IsEmpty => this.Features is null && this.Variations is null && !this.SkipInk;
}
