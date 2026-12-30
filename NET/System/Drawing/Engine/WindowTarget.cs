// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine;

/// <summary>A place on the screen (<see cref="Imaging.WindowPresenter"/>).</summary>
/// <param name="Kind">What the handles are.</param>
/// <param name="Handle">The layer or window.</param>
/// <param name="Display">The connection to the window system, if it needs one.</param>
/// <param name="Opaque">Whether it ignores alpha.</param>
internal readonly record struct WindowTarget(WindowTargetKind Kind, nint Handle, nint Display, bool Opaque);
