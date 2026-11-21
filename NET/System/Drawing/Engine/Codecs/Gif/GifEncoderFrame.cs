// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.Gif;

/// <summary>One frame to encode.</summary>
internal sealed class GifEncoderFrame
{
	/// <summary>Initializes a new instance of the <see cref="GifEncoderFrame"/> class.</summary>
	public GifEncoderFrame(PixelBuffer pixels, int delayCentiseconds = 0)
	{
		Arguments.ThrowIfNull(pixels);
		this.Pixels = pixels;
		this.DelayCentiseconds = delayCentiseconds;
	}

	/// <summary>Gets the pixels.</summary>
	public PixelBuffer Pixels { get; }

	/// <summary>Gets or sets the delay after this frame in 1/100 s (clamped to 0-65535).</summary>
	public int DelayCentiseconds { get; set; }
}
