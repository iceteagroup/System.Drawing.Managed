// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Video;

/// <summary>
/// The file format of a video written by <see cref="VideoWriter"/>.
/// </summary>
public enum VideoFormat
{
	/// <summary>
	/// AVI with Motion JPEG pictures and PCM sound, in managed code on every platform. For desktop players and video
	/// editors.
	/// </summary>
	Avi,

	/// <summary>
	/// MP4 with H.264 pictures, much smaller, for browsers and phones too. It needs an H.264 encoder on the computer:
	/// Windows and macOS contain one, and on Linux it is OpenH264, if it is installed. The width and the height are
	/// even numbers.
	/// </summary>
	Mp4,
}
