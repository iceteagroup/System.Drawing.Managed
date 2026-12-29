// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Video;

/// <summary>
/// The settings of a <see cref="VideoWriter"/>. They are read when the writer is created.
/// </summary>
public sealed class VideoWriterOptions
{
	private VideoFormat? format;
	private int quality = 85;
	private int audioSampleRate;
	private int audioChannels = 2;

	/// <summary>
	/// Gets or sets the file format. The default, <see langword="null"/>, takes it from the name of the file: MP4 for
	/// ".mp4" and ".m4v", and AVI for every other name and for a stream.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is not a <see cref="VideoFormat"/>.</exception>
	public VideoFormat? Format
	{
		get => this.format;
		set => this.format = value is null or VideoFormat.Avi or VideoFormat.Mp4 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The format is not a VideoFormat.");
	}

	/// <summary>
	/// Gets or sets the quality of the pictures, from 1 (smallest file) to 100 (best picture). The default is 85.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is less than 1 or greater than 100.</exception>
	public int Quality
	{
		get => this.quality;
		set => this.quality = value is >= 1 and <= 100 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The quality is a number from 1 to 100.");
	}

	/// <summary>
	/// Gets or sets the color behind a frame: it shows through transparent pixels, and beside a picture whose shape
	/// differs from the video's. Its alpha is ignored. The default is black.
	/// </summary>
	public Color BackColor { get; set; } = Color.Black;

	/// <summary>
	/// Gets or sets the number of sound samples per second for each channel, such as 44100 or 48000. The default, 0,
	/// writes a video without sound.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is negative or greater than 384000.</exception>
	public int AudioSampleRate
	{
		get => this.audioSampleRate;
		set => this.audioSampleRate = value is >= 0 and <= 384000 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The sample rate is a number from 0 to 384000.");
	}

	/// <summary>
	/// Gets or sets the number of sound channels: 1 (mono) or 2 (stereo, the default).
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is not 1 or 2.</exception>
	public int AudioChannels
	{
		get => this.audioChannels;
		set => this.audioChannels = value is 1 or 2 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The number of channels is 1 or 2.");
	}
}
