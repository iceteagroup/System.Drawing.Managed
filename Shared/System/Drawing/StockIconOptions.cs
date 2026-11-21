// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing;

/// <summary>
/// Options for <see cref="SystemIcons.GetStockIcon(StockIconId, StockIconOptions)"/>.
/// </summary>
[Flags]
public enum StockIconOptions
{
	/// <summary>
	/// Gets the default icon: the system large icon size, without overlays.
	/// </summary>
	Default = 0x000000000,

	/// <summary>
	/// Gets the system small icon size instead of the large one.
	/// </summary>
	SmallIcon = 0x000000001,

	/// <summary>
	/// Gets the shell icon size instead of the system icon size.
	/// </summary>
	ShellIconSize = 0x000000004,

	/// <summary>
	/// Adds the link overlay (a shortcut arrow) to the icon.
	/// </summary>
	LinkOverlay = 0x000008000,

	/// <summary>
	/// Blends the icon with the system highlight colour, as for a selected item.
	/// </summary>
	Selected = 0x000010000,
}
