// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Styling;

/// <summary>
/// The CSS system colors (CSS Color Module Level 4, "System Colors"), including the deprecated CSS 2 names that
/// SVG 1.1 lists as valid colors (ActiveBorder, AppWorkspace, ThreeDFace, ...). A server-side renderer has no user
/// interface theme, so they resolve to fixed light-theme values; each deprecated name maps to the current system
/// color that CSS Color 4 assigns to it. Lookups are ASCII case-insensitive.
/// </summary>
internal static class SvgSystemColors
{
	private const uint Canvas = 0xFFFFFFFFu;
	private const uint CanvasText = 0xFF000000u;
	private const uint ButtonFace = 0xFFF0F0F0u;
	private const uint ButtonBorder = 0xFF767676u;
	private const uint GrayText = 0xFF6D6D6Du;

	private static readonly Dictionary<string, uint> Table = new(StringComparer.OrdinalIgnoreCase)
	{
		// Current system colors.
		{ "AccentColor", 0xFF0075FFu },
		{ "AccentColorText", 0xFFFFFFFFu },
		{ "ActiveText", 0xFFFF0000u },
		{ "ButtonBorder", ButtonBorder },
		{ "ButtonFace", ButtonFace },
		{ "ButtonText", CanvasText },
		{ "Canvas", Canvas },
		{ "CanvasText", CanvasText },
		{ "Field", Canvas },
		{ "FieldText", CanvasText },
		{ "GrayText", GrayText },
		{ "Highlight", 0xFF3399FFu },
		{ "HighlightText", 0xFFFFFFFFu },
		{ "LinkText", 0xFF0000EEu },
		{ "Mark", 0xFFFFFF00u },
		{ "MarkText", CanvasText },
		{ "SelectedItem", 0xFF3399FFu },
		{ "SelectedItemText", 0xFFFFFFFFu },
		{ "VisitedText", 0xFF551A8Bu },

		// Deprecated CSS 2 system colors, mapped as CSS Color 4 §6.2 specifies.
		{ "ActiveBorder", ButtonBorder },
		{ "ActiveCaption", Canvas },
		{ "AppWorkspace", Canvas },
		{ "Background", Canvas },
		{ "ButtonHighlight", ButtonFace },
		{ "ButtonShadow", ButtonFace },
		{ "CaptionText", CanvasText },
		{ "InactiveBorder", ButtonBorder },
		{ "InactiveCaption", Canvas },
		{ "InactiveCaptionText", GrayText },
		{ "InfoBackground", Canvas },
		{ "InfoText", CanvasText },
		{ "Menu", Canvas },
		{ "MenuText", CanvasText },
		{ "Scrollbar", Canvas },
		{ "ThreeDDarkShadow", ButtonBorder },
		{ "ThreeDFace", ButtonFace },
		{ "ThreeDHighlight", ButtonBorder },
		{ "ThreeDLightShadow", ButtonBorder },
		{ "ThreeDShadow", ButtonBorder },
		{ "Window", Canvas },
		{ "WindowFrame", ButtonBorder },
		{ "WindowText", CanvasText },
	};

	/// <summary>Looks up a system color (case-insensitive) and returns its ARGB value (always opaque).</summary>
	public static bool TryGetArgb(string name, out uint argb) => Table.TryGetValue(name, out argb);
}
