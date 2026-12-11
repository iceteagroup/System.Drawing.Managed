// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

namespace System.Drawing;

/// <summary>
/// Each property of the <see cref="SystemBrushes" /> class is a <see cref="SolidBrush" /> that is the color of a Windows display element.
/// </summary>
public static class SystemBrushes
{
	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of the active window's border.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of the active window's border.</returns>
	public static Brush ActiveBorder => FromSystemColor(SystemColors.ActiveBorder);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of the background of the active window's title bar.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of the background of the active window's title bar.</returns>
	public static Brush ActiveCaption => FromSystemColor(SystemColors.ActiveCaption);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of the text in the active window's title bar.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of the background of the active window's title bar.</returns>
	public static Brush ActiveCaptionText => FromSystemColor(SystemColors.ActiveCaptionText);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of the application workspace.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of the application workspace.</returns>
	public static Brush AppWorkspace => FromSystemColor(SystemColors.AppWorkspace);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the face color of a 3-D element.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the face color of a 3-D element.</returns>
	public static Brush ButtonFace => FromSystemColor(SystemColors.ButtonFace);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the highlight color of a 3-D element.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the highlight color of a 3-D element.</returns>
	public static Brush ButtonHighlight => FromSystemColor(SystemColors.ButtonHighlight);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the shadow color of a 3-D element.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the shadow color of a 3-D element.</returns>
	public static Brush ButtonShadow => FromSystemColor(SystemColors.ButtonShadow);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the face color of a 3-D element.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the face color of a 3-D element.</returns>
	public static Brush Control => FromSystemColor(SystemColors.Control);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the highlight color of a 3-D element.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the highlight color of a 3-D element.</returns>
	public static Brush ControlLightLight => FromSystemColor(SystemColors.ControlLightLight);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the light color of a 3-D element.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the light color of a 3-D element.</returns>
	public static Brush ControlLight => FromSystemColor(SystemColors.ControlLight);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the shadow color of a 3-D element.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the shadow color of a 3-D element.</returns>
	public static Brush ControlDark => FromSystemColor(SystemColors.ControlDark);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the dark shadow color of a 3-D element.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the dark shadow color of a 3-D element.</returns>
	public static Brush ControlDarkDark => FromSystemColor(SystemColors.ControlDarkDark);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of text in a 3-D element.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of text in a 3-D element.</returns>
	public static Brush ControlText => FromSystemColor(SystemColors.ControlText);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of the desktop.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of the desktop.</returns>
	public static Brush Desktop => FromSystemColor(SystemColors.Desktop);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the lightest color in the color gradient of an active window's title bar.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the lightest color in the color gradient of an active window's title bar.</returns>
	public static Brush GradientActiveCaption => FromSystemColor(SystemColors.GradientActiveCaption);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the lightest color in the color gradient of an inactive window's title bar.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the lightest color in the color gradient of an inactive window's title bar.</returns>
	public static Brush GradientInactiveCaption => FromSystemColor(SystemColors.GradientInactiveCaption);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of dimmed text.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of dimmed text.</returns>
	public static Brush GrayText => FromSystemColor(SystemColors.GrayText);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of the background of selected items.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of the background of selected items.</returns>
	public static Brush Highlight => FromSystemColor(SystemColors.Highlight);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of the text of selected items.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of the text of selected items.</returns>
	public static Brush HighlightText => FromSystemColor(SystemColors.HighlightText);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color used to designate a hot-tracked item.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color used to designate a hot-tracked item.</returns>
	public static Brush HotTrack => FromSystemColor(SystemColors.HotTrack);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of the background of an inactive window's title bar.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of the background of an inactive window's title bar.</returns>
	public static Brush InactiveCaption => FromSystemColor(SystemColors.InactiveCaption);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of an inactive window's border.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of an inactive window's border.</returns>
	public static Brush InactiveBorder => FromSystemColor(SystemColors.InactiveBorder);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of the text in an inactive window's title bar.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of the text in an inactive window's title bar.</returns>
	public static Brush InactiveCaptionText => FromSystemColor(SystemColors.InactiveCaptionText);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of the background of a ToolTip.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of the background of a ToolTip.</returns>
	public static Brush Info => FromSystemColor(SystemColors.Info);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of the text of a ToolTip.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> is the color of the text of a ToolTip.</returns>
	public static Brush InfoText => FromSystemColor(SystemColors.InfoText);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of a menu's background.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of a menu's background.</returns>
	public static Brush Menu => FromSystemColor(SystemColors.Menu);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of the background of a menu bar.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of the background of a menu bar.</returns>
	public static Brush MenuBar => FromSystemColor(SystemColors.MenuBar);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color used to highlight menu items when the menu appears as a flat menu.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color used to highlight menu items when the menu appears as a flat menu.</returns>
	public static Brush MenuHighlight => FromSystemColor(SystemColors.MenuHighlight);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of a menu's text.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of a menu's text.</returns>
	public static Brush MenuText => FromSystemColor(SystemColors.MenuText);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of the background of a scroll bar.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of the background of a scroll bar.</returns>
	public static Brush ScrollBar => FromSystemColor(SystemColors.ScrollBar);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of the background in the client area of a window.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of the background in the client area of a window.</returns>
	public static Brush Window => FromSystemColor(SystemColors.Window);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of a window frame.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of a window frame.</returns>
	public static Brush WindowFrame => FromSystemColor(SystemColors.WindowFrame);

	/// <summary>
	/// Gets a <see cref="SolidBrush" /> that is the color of the text in the client area of a window.
	/// </summary>
	/// <returns>A <see cref="SolidBrush" /> that is the color of the text in the client area of a window.</returns>
	public static Brush WindowText => FromSystemColor(SystemColors.WindowText);

	/// <summary>
	/// Creates a <see cref="Brush" /> from the specified <see cref="Color" /> structure.
	/// </summary>
	/// <returns>The <see cref="Brush" /> this method creates.</returns>
	/// <param name="c">The <see cref="Color" /> structure from which to create the <see cref="Brush" />.</param>
	public static Brush FromSystemColor(Color c)
	{
		if (!c.IsSystemColor)
		{
			return new SolidBrush(c);
		}

		// One immutable brush per system color, as in System.Drawing; it is replaced when the color has changed (a new
		// theme), so a property read allocates nothing.
		int index = (int)c.ToKnownColor();
		Brush? cached = index < Stock.Length ? Stock[index] : null;
		if (cached == null || ((SolidBrush)cached).Color.ToArgb() != c.ToArgb())
		{
			cached = new SolidBrush(c, true);
			if (index < Stock.Length)
			{
				Stock[index] = cached;
			}
		}

		return cached;
	}

	private static readonly Brush?[] Stock = new Brush?[256];
}
