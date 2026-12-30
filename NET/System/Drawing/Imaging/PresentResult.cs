// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging;

/// <summary>What <see cref="WindowPresenter.TryPresent(Bitmap)"/> did.</summary>
public enum PresentResult
{
	/// <summary>Nothing: read the pixels of the bitmap and show them as without a GPU.</summary>
	InMemory,

	/// <summary>The window shows the bitmap.</summary>
	Shown,

	/// <summary>
	/// The GPU failed and lost what was drawn since the pixels were last in memory. The bitmap has the pixels from before:
	/// draw all of it again. This is reported once.
	/// </summary>
	PixelsLost,

	/// <summary>
	/// Nothing, because nobody can see the window: it is covered, minimized, or the screen is locked. The pixels stay on
	/// the GPU. Present the bitmap again when the window becomes visible.
	/// </summary>
	NotVisible,
}
