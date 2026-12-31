// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine;

/// <summary>The kinds of <see cref="WindowTarget"/>.</summary>
internal enum WindowTargetKind
{
	MetalLayer,
	X11Window,
	Win32Window,
	WaylandSurface,
}
