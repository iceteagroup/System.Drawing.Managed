// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>One 'ANMF' frame of an animated WebP.</summary>
internal sealed class WebPFrameInfo
{
	/// <summary>Gets or sets the left edge on the canvas (already doubled).</summary>
	public int X { get; set; }

	/// <summary>Gets or sets the top edge on the canvas (already doubled).</summary>
	public int Y { get; set; }

	/// <summary>Gets or sets the frame width.</summary>
	public int Width { get; set; }

	/// <summary>Gets or sets the frame height.</summary>
	public int Height { get; set; }

	/// <summary>Gets or sets the duration in milliseconds.</summary>
	public int Duration { get; set; }

	/// <summary>Gets or sets a value indicating whether the frame overwrites its rectangle (blending method 1) instead of alpha-blending.</summary>
	public bool NoBlend { get; set; }

	/// <summary>Gets or sets a value indicating whether the frame rectangle is cleared after display (disposal method 1).</summary>
	public bool DisposeToBackground { get; set; }

	/// <summary>Gets or sets a value indicating whether the frame is lossless.</summary>
	public bool IsLossless { get; set; }

	/// <summary>Gets or sets the offset of the 'ALPH' payload, or -1.</summary>
	internal int AlphaOffset { get; set; } = -1;

	/// <summary>Gets or sets the length of the 'ALPH' payload.</summary>
	internal int AlphaLength { get; set; }

	/// <summary>Gets or sets the offset of the 'VP8 '/'VP8L' payload.</summary>
	internal int BitstreamOffset { get; set; } = -1;

	/// <summary>Gets or sets the length of the 'VP8 '/'VP8L' payload.</summary>
	internal int BitstreamLength { get; set; }
}
