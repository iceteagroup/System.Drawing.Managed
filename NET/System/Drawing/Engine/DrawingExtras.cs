// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine;

/// <summary>What most processes never use, so that their drawing only checks one field for all of it.</summary>
internal static class DrawingExtras
{
	/// <summary>
	/// Gets or sets a value indicating whether the process has ever connected a <see cref="PixelAccelerator"/>, or set <see cref="Graphics.BlurRadius"/> or
	/// <see cref="Graphics.AdditiveBlending"/>. It stays set.
	/// </summary>
	public static bool Used { get; set; }
}
