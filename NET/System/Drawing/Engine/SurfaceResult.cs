// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine;

/// <summary>What <see cref="WindowSurface.Show"/> did.</summary>
internal enum SurfaceResult
{
	/// <summary>Nothing: the window cannot have the picture.</summary>
	Unavailable,

	/// <summary>The window shows the picture.</summary>
	Shown,

	/// <summary>Nothing: nobody can see the window.</summary>
	NotVisible,
}
