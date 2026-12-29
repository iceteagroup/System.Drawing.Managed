// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Video.Mp4;

/// <summary>What an H.264 encoder needs to know about a video.</summary>
internal sealed class VideoSettings
{
	/// <summary>Initializes a new instance of the <see cref="VideoSettings"/> class.</summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="framesPerSecond">The frame rate.</param>
	/// <param name="quality">The quality, from 1 to 100.</param>
	public VideoSettings(int width, int height, double framesPerSecond, int quality)
	{
		this.Width = width;
		this.Height = height;
		this.FramesPerSecond = framesPerSecond;
		(this.Rate, this.Scale) = AviFile.FrameRate(framesPerSecond);
		this.Quality = quality;
	}

	/// <summary>Gets the width.</summary>
	public int Width { get; }

	/// <summary>Gets the height.</summary>
	public int Height { get; }

	/// <summary>Gets the frame rate.</summary>
	public double FramesPerSecond { get; }

	/// <summary>Gets the numerator of the frame rate.</summary>
	public uint Rate { get; }

	/// <summary>Gets the denominator of the frame rate.</summary>
	public uint Scale { get; }

	/// <summary>Gets the quality, from 1 to 100.</summary>
	public int Quality { get; }

	/// <summary>Gets the H.264 quantizer for the quality: 20 for 85, 51 for the lowest and 16 for the best.</summary>
	public int Quantizer => Math.Max(16, (int)Math.Round(51 - (this.Quality * 0.36)));

	/// <summary>Gets the pictures from one that decoding can start at to the next: two seconds.</summary>
	public int KeyInterval => Math.Max(1, (int)Math.Round(this.FramesPerSecond * 2));

	/// <summary>Gets a bit rate for an encoder that wants one although the quality is fixed.</summary>
	public int BitRate => (int)Math.Min(100_000_000, Math.Max(100_000, this.Width * (double)this.Height * Math.Min(this.FramesPerSecond, 120) * 0.1));
}
