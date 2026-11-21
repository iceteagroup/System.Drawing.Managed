// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>One frame of an animation to encode.</summary>
internal sealed class WebPEncoderFrame
{
	/// <summary>Initializes a new instance of the <see cref="WebPEncoderFrame"/> class.</summary>
	/// <param name="pixels">The full-canvas pixels of the frame.</param>
	/// <param name="durationMilliseconds">The display duration in milliseconds.</param>
	public WebPEncoderFrame(PixelBuffer pixels, int durationMilliseconds)
	{
		Arguments.ThrowIfNull(pixels);
		this.Pixels = pixels;
		this.DurationMilliseconds = durationMilliseconds;
	}

	/// <summary>Gets the pixels.</summary>
	public PixelBuffer Pixels { get; }

	/// <summary>Gets or sets the duration in milliseconds (clamped to 0-16777215).</summary>
	public int DurationMilliseconds { get; set; }
}
