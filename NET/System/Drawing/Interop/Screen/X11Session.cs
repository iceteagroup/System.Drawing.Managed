// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Interop.Screen;

/// <summary>The kind of graphical session of a Linux or FreeBSD process, as far as screen capture is concerned.</summary>
internal enum X11SessionKind
{
	/// <summary>An X11 session: the root window of <c>DISPLAY</c> is the whole desktop.</summary>
	X11,

	/// <summary>
	/// A Wayland session. XWayland (the <c>DISPLAY</c> of a Wayland session) shows only the X11 windows: the Wayland
	/// windows and the desktop are not in its root window, which reads black or stale where they are.
	/// </summary>
	Wayland,

	/// <summary>No display: a console, SSH or service session, or a container.</summary>
	Headless,
}

/// <summary>
/// Detects the graphical session from the environment (<c>WAYLAND_DISPLAY</c>, <c>XDG_SESSION_TYPE</c>,
/// <c>DISPLAY</c>) before the X11 backend connects to it.
/// </summary>
internal sealed class X11Session
{
	private X11Session(X11SessionKind kind, string? display, string message)
	{
		this.Kind = kind;
		this.Display = display;
		this.Message = message;
	}

	/// <summary>Gets the kind of session.</summary>
	public X11SessionKind Kind { get; }

	/// <summary>Gets the X11 display name (<c>DISPLAY</c>) of an X11 session.</summary>
	public string? Display { get; }

	/// <summary>Gets the reason the desktop cannot be captured, or a description of the X11 session.</summary>
	public string Message { get; }

	/// <summary>Detects the session.</summary>
	/// <param name="environment">Reads an environment variable (<see cref="Environment.GetEnvironmentVariable(string)"/>).</param>
	/// <returns>The session.</returns>
	/// <remarks>
	/// A Wayland session is recognised by <c>WAYLAND_DISPLAY</c> (set for the clients of a Wayland compositor, nested
	/// ones included) or by <c>XDG_SESSION_TYPE=wayland</c> (set by the login manager); either wins over
	/// <c>DISPLAY</c>, which a Wayland session sets for XWayland. Without them, an empty <c>DISPLAY</c> is a session
	/// without a display.
	/// </remarks>
	public static X11Session Detect(Func<string, string?> environment)
	{
		string? wayland = environment("WAYLAND_DISPLAY");
		string? sessionType = environment("XDG_SESSION_TYPE");
		string? display = environment("DISPLAY");

		if (!string.IsNullOrEmpty(wayland) || string.Equals(sessionType, "wayland", StringComparison.OrdinalIgnoreCase))
		{
			string which = !string.IsNullOrEmpty(wayland) ? $"WAYLAND_DISPLAY={wayland}" : "XDG_SESSION_TYPE=wayland";
			string message = $"CopyFromScreen cannot capture the desktop of a Wayland session ({which}): XWayland gives X11 "
				+ "applications only their own windows, not the whole desktop, and a Wayland compositor allows screen capture "
				+ "only through the xdg-desktop-portal, which SDM does not use. Run the application in an X11 session to "
				+ "capture the screen.";
			return new X11Session(X11SessionKind.Wayland, null, message);
		}

		if (string.IsNullOrEmpty(display))
		{
			const string Message = "CopyFromScreen needs a desktop: the process has no X11 display (DISPLAY is not set), as "
				+ "in a console, SSH or service session or a container.";
			return new X11Session(X11SessionKind.Headless, null, Message);
		}

		return new X11Session(X11SessionKind.X11, display, $"X11 session (DISPLAY={display}).");
	}
}
