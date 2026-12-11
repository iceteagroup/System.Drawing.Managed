// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

namespace System.Drawing;

/// <summary>
/// Each property of the <see cref="SystemPens" /> class is a <see cref="Pen" /> that is the color of a Windows display element and that has a width of 1 pixel.
/// </summary>
public static class SystemPens
{
	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of the active window's border.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of the active window's border.</returns>
	public static Pen ActiveBorder => FromSystemColor(SystemColors.ActiveBorder);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of the background of the active window's title bar.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of the background of the active window's title bar.</returns>
	public static Pen ActiveCaption => FromSystemColor(SystemColors.ActiveCaption);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of the text in the active window's title bar.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of the text in the active window's title bar.</returns>
	public static Pen ActiveCaptionText => FromSystemColor(SystemColors.ActiveCaptionText);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of the application workspace.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of the application workspace.</returns>
	public static Pen AppWorkspace => FromSystemColor(SystemColors.AppWorkspace);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the face color of a 3-D element.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the face color of a 3-D element.</returns>
	public static Pen ButtonFace => FromSystemColor(SystemColors.ButtonFace);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the highlight color of a 3-D element.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the highlight color of a 3-D element.</returns>
	public static Pen ButtonHighlight => FromSystemColor(SystemColors.ButtonHighlight);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the shadow color of a 3-D element.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the shadow color of a 3-D element.</returns>
	public static Pen ButtonShadow => FromSystemColor(SystemColors.ButtonShadow);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the face color of a 3-D element.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the face color of a 3-D element.</returns>
	public static Pen Control => FromSystemColor(SystemColors.Control);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of text in a 3-D element.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of text in a 3-D element.</returns>
	public static Pen ControlText => FromSystemColor(SystemColors.ControlText);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the shadow color of a 3-D element.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the shadow color of a 3-D element.</returns>
	public static Pen ControlDark => FromSystemColor(SystemColors.ControlDark);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the dark shadow color of a 3-D element.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the dark shadow color of a 3-D element.</returns>
	public static Pen ControlDarkDark => FromSystemColor(SystemColors.ControlDarkDark);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the light color of a 3-D element.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the light color of a 3-D element.</returns>
	public static Pen ControlLight => FromSystemColor(SystemColors.ControlLight);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the highlight color of a 3-D element.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the highlight color of a 3-D element.</returns>
	public static Pen ControlLightLight => FromSystemColor(SystemColors.ControlLightLight);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of the Windows desktop.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of the Windows desktop.</returns>
	public static Pen Desktop => FromSystemColor(SystemColors.Desktop);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the lightest color in the color gradient of an active window's title bar.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the lightest color in the color gradient of an active window's title bar.</returns>
	public static Pen GradientActiveCaption => FromSystemColor(SystemColors.GradientActiveCaption);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the lightest color in the color gradient of an inactive window's title bar.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the lightest color in the color gradient of an inactive window's title bar.</returns>
	public static Pen GradientInactiveCaption => FromSystemColor(SystemColors.GradientInactiveCaption);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of dimmed text.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of dimmed text.</returns>
	public static Pen GrayText => FromSystemColor(SystemColors.GrayText);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of the background of selected items.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of the background of selected items.</returns>
	public static Pen Highlight => FromSystemColor(SystemColors.Highlight);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of the text of selected items.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of the text of selected items.</returns>
	public static Pen HighlightText => FromSystemColor(SystemColors.HighlightText);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color used to designate a hot-tracked item.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color used to designate a hot-tracked item.</returns>
	public static Pen HotTrack => FromSystemColor(SystemColors.HotTrack);

	/// <summary>
	/// Gets a <see cref="Pen" /> is the color of the border of an inactive window.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of the border of an inactive window.</returns>
	public static Pen InactiveBorder => FromSystemColor(SystemColors.InactiveBorder);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of the title bar caption of an inactive window.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of the title bar caption of an inactive window.</returns>
	public static Pen InactiveCaption => FromSystemColor(SystemColors.InactiveCaption);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of the text in an inactive window's title bar.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of the text in an inactive window's title bar.</returns>
	public static Pen InactiveCaptionText => FromSystemColor(SystemColors.InactiveCaptionText);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of the background of a ToolTip.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of the background of a ToolTip.</returns>
	public static Pen Info => FromSystemColor(SystemColors.Info);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of the text of a ToolTip.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of the text of a ToolTip.</returns>
	public static Pen InfoText => FromSystemColor(SystemColors.InfoText);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of a menu's background.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of a menu's background.</returns>
	public static Pen Menu => FromSystemColor(SystemColors.Menu);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of the background of a menu bar.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of the background of a menu bar.</returns>
	public static Pen MenuBar => FromSystemColor(SystemColors.MenuBar);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color used to highlight menu items when the menu appears as a flat menu.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color used to highlight menu items when the menu appears as a flat menu.</returns>
	public static Pen MenuHighlight => FromSystemColor(SystemColors.MenuHighlight);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of a menu's text.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of a menu's text.</returns>
	public static Pen MenuText => FromSystemColor(SystemColors.MenuText);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of the background of a scroll bar.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of the background of a scroll bar.</returns>
	public static Pen ScrollBar => FromSystemColor(SystemColors.ScrollBar);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of the background in the client area of a window.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of the background in the client area of a window.</returns>
	public static Pen Window => FromSystemColor(SystemColors.Window);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of a window frame.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of a window frame.</returns>
	public static Pen WindowFrame => FromSystemColor(SystemColors.WindowFrame);

	/// <summary>
	/// Gets a <see cref="Pen" /> that is the color of the text in the client area of a window.
	/// </summary>
	/// <returns>A <see cref="Pen" /> that is the color of the text in the client area of a window.</returns>
	public static Pen WindowText => FromSystemColor(SystemColors.WindowText);

	/// <summary>
	/// Creates a <see cref="Pen" /> from the specified <see cref="Color" />.
	/// </summary>
	/// <returns>The <see cref="Pen" /> this method creates.</returns>
	/// <param name="c">The <see cref="Color" /> for the new <see cref="Pen" />.</param>
	public static Pen FromSystemColor(Color c)
	{
		if (!c.IsSystemColor)
		{
			return new Pen(c);
		}

		// One immutable pen per system color, as in System.Drawing; it is replaced when the color has changed (a new
		// theme), so a property read allocates nothing.
		int index = (int)c.ToKnownColor();
		Pen? cached = index < Stock.Length ? Stock[index] : null;
		if (cached == null || cached.Color.ToArgb() != c.ToArgb())
		{
			cached = new Pen(c, true);
			if (index < Stock.Length)
			{
				Stock[index] = cached;
			}
		}

		return cached;
	}

	private static readonly Pen?[] Stock = new Pen?[256];
}
