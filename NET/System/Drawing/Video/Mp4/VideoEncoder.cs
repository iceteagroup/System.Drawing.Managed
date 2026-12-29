// Copyright (c) Ice Tea Group LLC.

using System.Runtime.InteropServices;

namespace System.Drawing.Video.Mp4;

/// <summary>
/// Compresses pictures to H.264 with an encoder of the system. SDM contains no H.264 encoder: Windows and macOS have one, and
/// on Linux it is OpenH264, if the user has installed it.
/// </summary>
/// <remarks>All calls of an encoder come from the one thread that created it. The pictures come out in the order they go in.</remarks>
internal abstract class VideoEncoder : IDisposable
{
	/// <summary>Gets the parameter sets of the stream, filled while pictures are compressed.</summary>
	public ParameterSets Parameters { get; } = new();

	/// <summary>Gets a value indicating whether the encoder takes the color differences as pairs (NV12), not as two planes (I420).</summary>
	public abstract bool Interleaved { get; }

	/// <summary>Creates the encoder of the system.</summary>
	/// <param name="settings">The settings.</param>
	/// <returns>The encoder.</returns>
	/// <exception cref="PlatformNotSupportedException">The system has no H.264 encoder.</exception>
	/// <exception cref="NotSupportedException">The encoder does not take the settings, such as a large size.</exception>
	public static VideoEncoder Create(VideoSettings settings)
	{
		if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
		{
			return new MediaFoundationVideoEncoder(settings);
		}

#if !NETFRAMEWORK
		if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
		{
			return new VideoToolboxEncoder(settings);
		}

		if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) || RuntimeInformation.IsOSPlatform(OSPlatform.FreeBSD))
		{
			return new OpenH264Encoder(settings);
		}
#endif

		throw new PlatformNotSupportedException("MP4 videos need an H.264 encoder of the system, and there is none on this platform. AVI videos can be written everywhere.");
	}

	/// <summary>Creates the encoder for sound: AAC by the system where it can, and else FLAC.</summary>
	/// <param name="sampleRate">The samples per second.</param>
	/// <param name="channels">The number of channels.</param>
	/// <returns>The encoder.</returns>
	public static SoundEncoder CreateSound(int sampleRate, int channels)
	{
		SoundEncoder? aac = null;
		if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
		{
			aac = MediaFoundationAacEncoder.TryCreate(sampleRate, channels);
		}
#if !NETFRAMEWORK
		else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
		{
			aac = AudioToolboxAacEncoder.TryCreate(sampleRate, channels);
		}
#endif

		return aac ?? new FlacEncoder(sampleRate, channels);
	}

	/// <summary>Compresses a picture. The pictures that are ready are added to <paramref name="output"/>.</summary>
	/// <param name="picture">The picture. It is not used after the call.</param>
	/// <param name="time">The time of the picture in frames.</param>
	/// <param name="frames">The number of frames that show it.</param>
	/// <param name="output">The pictures that are ready.</param>
	public abstract void Encode(byte[] picture, long time, int frames, Queue<H264Picture> output);

	/// <summary>Compresses the pictures still held.</summary>
	/// <param name="output">The pictures.</param>
	public abstract void Finish(Queue<H264Picture> output);

	/// <inheritdoc/>
	public abstract void Dispose();
}
