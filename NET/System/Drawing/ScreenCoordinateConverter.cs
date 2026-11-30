// Copyright (c) Ice Tea Group LLC.

using System.Threading;

namespace System.Drawing;

/// <summary>
/// Maps the host's screen coordinates (for example WinForms-NT's logical units, 96-DPI pixels) to the platform's screen
/// coordinates (the ones <see cref="Graphics.CopyFromScreen(int, int, int, int, Size, CopyPixelOperation)"/> captures
/// in) and back: an SDM extension (System.Drawing.Common has no equivalent).
/// </summary>
/// <remarks>
/// <para>
/// The platform's screen coordinates are physical pixels of the virtual screen on Windows, physical pixels of the root
/// window on X11, points of the global display space on macOS, and pixels of the portal's screenshot on Wayland. A host
/// whose own coordinates differ (a UI framework that works in logical units on a scaled screen) sets
/// <see cref="Current"/> once, and every SDM API that takes or returns screen coordinates converts through it. Today
/// that is <c>Graphics.CopyFromScreen</c>; any such API added later uses the converter too. Coordinates relative to a
/// bitmap or a <see cref="Graphics"/> are not screen coordinates and are never converted.
/// </para>
/// <para>
/// The methods are called from any thread, also from several threads at once: an implementation must be thread
/// safe. An exception thrown by a method reaches the caller of the SDM API, which has changed nothing yet.
/// </para>
/// </remarks>
public abstract class ScreenCoordinateConverter
{
	private static ScreenCoordinateConverter? current;

	/// <summary>
	/// Gets or sets the converter SDM uses for screen coordinates, or null (the default): the host's screen
	/// coordinates are the platform's.
	/// </summary>
	public static ScreenCoordinateConverter? Current
	{
		get => Volatile.Read(ref current);
		set => Volatile.Write(ref current, value);
	}

	/// <summary>Maps a point in the host's screen coordinates to the platform's.</summary>
	/// <param name="host">The point in the host's screen coordinates.</param>
	/// <returns>The point in the platform's screen coordinates.</returns>
	public abstract Point ToPlatform(Point host);

	/// <summary>Maps a point in the platform's screen coordinates to the host's.</summary>
	/// <param name="platform">The point in the platform's screen coordinates.</param>
	/// <returns>The point in the host's screen coordinates.</returns>
	public abstract Point ToHost(Point platform);

	/// <summary>
	/// Maps a rectangle in the host's screen coordinates to the platform's. The default maps its upper-left and
	/// lower-right corners with <see cref="ToPlatform(Point)"/>, so its size is the size at the scale there; a host
	/// whose monitors have different scales overrides it as it needs.
	/// </summary>
	/// <param name="host">The rectangle in the host's screen coordinates.</param>
	/// <returns>The rectangle in the platform's screen coordinates.</returns>
	public virtual Rectangle ToPlatform(Rectangle host)
	{
		Point topLeft = this.ToPlatform(host.Location);
		Point bottomRight = this.ToPlatform(new Point(host.Right, host.Bottom));
		return Rectangle.FromLTRB(topLeft.X, topLeft.Y, bottomRight.X, bottomRight.Y);
	}

	/// <summary>
	/// Maps a rectangle in the platform's screen coordinates to the host's. The default maps its upper-left and
	/// lower-right corners with <see cref="ToHost(Point)"/>.
	/// </summary>
	/// <param name="platform">The rectangle in the platform's screen coordinates.</param>
	/// <returns>The rectangle in the host's screen coordinates.</returns>
	public virtual Rectangle ToHost(Rectangle platform)
	{
		Point topLeft = this.ToHost(platform.Location);
		Point bottomRight = this.ToHost(new Point(platform.Right, platform.Bottom));
		return Rectangle.FromLTRB(topLeft.X, topLeft.Y, bottomRight.X, bottomRight.Y);
	}
}
